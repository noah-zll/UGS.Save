//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;
using System.IO.Compression;

namespace UGS.Save
{
    /// <summary>
    /// Entry 压缩方式。
    /// </summary>
    public enum SaveCompression
    {
        None = 0,
        GZip = 1,
    }

    /// <summary>
    /// 压缩工具。压缩在 Entry 编码之后、加密之前执行。
    /// </summary>
    public static class SaveCompressionUtility
    {
        public static byte[] Compress(byte[] data, SaveCompression compression)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            if (compression == SaveCompression.None)
            {
                return data;
            }

            using (MemoryStream output = new MemoryStream())
            {
                using (GZipStream gzip = new GZipStream(output, CompressionLevel.Fastest, true))
                {
                    gzip.Write(data, 0, data.Length);
                }

                return output.ToArray();
            }
        }

        public static byte[] Decompress(byte[] data, int expectedRawLength, SaveCompression compression)
        {
            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            if (compression == SaveCompression.None)
            {
                return data;
            }

            int capacity = (expectedRawLength > 0 && expectedRawLength <= 16 * 1024 * 1024)
                ? expectedRawLength
                : 0;

            using (MemoryStream input = new MemoryStream(data, false))
            using (GZipStream gzip = new GZipStream(input, CompressionMode.Decompress, false))
            using (MemoryStream output = new MemoryStream(capacity))
            {
                byte[] buffer = new byte[81920];
                int read;
                while ((read = gzip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (expectedRawLength >= 0 && output.Length + read > expectedRawLength)
                    {
                        throw new SaveContainerException("解压后的数据超过头部声明长度");
                    }

                    output.Write(buffer, 0, read);
                }

                return output.ToArray();
            }
        }
    }
}
