//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Text;

namespace UGS.Save
{
    /// <summary>
    /// 容器读取器。构造时解析固定头与 Entry 表，Entry 载荷按需读取。
    /// </summary>
    public sealed class SaveContainerReader : IDisposable
    {
        private readonly Stream _input;
        private readonly bool _leaveOpen;
        private readonly string _encryptionKey;
        private readonly bool _verifyCrc;
        private readonly object _ioLock = new object();
        private readonly List<SaveEntryHeader> _entries = new List<SaveEntryHeader>();
        private readonly Dictionary<int, SaveEntryHeader> _entryById = new Dictionary<int, SaveEntryHeader>();
        private readonly ReadOnlyCollection<SaveEntryHeader> _entriesReadOnly;
        private long _fileLength;
        private bool _disposed;

        /// <summary>
        /// 容器级标志，当前保留。
        /// </summary>
        public uint ContainerFlags { get; private set; }

        public IReadOnlyList<SaveEntryHeader> Entries
        {
            get { return _entriesReadOnly; }
        }

        public long FileLength
        {
            get { return _fileLength; }
        }

        public SaveContainerReader(Stream input, SaveContainerOptions options = null, bool leaveOpen = false)
        {
            if (input == null)
            {
                throw new ArgumentNullException("input");
            }

            if (!input.CanRead || !input.CanSeek)
            {
                throw new ArgumentException("容器输入流必须可读且可 Seek", "input");
            }

            SaveContainerOptions effectiveOptions = options ?? new SaveContainerOptions();
            _input = input;
            _leaveOpen = leaveOpen;
            _encryptionKey = effectiveOptions.EncryptionKey;
            _verifyCrc = effectiveOptions.VerifyCrcOnRead;
            _entriesReadOnly = _entries.AsReadOnly();

            ReadHeaderAndTable();
        }

        public static SaveContainerReader Open(string path, SaveContainerOptions options = null, bool leaveOpen = false)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("容器路径不能为空", "path");
            }

            FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            try
            {
                return new SaveContainerReader(stream, options, leaveOpen);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        public bool TryGetEntry(int entryId, out SaveEntryHeader header)
        {
            return _entryById.TryGetValue(entryId, out header);
        }

        public SaveEntryHeader GetEntry(int entryId)
        {
            SaveEntryHeader header;
            if (!_entryById.TryGetValue(entryId, out header))
            {
                throw new SaveContainerException("找不到 Entry: " + entryId);
            }

            return header;
        }

        /// <summary>
        /// 读取 Entry 的原始载荷（已解压、已解密）。
        /// </summary>
        public byte[] ReadRawBytes(int entryId, bool verifyCrc = true)
        {
            CheckDisposed();
            SaveEntryHeader header = GetEntry(entryId);
            byte[] stored = ReadStoredBytes(header, verifyCrc);

            if (header.IsEncrypted)
            {
                if (string.IsNullOrEmpty(_encryptionKey))
                {
                    throw new SaveContainerException("Entry 已加密，但未提供解密密钥: " + entryId);
                }

                stored = SaveEncryption.Decrypt(stored, _encryptionKey);
            }

            if (header.IsCompressed)
            {
                stored = SaveCompressionUtility.Decompress(stored, header.RawLength, SaveCompression.GZip);
            }

            if (stored.Length != header.RawLength)
            {
                throw new SaveContainerException(string.Format(
                    "Entry 长度校验失败: {0}，期望 {1}，实际 {2}",
                    entryId, header.RawLength, stored.Length));
            }

            return stored;
        }

        /// <summary>
        /// 读取并反序列化 Entry。serializer.Codec 必须与 Entry 记录一致。
        /// </summary>
        public T Read<T>(int entryId, ISaveBlobSerializer serializer, bool verifyCrc = true) where T : class
        {
            if (serializer == null)
            {
                throw new ArgumentNullException("serializer");
            }

            SaveEntryHeader header = GetEntry(entryId);
            if (header.Codec != serializer.Codec)
            {
                throw new SaveContainerException(string.Format(
                    "Entry {0} 的编码是 {1}，与序列化器 {2} 不一致",
                    entryId, header.Codec, serializer.Codec));
            }

            byte[] payload = ReadRawBytes(entryId, verifyCrc);
            using (MemoryStream stream = new MemoryStream(payload, false))
            {
                return serializer.Deserialize<T>(stream);
            }
        }

        /// <summary>
        /// 把 Entry 的原始载荷拷贝到目标流。
        /// </summary>
        public void CopyEntryTo(int entryId, Stream output, bool verifyCrc = true)
        {
            if (output == null)
            {
                throw new ArgumentNullException("output");
            }

            byte[] payload = ReadRawBytes(entryId, verifyCrc);
            output.Write(payload, 0, payload.Length);
        }

        /// <summary>
        /// 读取 Entry 的存储字节（不解压、不解密），用于诊断。
        /// </summary>
        public byte[] ReadStoredBytes(int entryId, bool verifyCrc = true)
        {
            CheckDisposed();
            return ReadStoredBytes(GetEntry(entryId), verifyCrc);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (!_leaveOpen)
            {
                _input.Dispose();
            }
        }

        private void ReadHeaderAndTable()
        {
            _input.Position = 0;
            BinaryReader reader = new BinaryReader(_input, Encoding.UTF8, true);

            byte[] magic = reader.ReadBytes(4);
            if (!MagicEquals(magic))
            {
                throw new SaveContainerException("不是有效的 UGS 存档容器（magic 不匹配）");
            }

            uint formatVersion = reader.ReadUInt32();
            if (formatVersion != SaveContainerFormat.FormatVersion)
            {
                throw new SaveContainerException("不支持的容器格式版本: " + formatVersion);
            }

            ContainerFlags = reader.ReadUInt32();
            int entryCount = reader.ReadInt32();
            long tableOffset = reader.ReadInt64();
            int tableLength = reader.ReadInt32();
            uint tableCrc = reader.ReadUInt32();
            long fileLength = reader.ReadInt64();

            if (entryCount < 0 || entryCount > SaveContainerFormat.MaxEntryCount)
            {
                throw new SaveContainerException("Entry 数量非法: " + entryCount);
            }

            long actualLength = _input.Length;
            if (fileLength != actualLength)
            {
                throw new SaveContainerException(string.Format(
                    "文件长度校验失败，头部 {0}，实际 {1}", fileLength, actualLength));
            }

            if (tableOffset < SaveContainerFormat.FixedHeaderSize ||
                tableLength < 4 ||
                tableOffset + tableLength > fileLength)
            {
                throw new SaveContainerException("Entry 表位置或长度非法");
            }

            _fileLength = fileLength;

            _input.Position = tableOffset;
            byte[] tableBytes = ReadExactly(_input, tableLength);

            if (_verifyCrc && SaveCrc32.Compute(tableBytes) != tableCrc)
            {
                throw new SaveContainerException("Entry 表 CRC 校验失败");
            }

            ParseEntryTable(tableBytes, entryCount, tableOffset);
        }

        private void ParseEntryTable(byte[] tableBytes, int expectedCount, long tableOffset)
        {
            using (MemoryStream stream = new MemoryStream(tableBytes, false))
            using (BinaryReader reader = new BinaryReader(stream, Encoding.UTF8, true))
            {
                int count = reader.ReadInt32();
                if (count != expectedCount)
                {
                    throw new SaveContainerException("Entry 表数量与头部不一致");
                }

                for (int i = 0; i < count; i++)
                {
                    SaveEntryHeader header = new SaveEntryHeader();
                    header.EntryId = reader.ReadInt32();
                    header.Codec = (SaveCodec)reader.ReadByte();
                    header.Flags = (SaveEntryFlags)reader.ReadByte();
                    reader.ReadUInt16(); // reserved
                    header.SchemaVersion = reader.ReadInt32();
                    header.Offset = reader.ReadInt64();
                    header.StoredLength = reader.ReadInt32();
                    header.RawLength = reader.ReadInt32();
                    header.Crc32 = reader.ReadUInt32();
                    header.TypeNameHash = reader.ReadUInt64();
                    header.Name = reader.ReadString();

                    ValidateEntry(header, tableOffset);

                    if (_entryById.ContainsKey(header.EntryId))
                    {
                        throw new SaveContainerException("重复的 EntryId: " + header.EntryId);
                    }

                    _entries.Add(header);
                    _entryById.Add(header.EntryId, header);
                }
            }
        }

        private void ValidateEntry(SaveEntryHeader header, long tableOffset)
        {
            if (header.StoredLength < 0 || header.RawLength < 0)
            {
                throw new SaveContainerException("Entry 长度非法: " + header.EntryId);
            }

            if (header.Offset < SaveContainerFormat.FixedHeaderSize)
            {
                throw new SaveContainerException("Entry 偏移非法: " + header.EntryId);
            }

            if (header.Offset + header.StoredLength > tableOffset ||
                header.Offset + header.StoredLength > _fileLength)
            {
                throw new SaveContainerException("Entry 数据越界: " + header.EntryId);
            }
        }

        private byte[] ReadStoredBytes(SaveEntryHeader header, bool verifyCrc)
        {
            lock (_ioLock)
            {
                _input.Position = header.Offset;
                byte[] stored = ReadExactly(_input, header.StoredLength);

                if (verifyCrc && _verifyCrc && SaveCrc32.Compute(stored) != header.Crc32)
                {
                    throw new SaveContainerException("Entry CRC 校验失败: " + header.EntryId);
                }

                return stored;
            }
        }

        private static byte[] ReadExactly(Stream stream, int count)
        {
            if (count == 0)
            {
                return new byte[0];
            }

            byte[] buffer = new byte[count];
            int total = 0;
            while (total < count)
            {
                int read = stream.Read(buffer, total, count - total);
                if (read <= 0)
                {
                    throw new EndOfStreamException("容器数据提前结束");
                }

                total += read;
            }

            return buffer;
        }

        private static bool MagicEquals(byte[] magic)
        {
            if (magic == null || magic.Length != 4)
            {
                return false;
            }

            return magic[0] == SaveContainerFormat.Magic0 &&
                   magic[1] == SaveContainerFormat.Magic1 &&
                   magic[2] == SaveContainerFormat.Magic2 &&
                   magic[3] == SaveContainerFormat.Magic3;
        }

        private void CheckDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SaveContainerReader");
            }
        }
    }
}
