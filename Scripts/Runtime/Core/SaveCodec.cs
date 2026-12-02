//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

namespace UGS.Save
{
    /// <summary>
    /// 容器内单个 Entry 使用的序列化编码。
    /// 包侧只负责按编码调用对应 codec，不解释业务类型。
    /// </summary>
    public enum SaveCodec : byte
    {
        /// <summary>
        /// 原始字节，由调用方自行负责格式。
        /// </summary>
        Raw = 0,

        /// <summary>
        /// protobuf-net 二进制。
        /// </summary>
        Protobuf = 1,

        /// <summary>
        /// UTF-8 JSON（Newtonsoft）。
        /// </summary>
        Json = 2,

        /// <summary>
        /// MemoryPack 二进制（可选，需要定义 UGS_SAVE_MEMORYPACK）。
        /// </summary>
        MemoryPack = 3,
    }
}
