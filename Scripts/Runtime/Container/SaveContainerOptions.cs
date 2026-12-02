//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;

namespace UGS.Save
{
    /// <summary>
    /// 容器读写选项。
    /// </summary>
    [Serializable]
    public sealed class SaveContainerOptions
    {
        /// <summary>
        /// 是否对 Entry 字节加密。
        /// </summary>
        public bool Encrypt;

        /// <summary>
        /// 加密密钥。Encrypt 为 true 时不能为空。
        /// </summary>
        public string EncryptionKey;

        /// <summary>
        /// 是否默认压缩。单个 Entry 仍可通过参数覆盖。
        /// </summary>
        public bool CompressByDefault;

        /// <summary>
        /// 达到该字节数才考虑压缩。
        /// </summary>
        public int CompressionThresholdBytes = 4096;

        /// <summary>
        /// 读取时是否校验 CRC。
        /// </summary>
        public bool VerifyCrcOnRead = true;

        public SaveContainerOptions()
        {
            EncryptionKey = string.Empty;
        }

        public void ValidateForWrite()
        {
            if (Encrypt && string.IsNullOrEmpty(EncryptionKey))
            {
                throw new ArgumentException("启用加密时必须提供 EncryptionKey");
            }

            if (CompressionThresholdBytes < 0)
            {
                throw new ArgumentOutOfRangeException("CompressionThresholdBytes");
            }
        }

        public SaveContainerOptions Clone()
        {
            SaveContainerOptions clone = new SaveContainerOptions();
            clone.Encrypt = Encrypt;
            clone.EncryptionKey = EncryptionKey;
            clone.CompressByDefault = CompressByDefault;
            clone.CompressionThresholdBytes = CompressionThresholdBytes;
            clone.VerifyCrcOnRead = VerifyCrcOnRead;
            return clone;
        }
    }
}
