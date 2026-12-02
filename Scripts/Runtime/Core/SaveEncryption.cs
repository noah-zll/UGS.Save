//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace UGS.Save
{
    /// <summary>
    /// Entry 级字节加密（AES-CBC + PBKDF2）。
    /// 与旧的 EncryptionUtility（字符串 + Base64）并存，供容器格式使用。
    /// 解密失败会抛出异常，不再静默返回原文。
    /// </summary>
    public static class SaveEncryption
    {
        private static readonly byte[] Salt = Encoding.UTF8.GetBytes("UGS_SAVE_CONTAINER_V1");
        private static readonly byte[] PayloadMagic = new byte[] { (byte)'U', (byte)'G', (byte)'E', (byte)'1' };
        private const int Iterations = 10000;
        private const int KeySize = 32;
        private const int IvSize = 16;

        public static byte[] Encrypt(byte[] plainBytes, string password)
        {
            if (plainBytes == null)
            {
                throw new ArgumentNullException("plainBytes");
            }

            if (string.IsNullOrEmpty(password))
            {
                throw new ArgumentException("加密密钥不能为空", "password");
            }

            byte[] plainWithMagic = new byte[PayloadMagic.Length + plainBytes.Length];
            Buffer.BlockCopy(PayloadMagic, 0, plainWithMagic, 0, PayloadMagic.Length);
            Buffer.BlockCopy(plainBytes, 0, plainWithMagic, PayloadMagic.Length, plainBytes.Length);

            using (Aes aes = Aes.Create())
            {
                aes.Key = GenerateKey(password);
                aes.GenerateIV();
                aes.Mode = CipherMode.CBC;
                aes.Padding = PaddingMode.PKCS7;

                using (MemoryStream output = new MemoryStream())
                {
                    output.Write(aes.IV, 0, aes.IV.Length);
                    using (CryptoStream crypto = new CryptoStream(output, aes.CreateEncryptor(), CryptoStreamMode.Write))
                    {
                        crypto.Write(plainWithMagic, 0, plainWithMagic.Length);
                        crypto.FlushFinalBlock();
                    }

                    return output.ToArray();
                }
            }
        }

        public static byte[] Decrypt(byte[] cipherBytes, string password)
        {
            if (cipherBytes == null)
            {
                throw new ArgumentNullException("cipherBytes");
            }

            if (string.IsNullOrEmpty(password))
            {
                throw new ArgumentException("加密密钥不能为空", "password");
            }

            if (cipherBytes.Length <= IvSize)
            {
                throw new SaveContainerException("加密数据长度非法");
            }

            try
            {
                using (Aes aes = Aes.Create())
                {
                    aes.Key = GenerateKey(password);
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;

                    byte[] iv = new byte[IvSize];
                    Buffer.BlockCopy(cipherBytes, 0, iv, 0, IvSize);
                    aes.IV = iv;

                    using (MemoryStream input = new MemoryStream(cipherBytes, IvSize, cipherBytes.Length - IvSize, false))
                    using (CryptoStream crypto = new CryptoStream(input, aes.CreateDecryptor(), CryptoStreamMode.Read))
                    using (MemoryStream output = new MemoryStream())
                    {
                        byte[] buffer = new byte[81920];
                        int read;
                        while ((read = crypto.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, read);
                        }

                        byte[] decrypted = output.ToArray();
                        if (decrypted.Length < PayloadMagic.Length || !MagicEquals(decrypted))
                        {
                            throw new SaveContainerException("解密校验失败，密钥可能不正确");
                        }

                        byte[] plain = new byte[decrypted.Length - PayloadMagic.Length];
                        Buffer.BlockCopy(decrypted, PayloadMagic.Length, plain, 0, plain.Length);
                        return plain;
                    }
                }
            }
            catch (Exception ex)
            {
                throw new SaveContainerException("解密失败，密钥可能不正确", ex);
            }
        }

        private static byte[] GenerateKey(string password)
        {
            using (Rfc2898DeriveBytes derive = new Rfc2898DeriveBytes(password, Salt, Iterations))
            {
                return derive.GetBytes(KeySize);
            }
        }

        private static bool MagicEquals(byte[] decrypted)
        {
            return decrypted[0] == PayloadMagic[0] &&
                   decrypted[1] == PayloadMagic[1] &&
                   decrypted[2] == PayloadMagic[2] &&
                   decrypted[3] == PayloadMagic[3];
        }
    }
}
