//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// Entry 级标志位。
    /// </summary>
    [Flags]
    public enum SaveEntryFlags : byte
    {
        None = 0,

        /// <summary>
        /// 存储字节已经过 GZip 压缩。
        /// </summary>
        Compressed = 1 << 0,

        /// <summary>
        /// 存储字节已经过 AES 加密。
        /// </summary>
        Encrypted = 1 << 1,
    }
}
