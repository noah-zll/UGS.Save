//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System.Text;

namespace UGS.Save
{
    /// <summary>
    /// 稳定哈希（FNV-1a 64），用于类型名等诊断字段。
    /// 不使用 string.GetHashCode，因为它不保证跨进程/跨平台稳定。
    /// </summary>
    public static class SaveHash
    {
        private const ulong Offset = 14695981039346656037UL;
        private const ulong Prime = 1099511628211UL;

        public static ulong Fnv1a64(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return 0UL;
            }

            return Fnv1a64(Encoding.UTF8.GetBytes(value));
        }

        public static ulong Fnv1a64(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return 0UL;
            }

            ulong hash = Offset;
            for (int i = 0; i < bytes.Length; i++)
            {
                hash ^= bytes[i];
                hash *= Prime;
            }

            return hash;
        }
    }
}
