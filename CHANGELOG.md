# 更新日志

所有UGS Save System的显著更改都将记录在此文件中。

## [Unreleased]

### 变更

- 整理 `Scripts/Runtime` 目录结构：
  - `Core/`：编码枚举、CRC、压缩、加密、哈希、异常、操作结果
  - `Codec/`：`ISaveBlobSerializer` 与 Protobuf/Json codec
  - `Container/`：容器格式、Entry 头、Writer/Reader、选项
  - `Storage/`：原子写、路径安全
  - `Slot/`：槽位元数据、清单、Builder、Store
  - `Session/`：`SaveSession`
  - `Migration/`：`SaveMigrationRegistry`
  - `Legacy/`：旧 `SaveManager` API、配置、枚举、元数据、字符串序列化器
- 示例从运行时程序集移出，放入 `Samples~/Demo`：
  - 示例脚本与预制体整体迁移，保留 `.meta` GUID
  - 新增 `UGS.Save.Examples.asmdef`，仅在导入示例后编译
  - `package.json` 新增 `samples` 入口
  - 预制体中的 `m_TargetAssemblyTypeName` 同步为 `UGS.Save.Examples`
- 移动文件时同步移动 `.meta`，保持 GUID 不变。

## [1.4.1] - 2026-11-30

### 新增

- `SaveSlotStore.UpdateMetadata(slotId, update)`：只更新槽位 manifest（名称/描述/标签），不重建数据文件

## [1.4.0] - 2026-11-30

### 新增

- 新增 `SaveMetadataV2` 与 `SaveFileRecord`：通用槽位元数据/清单，业务信息通过 `Tags` / `CustomData` 承载
- 新增 `SaveSlotBuilder`：在临时槽位目录中写多个容器/原始文件
- 新增 `SaveSlotStore`：目录级原子提交、`manifest.json`、上一代 `.bak`、备份恢复、槽位列表、槽位校验
- 新增 `SavePathUtility`：统一路径安全校验，`SaveSession` 同步复用
- 新增 `SaveContainerWindow`：编辑器容器查看器（Entry 列表、CRC、大小、Flags、内容预览）
- 新增槽位清单、目录提交、备份恢复、路径安全、损坏检测测试

### 变更

- `SaveSession` 路径校验改为复用 `SavePathUtility`
- `SaveCrc32` 新增 `ComputeFile(path)` 流式文件 CRC 计算
- 容器模式文档补充槽位清单与目录级原子提交说明

## [1.3.0] - 2026-11-23

### 新增

- 新增字节/流式序列化接口 `ISaveBlobSerializer`，提供 `ProtobufBlobSerializer` 与 `JsonBlobSerializer`
- 新增保存容器：`SaveContainerWriter` / `SaveContainerReader` / `SaveEntryHeader`
- 容器支持 Entry 表、按 Entry 随机读取、CRC32 校验、GZip 压缩、字节级 AES 加密
- 新增 `SaveStorage`：临时文件 + Flush(true) + 文件替换 + `.bak` 备份 + 备份恢复
- 新增 `SaveSession`：按槽位/文件路径安全读写、串行化并发保护、同步与异步 API
- 新增 `SaveMigrationRegistry`：按 EntryId + FromVersion 链式迁移的通用机制
- 新增 `SaveCrc32`、`SaveCompressionUtility`、`SaveEncryption`、`SaveHash`
- 新增容器、原子写、压缩、加密、损坏注入、迁移、Session 的编辑器测试
- 新增 `Documentation/Container.md`

### 变更

- MemoryPack 序列化改为可选编译：需要定义 `UGS_SAVE_MEMORYPACK` 并引用 MemoryPack 程序集
- 未启用 MemoryPack 时，`SetSaveFormat(SaveFormat.MemoryPack)` 会抛出 `NotSupportedException`，不再导致包无法编译
- `package.json` 版本号与 CHANGELOG 对齐

## [1.2.0] - 2024-05-15

### 新增

- 添加MemoryPack序列化支持
- 新增MemoryPackSaveSerializer类
- 添加MemoryPack序列化文档和示例代码
- 添加com.cysharp.memorypack依赖
- 将JSON序列化从Unity内置JsonUtility更改为Newtonsoft.Json

## [1.1.0] - 2023-12-15

### 新增

- 添加Protobuf序列化支持
- 新增ProtobufSaveSerializer类
- 添加Protobuf序列化文档和示例代码
- 添加protobuf-net依赖

## [1.0.0] - 2023-07-17

### 新增

- 初始版本发布
- 支持存储任意数据结构
- 提供完整的存档管理API（创建、获取、覆盖、删除等）
- 支持多种存档格式（JSON、二进制）
- 可自定义存档路径和格式
- 默认使用用户路径存储存档
- 支持存档加密
- 提供编辑器扩展工具
- 包含示例代码和文档