//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;
using ProtoBuf;

namespace UGS.Save
{
    /// <summary>
    /// protobuf-net 字节/流式序列化器。
    /// 不做 Base64 转换，适合容器 Entry。
    /// </summary>
    public class ProtobufBlobSerializer : ISaveBlobSerializer
    {
        public SaveCodec Codec
        {
            get { return SaveCodec.Protobuf; }
        }

        public void Serialize<T>(Stream output, T data) where T : class
        {
            if (output == null)
            {
                throw new ArgumentNullException("output");
            }

            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            Serializer.Serialize(output, data);
        }

        public T Deserialize<T>(Stream input) where T : class
        {
            if (input == null)
            {
                throw new ArgumentNullException("input");
            }

            return Serializer.Deserialize<T>(input);
        }
    }
}
