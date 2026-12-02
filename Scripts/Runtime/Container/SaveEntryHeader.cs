//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// 容器内单个 Entry 的描述信息（写入文件尾部的 Entry 表）。
    /// </summary>
    [Serializable]
    public sealed class SaveEntryHeader
    {
        /// <summary>
        /// 业务侧 EntryId，包侧不解释其含义。
        /// </summary>
        public int EntryId;

        /// <summary>
        /// 载荷编码。
        /// </summary>
        public SaveCodec Codec;

        /// <summary>
        /// 压缩/加密标志。
        /// </summary>
        public SaveEntryFlags Flags;

        /// <summary>
        /// 业务侧数据结构版本。
        /// </summary>
        public int SchemaVersion;

        /// <summary>
        /// 存储载荷相对文件起点的偏移。
        /// </summary>
        public long Offset;

        /// <summary>
        /// 实际写入文件的字节数（压缩/加密后）。
        /// </summary>
        public int StoredLength;

        /// <summary>
        /// 原始载荷字节数（压缩/加密前）。
        /// </summary>
        public int RawLength;

        /// <summary>
        /// 存储载荷的 CRC32。
        /// </summary>
        public uint Crc32;

        /// <summary>
        /// 类型名稳定哈希，仅用于诊断。
        /// </summary>
        public ulong TypeNameHash;

        /// <summary>
        /// Entry 名称，仅用于诊断与编辑器展示。
        /// </summary>
        public string Name;

        public SaveEntryHeader()
        {
            Name = string.Empty;
        }

        public bool IsCompressed
        {
            get { return (Flags & SaveEntryFlags.Compressed) != 0; }
        }

        public bool IsEncrypted
        {
            get { return (Flags & SaveEntryFlags.Encrypted) != 0; }
        }

        public override string ToString()
        {
            return string.Format(
                "EntryId={0}, Codec={1}, Schema={2}, Offset={3}, Stored={4}, Raw={5}, Flags={6}, Name={7}",
                EntryId, Codec, SchemaVersion, Offset, StoredLength, RawLength, Flags, Name);
        }
    }
}
