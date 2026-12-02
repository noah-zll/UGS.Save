//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System.IO;

namespace UGS.Save
{
    /// <summary>
    /// IEEE CRC32（多项式 0xEDB88320）。
    /// 用于 Entry 数据与容器头校验，不承担防篡改职责。
    /// </summary>
    public static class SaveCrc32
    {
        private static readonly uint[] Table = CreateTable();

        public static uint Compute(byte[] data)
        {
            if (data == null)
            {
                return 0u;
            }

            return Compute(data, 0, data.Length);
        }

        public static uint Compute(byte[] data, int offset, int count)
        {
            return Append(0u, data, offset, count);
        }

        /// <summary>
        /// 流式计算文件 CRC32。
        /// </summary>
        public static uint ComputeFile(string path)
        {
            using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                byte[] buffer = new byte[65536];
                uint crc = 0;
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    crc = Append(crc, buffer, 0, read);
                }

                return crc;
            }
        }

        /// <summary>
        /// 增量计算：传入上一段结果的 CRC，追加一段新数据。
        /// 首次调用时 crc 传 0。
        /// </summary>
        public static uint Append(uint crc, byte[] data, int offset, int count)
        {
            if (data == null || count <= 0)
            {
                return crc;
            }

            uint current = crc ^ 0xFFFFFFFFu;
            int end = offset + count;
            for (int i = offset; i < end; i++)
            {
                current = Table[(current ^ data[i]) & 0xFF] ^ (current >> 8);
            }

            return current ^ 0xFFFFFFFFu;
        }

        private static uint[] CreateTable()
        {
            uint[] table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint value = i;
                for (int bit = 0; bit < 8; bit++)
                {
                    if ((value & 1u) != 0u)
                    {
                        value = 0xEDB88320u ^ (value >> 1);
                    }
                    else
                    {
                        value = value >> 1;
                    }
                }

                table[i] = value;
            }

            return table;
        }
    }
}
