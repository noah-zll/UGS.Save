//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// 槽位清单中的单个文件记录。
    /// </summary>
    [Serializable]
    public sealed class SaveFileRecord
    {
        /// <summary>
        /// 相对槽位目录的路径，例如 core.sav 或 world/detail_1024.sav。
        /// </summary>
        public string RelativePath;

        /// <summary>
        /// 文件字节数。
        /// </summary>
        public long Size;

        /// <summary>
        /// 整个文件的 CRC32，用于快速校验；0 表示未计算。
        /// </summary>
        public uint Crc32;

        /// <summary>
        /// 容器内的 Entry 数量；非容器文件为 0。
        /// </summary>
        public int EntryCount;

        /// <summary>
        /// 文件最后写入时间（UTC）。
        /// </summary>
        public DateTime LastWriteTimeUtc;

        public SaveFileRecord()
        {
            RelativePath = string.Empty;
        }
    }
}
