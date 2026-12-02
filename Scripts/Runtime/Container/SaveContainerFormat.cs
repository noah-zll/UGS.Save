//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

namespace UGS.Save
{
    /// <summary>
    /// 容器格式常量。
    ///
    /// 文件布局（v1）：
    ///   [固定头 40 字节][Entry 载荷...][Entry 表][文件结束]
    ///
    /// 固定头：
    ///   magic(4) | formatVersion(4) | containerFlags(4) | entryCount(4)
    ///   tableOffset(8) | tableLength(4) | tableCrc32(4) | fileLength(8)
    ///
    /// 采用“载荷在前、表在尾部”的布局，写入时可以先顺序写大块载荷，
    /// 最后写 Entry 表并回填固定头，避免把整份存档缓存在内存里。
    /// </summary>
    public static class SaveContainerFormat
    {
        public const byte Magic0 = (byte)'U';
        public const byte Magic1 = (byte)'G';
        public const byte Magic2 = (byte)'S';
        public const byte Magic3 = (byte)'V';

        public const int FormatVersion = 1;
        public const int FixedHeaderSize = 40;
        public const int MaxEntryCount = 1000000;

        public static readonly byte[] MagicBytes = new byte[] { Magic0, Magic1, Magic2, Magic3 };
    }
}
