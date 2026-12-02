//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System.IO;

namespace UGS.Save
{
    /// <summary>
    /// 字节/流式序列化接口。与旧的 ISaveSerializer（字符串）并存。
    /// 容器 Entry 通过该接口把对象编码为字节，避免 Base64 膨胀。
    /// </summary>
    public interface ISaveBlobSerializer
    {
        /// <summary>
        /// 该序列化器对应的容器编码。
        /// </summary>
        SaveCodec Codec { get; }

        /// <summary>
        /// 将对象写入流。
        /// </summary>
        void Serialize<T>(Stream output, T data) where T : class;

        /// <summary>
        /// 从流中读取对象。
        /// </summary>
        T Deserialize<T>(Stream input) where T : class;
    }
}
