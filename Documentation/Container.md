# 容器模式（Container）

容器模式用于“大存档 / 多 Section / 分块文件”，解决旧接口的字符串与 Base64 问题。

## Runtime 目录结构

```
Scripts/Runtime/
├─ Core/          # SaveCodec、CRC、压缩、加密、哈希、异常、操作结果
├─ Codec/         # ISaveBlobSerializer、Protobuf/Json codec
├─ Container/     # 容器格式、Entry 头、Writer/Reader、选项
├─ Storage/       # SaveStorage、SavePathUtility
├─ Slot/          # SaveMetadataV2、SaveFileRecord、SaveSlotBuilder、SaveSlotStore
├─ Session/       # SaveSession
├─ Migration/     # SaveMigrationRegistry
└─ Legacy/        # 旧 SaveManager API、配置、枚举、元数据
   └─ Serialization/  # ISaveSerializer 与字符串序列化器
```

示例不再参与运行时程序集，放在包的隐藏示例目录：

```
Samples~/Demo/
├─ UGS.Save.Examples.asmdef
├─ Scripts/       # 示例脚本
└─ Prefabs/       # 示例预制体
```

在 Package Manager 中导入 “UGS.Save Demo” 后才会编译示例。

## 适用场景

- 一个存档由多个 Entry 组成（棋子、物品、建筑、组织、地图增量……）。
- 地图/大数组需要按 Entry 随机读取，而不是整份反序列化。
- 需要 CRC 校验、GZip 压缩、字节级加密、原子写与备份。
- 需要后续替换某个 Entry 的序列化方式，而不影响其他 Entry。

## 文件布局（v1）

```
[固定头 40 字节][Entry 载荷...][Entry 表]
```

固定头：

```
magic(4) | formatVersion(4) | containerFlags(4) | entryCount(4)
tableOffset(8) | tableLength(4) | tableCrc32(4) | fileLength(8)
```

Entry 表记录每个 Entry 的：

```
EntryId | Codec | Flags | SchemaVersion | Offset |
StoredLength | RawLength | Crc32 | TypeNameHash | Name
```

- 载荷按写入顺序排列在文件前部，Entry 表在文件尾部。
- 写入时可顺序写大块载荷，最后写表并回填固定头。
- 读取时先解析表，之后按需读取单个 Entry。
- CRC 对“存储字节”（压缩/加密后）计算。

## 基本用法

```csharp
using System.IO;
using UGS.Save;

var options = new SaveContainerOptions
{
    CompressByDefault = true,
    CompressionThresholdBytes = 4096,
    Encrypt = true,
    EncryptionKey = "your-key",
};

using (var session = new SaveSession(
    Path.Combine(UnityEngine.Application.persistentDataPath, "UGS.Save", "Saves"),
    options))
{
    // 保存
    SaveOperationResult result = session.SaveContainer(
        "slot_0",
        "core.sav",
        writer =>
        {
            writer.AddEntry(1, playerData, new ProtobufBlobSerializer(), schemaVersion: 3, name: "player");
            writer.AddEntry(2, chessList, new ProtobufBlobSerializer(), schemaVersion: 5, name: "chess");
            writer.AddEntryRaw(3, thumbnailBytes, SaveCodec.Raw, 1, "thumbnail");
        });

    if (!result.Success)
    {
        // result.Error
    }

    // 读取单个 Entry
    PlayerSave player = session.LoadEntry<PlayerSave>(
        "slot_0", "core.sav", 1, new ProtobufBlobSerializer());
}
```

## 槽位清单与目录级原子提交

`SaveSlotStore` 把一个槽位当作目录管理：

```
slot_0/
├─ manifest.json          # 清单与元数据，提交点
├─ core.sav               # 容器文件
├─ world/
│  ├─ delta.sav
│  └─ detail_1024.sav
└─ thumbnail.bin          # 任意原始文件
```

保存流程：

1. 在 `.tmp_<slotId>_<guid>/` 中写全部文件。
2. 写入 `manifest.json`（文件清单 + 大小 + CRC + Entry 数量 + 业务 Tags）。
3. 整个临时目录替换正式槽位目录；旧目录保留为 `<slotId>.bak`。

```csharp
using (var store = new SaveSlotStore(savesRoot, options))
{
    SaveMetadataV2 metadata = SaveMetadataV2.Create("slot_0", "存档 1", "第一章");
    metadata.SetTag("worldSeed", "123456");
    metadata.SetTag("worldGenVersion", "3");
    metadata.CustomData = gameSpecificMetaBytes; // 可选

    SaveOperationResult result = store.SaveSlot("slot_0", metadata, builder =>
    {
        builder.WriteContainer("core.sav", writer =>
        {
            writer.AddEntry(1, playerData, new ProtobufBlobSerializer(), schemaVersion: 3, name: "player");
            writer.AddEntry(2, chessList, new ProtobufBlobSerializer(), schemaVersion: 5, name: "chess");
        });

        builder.WriteContainer("world/delta.sav", writer =>
        {
            writer.AddEntry(10, worldDelta, new ProtobufBlobSerializer(), schemaVersion: 2, name: "world");
        });

        builder.WriteRaw("thumbnail.bin", thumbnailBytes);
    });

    // 槽位列表 / 元数据
    List<SaveMetadataV2> slots = store.LoadAllMetadata();
    SaveMetadataV2 loaded = store.LoadMetadata("slot_0");

    // 读取单个 Entry
    PlayerSave player = store.ReadEntry<PlayerSave>(
        "slot_0", "core.sav", 1, new ProtobufBlobSerializer());

    // 校验：manifest、文件大小/CRC、容器 Entry CRC
    string error;
    bool valid = store.ValidateSlot("slot_0", out error);

    // 备份与删除
    bool hasBackup = store.HasBackup("slot_0");
    bool restored = store.RestoreBackup("slot_0");
    bool deleted = store.DeleteSlot("slot_0");
}
```

要点：

- `manifest.json` 是提交点：它存在且文件齐全，才视为有效槽位。
- `.tmp_*`、`.bak`、`.restore` 目录不会出现在 `LoadAllMetadata()` / `ListSlotIds()` 中。
- `SaveMetadataV2` 只包含通用字段；种子、生成版本、配置指纹、缓存 Id 等放 `Tags` 或 `CustomData`。
- 目录级提交依赖 `Directory.Move`；同卷内为原子操作，跨卷/特殊文件系统可能退化，失败会回滚。
- 上一代只保留一份 `.bak`；如需多代备份，可在游戏侧扩展。

## 编辑器查看器

菜单：`Window/UGS/Save Container Viewer`

- 打开 `.sav`，查看固定头、Entry 数量、文件大小。
- 查看每个 Entry 的 Id、Codec、SchemaVersion、Flags、Offset、Stored/Raw 大小、CRC。
- 支持输入解密密钥、CRC 校验、内容 Hex/ASCII 预览。
- 支持“校验整个容器”。

## 直接使用容器

```csharp
using (FileStream stream = new FileStream(path, FileMode.Create, FileAccess.Write))
{
    var writer = new SaveContainerWriter(stream, options, leaveOpen: true);
    writer.AddEntry(1, data, new ProtobufBlobSerializer(), 1, "data");
    writer.Commit();
    writer.Dispose();
}

using (SaveContainerReader reader = SaveContainerReader.Open(path, options))
{
    SaveEntryHeader header = reader.GetEntry(1);
    TestData data = reader.Read<TestData>(1, new ProtobufBlobSerializer());

    // 大块 Entry：直接拷贝到目标流
    using (FileStream output = File.Create("payload.bin"))
    {
        reader.CopyEntryTo(2, output);
    }
}
```

## 压缩与加密

- 顺序：编码（protobuf/json/raw）→ GZip → AES。
- 标志位：`SaveEntryFlags.Compressed` / `SaveEntryFlags.Encrypted`。
- 加密使用 AES-CBC + PBKDF2，密钥错误会抛出 `SaveContainerException`。
- CRC 始终针对存储字节，读取时先校验 CRC，再解密/解压。

## 原子写与备份

`SaveStorage` / `SaveSession` 使用以下流程：

```
写临时文件 -> Flush(true) -> File.Replace 正式文件 -> 保留 .bak
```

- 正式文件替换成功前，旧文件始终可用。
- 失败时删除临时文件，不影响旧档。
- `SaveStorage.RestoreBackup(path)` 可用 `.bak` 回滚。

## 迁移

```csharp
var migrations = new SaveMigrationRegistry();
migrations.Register(entryId: 1, fromVersion: 1, toVersion: 2, payload =>
{
    // payload 是解码后的原始字节，由游戏侧解析并转换
    return MigratedBytes;
});

byte[] migrated = migrations.Migrate(1, 1, 2, rawBytes);
```

- 包只提供链式执行机制，不解释业务 DTO。
- 建议迁移函数在解码后的字节上工作；如果需要反序列化，请使用对应 codec。

## MemoryPack（可选）

MemoryPack codec 默认关闭。启用步骤：

1. 安装 `com.cysharp.memorypack`。
2. 在 `UGS.Save.asmdef` 中引用 MemoryPack 程序集。
3. 添加 Scripting Define：`UGS_SAVE_MEMORYPACK`。

未启用时，`SetSaveFormat(SaveFormat.MemoryPack)` 会抛出 `NotSupportedException`。

## 与旧接口的关系

- `SaveManager` / `ISaveSerializer` 保持不变，适合小存档或已有项目。
- 新项目 / 大存档建议直接使用 `SaveSession` + `SaveContainer` + `ISaveBlobSerializer`。
- 两套格式不要混用；容器文件使用 `.sav` 扩展名，格式由文件头 magic 判断。
