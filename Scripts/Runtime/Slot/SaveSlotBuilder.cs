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
    /// 槽位构建器：把多个容器/原始文件写入一个临时槽位目录。
    /// 由 SaveSlotStore 在提交前创建，调用方只负责写文件。
    /// </summary>
    public sealed class SaveSlotBuilder
    {
        private readonly string _rootPath;
        private readonly SaveContainerOptions _options;
        private readonly List<SaveFileRecord> _files = new List<SaveFileRecord>();
        private readonly HashSet<string> _relativePaths =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal SaveSlotBuilder(string rootPath, SaveContainerOptions options)
        {
            if (string.IsNullOrEmpty(rootPath))
            {
                throw new ArgumentException("槽位临时目录不能为空", "rootPath");
            }

            _rootPath = Path.GetFullPath(rootPath);
            _options = (options ?? new SaveContainerOptions()).Clone();
            SavePathUtility.EnsureDirectory(_rootPath);
        }

        public string RootPath
        {
            get { return _rootPath; }
        }

        public IList<SaveFileRecord> Files
        {
            get { return _files.AsReadOnly(); }
        }

        public long TotalBytes
        {
            get
            {
                long total = 0;
                for (int i = 0; i < _files.Count; i++)
                {
                    total += _files[i].Size;
                }

                return total;
            }
        }

        /// <summary>
        /// 写入一个容器文件。
        /// </summary>
        public void WriteContainer(
            string relativePath,
            Action<SaveContainerWriter> build,
            SaveContainerOptions overrideOptions = null)
        {
            if (build == null)
            {
                throw new ArgumentNullException("build");
            }

            string normalized = NormalizeRelativePath(relativePath);
            string fullPath = SavePathUtility.CombineSafe(_rootPath, normalized);
            SavePathUtility.EnsureDirectory(Path.GetDirectoryName(fullPath));

            SaveContainerOptions effectiveOptions = (overrideOptions ?? _options).Clone();
            int entryCount = 0;

            SaveStorage.SaveContainer(fullPath, effectiveOptions, delegate(SaveContainerWriter writer)
            {
                build(writer);
                entryCount = writer.EntryCount;
            }, false);

            AddFileRecord(normalized, fullPath, entryCount);
        }

        /// <summary>
        /// 写入一段原始字节（非容器）。
        /// </summary>
        public void WriteRaw(string relativePath, byte[] contents)
        {
            if (contents == null)
            {
                throw new ArgumentNullException("contents");
            }

            string normalized = NormalizeRelativePath(relativePath);
            string fullPath = SavePathUtility.CombineSafe(_rootPath, normalized);
            SavePathUtility.EnsureDirectory(Path.GetDirectoryName(fullPath));

            SaveStorage.WriteAtomic(fullPath, delegate(Stream stream)
            {
                stream.Write(contents, 0, contents.Length);
            }, false);

            AddFileRecord(normalized, fullPath, 0);
        }

        /// <summary>
        /// 写入文本文件（UTF-8）。
        /// </summary>
        public void WriteText(string relativePath, string text)
        {
            WriteRaw(relativePath, Encoding.UTF8.GetBytes(text ?? string.Empty));
        }

        public string GetPath(string relativePath)
        {
            string normalized = NormalizeRelativePath(relativePath);
            return SavePathUtility.CombineSafe(_rootPath, normalized);
        }

        private string NormalizeRelativePath(string relativePath)
        {
            if (string.IsNullOrEmpty(relativePath))
            {
                throw new ArgumentException("相对路径不能为空", "relativePath");
            }

            string normalized = relativePath.Replace('\\', '/');

            // 提前做一次安全校验，避免真正写盘时才发现越界。
            SavePathUtility.CombineSafe(_rootPath, normalized);

            if (!_relativePaths.Add(normalized))
            {
                throw new ArgumentException("重复写入同一文件: " + normalized, "relativePath");
            }

            return normalized;
        }

        private void AddFileRecord(string relativePath, string fullPath, int entryCount)
        {
            FileInfo info = new FileInfo(fullPath);
            SaveFileRecord record = new SaveFileRecord();
            record.RelativePath = relativePath;
            record.Size = info.Length;
            record.Crc32 = SaveCrc32.ComputeFile(fullPath);
            record.EntryCount = entryCount;
            record.LastWriteTimeUtc = info.LastWriteTimeUtc;
            _files.Add(record);
        }
    }
}
