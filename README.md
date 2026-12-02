# UGS Save System

## 简介

UGS Save System是一个灵活的Unity游戏存档系统，提供了简单易用的API来管理游戏存档。

## 特性

- 支持存储任意数据结构
- 提供完整的存档管理API（创建、获取、覆盖、删除等）
- 支持多种存档格式（JSON、二进制、Protobuf、MemoryPack）
- 可自定义存档路径和格式
- 默认使用用户路径存储存档
- 容器模式（推荐大存档）：Entry 分块、CRC32、GZip、字节级加密、原子写、`.bak` 备份、按 Entry 随机读取
- 字节/流式序列化（`ISaveBlobSerializer`），避免 Base64 膨胀
- `SaveSession` 提供异步、并发保护与路径安全
- `SaveSlotStore` 提供槽位清单（`manifest.json`）、目录级原子提交、槽位列表、校验与备份恢复
- `SaveMigrationRegistry` 提供通用的 Entry 版本迁移机制
- 编辑器容器查看器：`Window/UGS/Save Container Viewer`

## 安装

### 通过Unity Package Manager

1. 打开Unity项目
2. 打开Package Manager (Window > Package Manager)
3. 点击 "+" 按钮，选择 "Add package from git URL..."
4. 输入: `git@github.com:noah-zll/UGS.Save.git`

### 手动安装

1. 下载此仓库
2. 将UGS.Save文件夹复制到你的Unity项目的Assets文件夹中

## 示例

示例脚本与预制体不再放进运行时程序集，位于隐藏目录 `Samples~/Demo`：

1. 打开 Package Manager
2. 选中 UGS.Save
3. 展开 Samples，点击 “UGS.Save Demo” 的 Import

导入后会得到 Basic / Protobuf / MemoryPack 示例脚本与预制体。MemoryPack 示例需要额外安装 MemoryPack 并定义 `UGS_SAVE_MEMORYPACK`。

## 快速开始

```csharp
// 初始化存档系统
SaveManager.Initialize();

// 创建存档数据
GameSaveData saveData = new GameSaveData
{
    playerName = "Player1",
    level = 10,
    score = 1500,
    position = new Vector3(10, 0, 5)
};

// 保存存档
SaveManager.SaveGame("save1", saveData);

// 加载存档
GameSaveData loadedData = SaveManager.LoadGame<GameSaveData>("save1");

// 使用MemoryPack格式（高性能二进制序列化）
// 注意：MemoryPack 为可选功能，需要安装 com.cysharp.memorypack、
// 在 UGS.Save.asmdef 中引用 MemoryPack 程序集，并定义 UGS_SAVE_MEMORYPACK。
SaveManager.SetSaveFormat(SaveFormat.MemoryPack);

// 使用MemoryPack需要标记类（必须是独立的类，不能是嵌套类型）
// 在单独的文件中定义：
// [MemoryPackable]
// public partial class PlayerData
// {
//     public string PlayerName { get; set; }
//     public int Level { get; set; }
//     public Vector3 Position { get; set; }
//     
//     // 如果有多个构造函数，必须使用[MemoryPackConstructor]标记其中一个
//     [MemoryPackConstructor]
//     public PlayerData()
//     {
//     }
//     
//     // 其他构造函数
//     public PlayerData(string name, int level)
//     {
//         PlayerName = name;
//         Level = level;
//     }
// }

// 然后在代码中使用：
PlayerData playerData = new PlayerData
{
    PlayerName = "Player1",
    Level = 10,
    Position = new Vector3(1, 2, 3)
};
SaveManager.SaveGame("save1", playerData);

// 获取存档列表
```

## 使用Protobuf序列化

从v1.1.0开始，UGS Save System支持使用Protobuf进行序列化，这提供了更高的性能和更小的文件大小。

### 安装Protobuf依赖

请参阅 [Protobuf序列化文档](./Documentation/ProtobufSerialization.md) 了解如何安装protobuf-net依赖。

### 使用Protobuf格式

```csharp
// 初始化存档系统
SaveManager.Initialize();

// 设置使用Protobuf格式
SaveManager.SetSaveFormat(SaveFormat.Protobuf);

// 使用Protobuf特性标记的数据类
[ProtoContract]
public class PlayerData
{
    [ProtoMember(1)]
    public string playerName;
    
    [ProtoMember(2)]
    public int level;
}

// 保存和加载数据
PlayerData data = new PlayerData { playerName = "Player1", level = 10 };
SaveManager.SaveData(data, "save1", "player");
PlayerData loadedData = SaveManager.LoadData<PlayerData>("save1", "player");
```
List<string> saveFiles = SaveManager.GetSaveList();

// 删除存档
SaveManager.DeleteSave("save1");
```

## 容器模式（推荐用于大存档）

从 v1.3.0 开始提供容器模式：一份存档由多个 Entry 组成，支持 CRC、压缩、加密、原子写与按 Entry 随机读取。

```csharp
using (var session = new SaveSession(saveRoot, new SaveContainerOptions
{
    CompressByDefault = true,
    Encrypt = true,
    EncryptionKey = "your-key",
}))
{
    session.SaveContainer("slot_0", "core.sav", writer =>
    {
        writer.AddEntry(1, playerData, new ProtobufBlobSerializer(), schemaVersion: 3, name: "player");
        writer.AddEntry(2, chessList, new ProtobufBlobSerializer(), schemaVersion: 5, name: "chess");
        writer.AddEntryRaw(3, thumbnailBytes, SaveCodec.Raw, 1, "thumbnail");
    });

    PlayerSave loaded = session.LoadEntry<PlayerSave>(
        "slot_0", "core.sav", 1, new ProtobufBlobSerializer());
}
```

如果一份存档包含多个文件，推荐使用 `SaveSlotStore`：

```csharp
using (var store = new SaveSlotStore(saveRoot, options))
{
    SaveMetadataV2 metadata = SaveMetadataV2.Create("slot_0", "存档 1");
    metadata.SetTag("worldSeed", "123456");

    store.SaveSlot("slot_0", metadata, builder =>
    {
        builder.WriteContainer("core.sav", writer =>
        {
            writer.AddEntry(1, playerData, new ProtobufBlobSerializer(), 3, "player");
        });
        builder.WriteContainer("world/delta.sav", writer =>
        {
            writer.AddEntry(10, worldDelta, new ProtobufBlobSerializer(), 2, "world");
        });
        builder.WriteRaw("thumbnail.bin", thumbnailBytes);
    });
}
```

详见 [容器模式文档](./Documentation/Container.md)。

## 高级用法

### 自定义存档路径

```csharp
// 设置自定义存档路径
SaveManager.SetSavePath("C:/CustomSavePath");
```

### 使用二进制格式

```csharp
// 设置存档格式为二进制
SaveManager.SetSaveFormat(SaveFormat.Binary);
```

### 加密存档

```csharp
// 启用存档加密
SaveManager.EnableEncryption(true, "your-encryption-key");
```

## API参考

详细的API文档请参考[API文档](Documentation/API.md)。

## 许可证

本项目采用MIT许可证。详情请参阅[LICENSE](LICENSE)文件。

