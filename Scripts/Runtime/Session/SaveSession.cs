//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace UGS.Save
{
    /// <summary>
    /// 面向一个存档根目录的会话。
    /// 负责槽位/文件路径安全、串行化读写、原子写与容器打开。
    /// 与静态 SaveManager 并存：新代码建议使用 SaveSession，旧 API 保持兼容。
    /// </summary>
    public sealed class SaveSession : IDisposable
    {
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private bool _disposed;

        public string RootPath { get; private set; }

        public SaveContainerOptions Options { get; private set; }

        public SaveSession(string rootPath, SaveContainerOptions options = null)
        {
            if (string.IsNullOrEmpty(rootPath))
            {
                throw new ArgumentException("存档根目录不能为空", "rootPath");
            }

            RootPath = Path.GetFullPath(rootPath);
            Options = (options ?? new SaveContainerOptions()).Clone();

            if (!Directory.Exists(RootPath))
            {
                Directory.CreateDirectory(RootPath);
            }
        }

        /// <summary>
        /// 保存一个容器文件。fileName 允许包含子目录，例如 world/detail_1024.sav。
        /// </summary>
        public SaveOperationResult SaveContainer(
            string slotId,
            string fileName,
            Action<SaveContainerWriter> build,
            bool keepBackup = true)
        {
            CheckDisposed();
            if (build == null)
            {
                throw new ArgumentNullException("build");
            }

            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                SaveStorage.SaveContainer(path, Options, build, keepBackup);
                FileInfo info = new FileInfo(path);
                return SaveOperationResult.Ok(path, info.Exists ? info.Length : 0L);
            }
            catch (Exception ex)
            {
                return SaveOperationResult.Fail(ex);
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<SaveOperationResult> SaveContainerAsync(
            string slotId,
            string fileName,
            Action<SaveContainerWriter> build,
            bool keepBackup = true,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return Task.Run(delegate
            {
                cancellationToken.ThrowIfCancellationRequested();
                return SaveContainer(slotId, fileName, build, keepBackup);
            }, cancellationToken);
        }

        /// <summary>
        /// 读取单个 Entry 并反序列化。
        /// </summary>
        public T LoadEntry<T>(
            string slotId,
            string fileName,
            int entryId,
            ISaveBlobSerializer serializer,
            bool verifyCrc = true) where T : class
        {
            CheckDisposed();
            if (serializer == null)
            {
                throw new ArgumentNullException("serializer");
            }

            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                using (SaveContainerReader reader = SaveContainerReader.Open(path, Options, false))
                {
                    return reader.Read<T>(entryId, serializer, verifyCrc);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<T> LoadEntryAsync<T>(
            string slotId,
            string fileName,
            int entryId,
            ISaveBlobSerializer serializer,
            bool verifyCrc = true,
            CancellationToken cancellationToken = default(CancellationToken)) where T : class
        {
            return Task.Run(delegate
            {
                cancellationToken.ThrowIfCancellationRequested();
                return LoadEntry<T>(slotId, fileName, entryId, serializer, verifyCrc);
            }, cancellationToken);
        }

        public bool TryLoadEntry<T>(
            string slotId,
            string fileName,
            int entryId,
            ISaveBlobSerializer serializer,
            out T data,
            out string error,
            bool verifyCrc = true) where T : class
        {
            data = null;
            error = null;
            try
            {
                data = LoadEntry<T>(slotId, fileName, entryId, serializer, verifyCrc);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 读取 Entry 的原始字节（已解压、已解密）。
        /// </summary>
        public byte[] ReadEntryBytes(
            string slotId,
            string fileName,
            int entryId,
            bool verifyCrc = true)
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                using (SaveContainerReader reader = SaveContainerReader.Open(path, Options, false))
                {
                    return reader.ReadRawBytes(entryId, verifyCrc);
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// 获取容器内的 Entry 头信息快照。适合编辑器/诊断使用。
        /// </summary>
        public List<SaveEntryHeader> GetEntries(string slotId, string fileName)
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                using (SaveContainerReader reader = SaveContainerReader.Open(path, Options, false))
                {
                    List<SaveEntryHeader> result = new List<SaveEntryHeader>(reader.Entries.Count);
                    for (int i = 0; i < reader.Entries.Count; i++)
                    {
                        result.Add(reader.Entries[i]);
                    }

                    return result;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public bool Exists(string slotId, string fileName)
        {
            CheckDisposed();
            return File.Exists(GetFilePath(slotId, fileName));
        }

        public bool Delete(string slotId, string fileName, bool deleteBackup = true)
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                bool deleted = SaveStorage.TryDelete(path);
                if (deleteBackup)
                {
                    SaveStorage.TryDelete(SaveStorage.GetBackupPath(path));
                }

                return deleted;
            }
            finally
            {
                _gate.Release();
            }
        }

        public bool Validate(string slotId, string fileName, out string error)
        {
            CheckDisposed();
            _gate.Wait();
            try
            {
                string path = GetFilePath(slotId, fileName);
                return SaveStorage.TryValidateContainer(path, Options, out error);
            }
            finally
            {
                _gate.Release();
            }
        }

        public string GetSlotPath(string slotId)
        {
            SavePathUtility.ValidateSegment(slotId, "slotId");
            return SavePathUtility.CombineSafe(RootPath, slotId);
        }

        public string GetFilePath(string slotId, string fileName)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                throw new ArgumentException("文件名不能为空", "fileName");
            }

            string slotPath = GetSlotPath(slotId);
            return SavePathUtility.CombineSafe(slotPath, fileName);
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _gate.Dispose();
        }

        private void CheckDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SaveSession");
            }
        }
    }
}
