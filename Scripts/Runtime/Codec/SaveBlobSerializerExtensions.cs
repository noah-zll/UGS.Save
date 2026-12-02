//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;

namespace UGS.Save
{
    /// <summary>
    /// ISaveBlobSerializer 的字节数组便捷扩展。
    /// </summary>
    public static class SaveBlobSerializerExtensions
    {
        public static byte[] SerializeToBytes<T>(this ISaveBlobSerializer serializer, T data) where T : class
        {
            if (serializer == null)
            {
                throw new ArgumentNullException("serializer");
            }

            using (MemoryStream output = new MemoryStream())
            {
                serializer.Serialize(output, data);
                return output.ToArray();
            }
        }

        public static T DeserializeFromBytes<T>(this ISaveBlobSerializer serializer, byte[] bytes) where T : class
        {
            if (serializer == null)
            {
                throw new ArgumentNullException("serializer");
            }

            if (bytes == null)
            {
                throw new ArgumentNullException("bytes");
            }

            using (MemoryStream input = new MemoryStream(bytes, false))
            {
                return serializer.Deserialize<T>(input);
            }
        }
    }
}
