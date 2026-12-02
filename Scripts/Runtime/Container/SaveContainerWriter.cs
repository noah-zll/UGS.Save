//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace UGS.Save
{
    /// <summary>
    /// 容器写入器。调用方按 Entry 逐个写入，最后 Commit。
    /// 载荷按顺序写在前部，Entry 表与固定头在 Commit 时写入/回填。
    /// </summary>
    public sealed class SaveContainerWriter : IDisposable
    {
        private readonly Stream _output;
        private readonly bool _leaveOpen;
        private readonly SaveContainerOptions _options;
        private readonly List<SaveEntryHeader> _entries = new List<SaveEntryHeader>();
        private readonly HashSet<int> _entryIds = new HashSet<int>();
        private bool _committed;
        private bool _disposed;

        public SaveContainerWriter(Stream output, SaveContainerOptions options = null, bool leaveOpen = true)
        {
            if (output == null)
            {
                throw new ArgumentNullException("output");
            }

            if (!output.CanWrite || !output.CanSeek)
            {
                throw new ArgumentException("容器输出流必须可写且可 Seek", "output");
            }

            _output = output;
            _leaveOpen = leaveOpen;
            _options = options ?? new SaveContainerOptions();
            _options.ValidateForWrite();

            // 预留固定头，Commit 时回填。
            byte[] placeholder = new byte[SaveContainerFormat.FixedHeaderSize];
            _output.Write(placeholder, 0, placeholder.Length);
        }

        public SaveContainerOptions Options
        {
            get { return _options; }
        }

        public int EntryCount
        {
            get { return _entries.Count; }
        }

        public IList<SaveEntryHeader> Entries
        {
            get { return _entries.AsReadOnly(); }
        }

        /// <summary>
        /// 写入一段原始字节。
        /// </summary>
        /// <param name="entryId">业务 EntryId。</param>
        /// <param name="payload">原始载荷（未压缩、未加密）。</param>
        /// <param name="codec">载荷编码；Raw 表示调用方自行处理格式。</param>
        /// <param name="schemaVersion">业务结构版本。</param>
        /// <param name="name">诊断名称。</param>
        /// <param name="compress">是否压缩；null 表示使用 Options.CompressByDefault。</param>
        /// <param name="typeNameHash">类型名稳定哈希，仅用于诊断。</param>
        public void AddEntryRaw(
            int entryId,
            byte[] payload,
            SaveCodec codec,
            int schemaVersion,
            string name = null,
            bool? compress = null,
            ulong typeNameHash = 0UL)
        {
            CheckWritable();
            if (payload == null)
            {
                throw new ArgumentNullException("payload");
            }

            if (!_entryIds.Add(entryId))
            {
                throw new ArgumentException("重复的 EntryId: " + entryId, "entryId");
            }

            bool shouldCompress = compress.HasValue
                ? compress.Value
                : (_options.CompressByDefault && payload.Length >= _options.CompressionThresholdBytes);

            bool compressed = false;
            byte[] stored = payload;
            if (shouldCompress && payload.Length > 0)
            {
                byte[] compressedBytes = SaveCompressionUtility.Compress(payload, SaveCompression.GZip);
                if (compressedBytes.Length < payload.Length)
                {
                    stored = compressedBytes;
                    compressed = true;
                }
            }

            bool encrypted = false;
            if (_options.Encrypt)
            {
                stored = SaveEncryption.Encrypt(stored, _options.EncryptionKey);
                encrypted = true;
            }

            SaveEntryFlags flags = SaveEntryFlags.None;
            if (compressed)
            {
                flags |= SaveEntryFlags.Compressed;
            }

            if (encrypted)
            {
                flags |= SaveEntryFlags.Encrypted;
            }

            long offset = _output.Position;
            _output.Write(stored, 0, stored.Length);

            SaveEntryHeader header = new SaveEntryHeader();
            header.EntryId = entryId;
            header.Codec = codec;
            header.Flags = flags;
            header.SchemaVersion = schemaVersion;
            header.Offset = offset;
            header.StoredLength = stored.Length;
            header.RawLength = payload.Length;
            header.Crc32 = SaveCrc32.Compute(stored);
            header.TypeNameHash = typeNameHash;
            header.Name = name ?? string.Empty;

            _entries.Add(header);
        }

        /// <summary>
        /// 序列化对象并写入 Entry。
        /// </summary>
        public void AddEntry<T>(
            int entryId,
            T data,
            ISaveBlobSerializer serializer,
            int schemaVersion,
            string name = null,
            bool? compress = null) where T : class
        {
            if (serializer == null)
            {
                throw new ArgumentNullException("serializer");
            }

            byte[] payload = serializer.SerializeToBytes(data);
            string typeName = typeof(T).FullName ?? typeof(T).Name;
            AddEntryRaw(
                entryId,
                payload,
                serializer.Codec,
                schemaVersion,
                name ?? typeof(T).Name,
                compress,
                SaveHash.Fnv1a64(typeName));
        }

        /// <summary>
        /// 写 Entry 表并回填固定头。成功后才应把临时文件替换为正式文件。
        /// </summary>
        public void Commit()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SaveContainerWriter");
            }

            if (_committed)
            {
                return;
            }

            byte[] tableBytes = BuildEntryTable();
            long tableOffset = _output.Position;
            _output.Write(tableBytes, 0, tableBytes.Length);
            uint tableCrc = SaveCrc32.Compute(tableBytes);
            long fileLength = _output.Position;

            _output.Position = 0;
            using (BinaryWriter writer = new BinaryWriter(_output, Encoding.UTF8, true))
            {
                writer.Write(SaveContainerFormat.MagicBytes);
                writer.Write(SaveContainerFormat.FormatVersion);
                writer.Write(0u); // container flags，预留给未来
                writer.Write(_entries.Count);
                writer.Write(tableOffset);
                writer.Write(tableBytes.Length);
                writer.Write(tableCrc);
                writer.Write(fileLength);
            }

            _output.Position = fileLength;
            _output.Flush();
            _committed = true;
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
                _output.Dispose();
            }
        }

        private byte[] BuildEntryTable()
        {
            using (MemoryStream stream = new MemoryStream())
            {
                using (BinaryWriter writer = new BinaryWriter(stream, Encoding.UTF8, true))
                {
                    writer.Write(_entries.Count);
                    for (int i = 0; i < _entries.Count; i++)
                    {
                        SaveEntryHeader entry = _entries[i];
                        writer.Write(entry.EntryId);
                        writer.Write((byte)entry.Codec);
                        writer.Write((byte)entry.Flags);
                        writer.Write((ushort)0);
                        writer.Write(entry.SchemaVersion);
                        writer.Write(entry.Offset);
                        writer.Write(entry.StoredLength);
                        writer.Write(entry.RawLength);
                        writer.Write(entry.Crc32);
                        writer.Write(entry.TypeNameHash);
                        writer.Write(entry.Name ?? string.Empty);
                    }
                }

                return stream.ToArray();
            }
        }

        private void CheckWritable()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SaveContainerWriter");
            }

            if (_committed)
            {
                throw new InvalidOperationException("容器已经 Commit，不能再写入 Entry");
            }
        }
    }
}
