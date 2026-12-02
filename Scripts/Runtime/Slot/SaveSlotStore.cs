//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;

namespace UGS.Save
{
    /// <summary>
    /// 槽位级存储：一个槽位 = 一个目录（manifest.json + 若干容器/原始文件）。
    /// 保存时先写临时目录，成功后整体替换槽位目录，并保留上一代 .bak。
    /// 包侧只管理通用文件与元数据，业务标签放进 SaveMetadataV2.Tags。
    /// </summary>
    public sealed class SaveSlotStore : IDisposable
    {
        public const string ManifestFileName = "manifest.json";

        private const string TempPrefix = ".tmp_";
        private const string BackupSuffix = ".bak";
        private const string RestoreSuffix = ".restore";

        private static readonly JsonSerializerSettings JsonSettings = CreateJsonSettings();

        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private bool _disposed;

        public string RootPath { get; private set; }

        public SaveContainerOptions Options { get; private set; }

        public SaveSlotStore(string rootPath, SaveContainerOptions options = null)
        {
            if (string.IsNullOrEmpty(rootPath))
            {
                throw new ArgumentException("槽位根目录不能为空", "rootPath");
            }

            RootPath = Path.GetFullPath(rootPath);
            Options = (options ?? new SaveContainerOptions()).Clone();
            SavePathUtility.EnsureDirectory(RootPath);
        }

        /// <summary>
        /// 保存槽位：build 在临时目录中写文件，成功后整体替换槽位目录。
        /// </summary>
        public SaveOperationResult SaveSlot(
            string slotId,
            SaveMetadataV2 metadata,
            Action<SaveSlotBuilder> build,
            bool keepBackup = true)
        {
            CheckDisposed();
            if (metadata == null)
            {
                throw new ArgumentNullException("metadata");
            }

            if (build == null)
            {
                throw new ArgumentNullException("build");
            }

            SavePathUtility.ValidateSegment(slotId, "slotId");

            _gate.Wait();
            string tempDir = null;
            try
            {
                SaveMetadataV2 existing = null;
                try
                {
                    existing = LoadMetadataInternal(slotId);
                }
                catch
                {
                    // 旧 manifest 损坏时不阻塞覆盖保存。
                    existing = null;
                }

                tempDir = BuildTempDirPath(slotId);
                Directory.CreateDirectory(tempDir);

                SaveSlotBuilder builder = new SaveSlotBuilder(tempDir, Options);
                build(builder);

                metadata.Normalize();
                metadata.SlotId = slotId;
                if (string.IsNullOrEmpty(metadata.Name))
                {
                    metadata.Name = slotId;
                }

                if (existing != null)
                {
                    metadata.CreationTimeUtc = existing.CreationTimeUtc;
                }

                metadata.Files = new List<SaveFileRecord>(builder.Files);
                metadata.TotalBytes = builder.TotalBytes;
                metadata.LastWriteTimeUtc = DateTime.UtcNow;

                WriteManifest(tempDir, metadata);

                string slotDir = GetSlotPathInternal(slotId);
                CommitSlot(tempDir, slotDir, keepBackup);
                tempDir = null;

                return SaveOperationResult.Ok(slotDir, metadata.TotalBytes);
            }
            catch (Exception ex)
            {
                if (tempDir != null)
                {
                    TryDeleteDirectory(tempDir);
                }

                return SaveOperationResult.Fail(ex);
            }
            finally
            {
                _gate.Release();
            }
        }

        public Task<SaveOperationResult> SaveSlotAsync(
            string slotId,
            SaveMetadataV2 metadata,
            Action<SaveSlotBuilder> build,
            bool keepBackup = true,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            return Task.Run(delegate
            {
                cancellationToken.ThrowIfCancellationRequested();
                return SaveSlot(slotId, metadata, build, keepBackup);
            }, cancellationToken);
        }

        public SaveMetadataV2 LoadMetadata(string slotId)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");

            _gate.Wait();
            try
            {
                return LoadMetadataInternal(slotId);
            }
            finally
            {
                _gate.Release();
            }
        }

        public bool TryLoadMetadata(string slotId, out SaveMetadataV2 metadata, out string error)
        {
            metadata = null;
            error = null;
            try
            {
                metadata = LoadMetadata(slotId);
                if (metadata == null)
                {
                    error = "槽位不存在或 manifest 缺失: " + slotId;
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>
        /// 读取所有带 manifest 的槽位元数据，按最后写入时间倒序。
        /// 损坏的 manifest 会被跳过，可用 TryLoadMetadata 单独诊断。
        /// </summary>
        public List<SaveMetadataV2> LoadAllMetadata()
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                List<SaveMetadataV2> result = new List<SaveMetadataV2>();
                string[] directories = Directory.GetDirectories(RootPath);
                for (int i = 0; i < directories.Length; i++)
                {
                    string name = Path.GetFileName(directories[i]);
                    if (IsInternalDirectory(name))
                    {
                        continue;
                    }

                    try
                    {
                        SaveMetadataV2 metadata = LoadMetadataInternal(name);
                        if (metadata != null)
                        {
                            result.Add(metadata);
                        }
                    }
                    catch
                    {
                        // 损坏槽位跳过，避免影响其他槽位展示。
                    }
                }

                result.Sort(delegate(SaveMetadataV2 a, SaveMetadataV2 b)
                {
                    return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
                });

                return result;
            }
            finally
            {
                _gate.Release();
            }
        }

        public List<string> ListSlotIds()
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                List<string> result = new List<string>();
                string[] directories = Directory.GetDirectories(RootPath);
                for (int i = 0; i < directories.Length; i++)
                {
                    string name = Path.GetFileName(directories[i]);
                    if (IsInternalDirectory(name))
                    {
                        continue;
                    }

                    if (File.Exists(Path.Combine(directories[i], ManifestFileName)))
                    {
                        result.Add(name);
                    }
                }

                return result;
            }
            finally
            {
                _gate.Release();
            }
        }

        /// <summary>
        /// 只更新槽位 manifest（名称、描述、标签等），不重建数据文件。
        /// </summary>
        public SaveOperationResult UpdateMetadata(string slotId, Action<SaveMetadataV2> update)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");
            if (update == null)
            {
                throw new ArgumentNullException("update");
            }

            _gate.Wait();
            try
            {
                SaveMetadataV2 metadata = LoadMetadataInternal(slotId);
                if (metadata == null)
                {
                    return SaveOperationResult.Fail(
                        new FileNotFoundException("槽位不存在或 manifest 缺失: " + slotId));
                }

                update(metadata);
                metadata.Normalize();
                metadata.SlotId = slotId;
                metadata.LastWriteTimeUtc = DateTime.UtcNow;

                string slotDir = GetSlotPathInternal(slotId);
                WriteManifest(slotDir, metadata);
                return SaveOperationResult.Ok(slotDir, metadata.TotalBytes);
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

        public T ReadEntry<T>(
            string slotId,
            string relativePath,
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
                string path = GetFilePathInternal(slotId, relativePath);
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

        public byte[] ReadEntryBytes(
            string slotId,
            string relativePath,
            int entryId,
            bool verifyCrc = true)
        {
            CheckDisposed();

            _gate.Wait();
            try
            {
                string path = GetFilePathInternal(slotId, relativePath);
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
        /// 校验槽位：manifest 存在、文件齐全、大小/CRC 匹配、容器 Entry CRC 正确。
        /// </summary>
        public bool ValidateSlot(string slotId, out string error)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");
            error = null;

            _gate.Wait();
            try
            {
                SaveMetadataV2 metadata = LoadMetadataInternal(slotId);
                if (metadata == null)
                {
                    error = "槽位不存在或 manifest 缺失: " + slotId;
                    return false;
                }

                string slotDir = GetSlotPathInternal(slotId);
                for (int i = 0; i < metadata.Files.Count; i++)
                {
                    SaveFileRecord record = metadata.Files[i];
                    if (record == null || string.IsNullOrEmpty(record.RelativePath))
                    {
                        error = "manifest 中存在空的文件记录";
                        return false;
                    }

                    string path;
                    try
                    {
                        path = SavePathUtility.CombineSafe(slotDir, record.RelativePath);
                    }
                    catch (Exception ex)
                    {
                        error = "文件路径非法(" + record.RelativePath + "): " + ex.Message;
                        return false;
                    }

                    if (!File.Exists(path))
                    {
                        error = "文件缺失: " + record.RelativePath;
                        return false;
                    }

                    FileInfo info = new FileInfo(path);
                    if (record.Size > 0 && info.Length != record.Size)
                    {
                        error = string.Format("文件大小不一致: {0}，期望 {1}，实际 {2}",
                            record.RelativePath, record.Size, info.Length);
                        return false;
                    }

                    if (record.Crc32 != 0 && SaveCrc32.ComputeFile(path) != record.Crc32)
                    {
                        error = "文件 CRC 校验失败: " + record.RelativePath;
                        return false;
                    }

                    if (record.EntryCount > 0 || IsContainerFile(path))
                    {
                        string containerError;
                        if (!SaveStorage.TryValidateContainer(path, Options, out containerError))
                        {
                            error = "容器校验失败(" + record.RelativePath + "): " + containerError;
                            return false;
                        }
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
            finally
            {
                _gate.Release();
            }
        }

        public bool DeleteSlot(string slotId, bool deleteBackup = true)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");

            _gate.Wait();
            try
            {
                bool deleted = false;
                string slotDir = GetSlotPathInternal(slotId);
                if (Directory.Exists(slotDir))
                {
                    Directory.Delete(slotDir, true);
                    deleted = true;
                }

                if (deleteBackup)
                {
                    string backupDir = GetBackupDirPath(slotDir);
                    if (Directory.Exists(backupDir))
                    {
                        Directory.Delete(backupDir, true);
                        deleted = true;
                    }
                }

                return deleted;
            }
            catch
            {
                return false;
            }
            finally
            {
                _gate.Release();
            }
        }

        public bool HasBackup(string slotId)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");
            return Directory.Exists(GetBackupDirPath(GetSlotPathInternal(slotId)));
        }

        /// <summary>
        /// 用上一代 .bak 目录恢复槽位。
        /// </summary>
        public bool RestoreBackup(string slotId)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");

            _gate.Wait();
            try
            {
                string slotDir = GetSlotPathInternal(slotId);
                string backupDir = GetBackupDirPath(slotDir);
                if (!Directory.Exists(backupDir))
                {
                    return false;
                }

                string restoreDir = slotDir + RestoreSuffix;

                if (Directory.Exists(restoreDir))
                {
                    if (!Directory.Exists(slotDir))
                    {
                        try
                        {
                            Directory.Move(restoreDir, slotDir);
                        }
                        catch
                        {
                            return false;
                        }
                    }
                    else
                    {
                        TryDeleteDirectory(restoreDir);
                    }
                }

                bool movedCurrent = false;
                try
                {
                    if (Directory.Exists(slotDir))
                    {
                        Directory.Move(slotDir, restoreDir);
                        movedCurrent = true;
                    }

                    Directory.Move(backupDir, slotDir);
                    TryDeleteDirectory(restoreDir);
                    return true;
                }
                catch
                {
                    if (!Directory.Exists(slotDir) && movedCurrent && Directory.Exists(restoreDir))
                    {
                        try
                        {
                            Directory.Move(restoreDir, slotDir);
                        }
                        catch
                        {
                            // 保留 restoreDir，等待人工恢复。
                        }
                    }

                    return false;
                }
            }
            finally
            {
                _gate.Release();
            }
        }

        public string GetSlotPath(string slotId)
        {
            CheckDisposed();
            SavePathUtility.ValidateSegment(slotId, "slotId");
            return GetSlotPathInternal(slotId);
        }

        public string GetFilePath(string slotId, string relativePath)
        {
            CheckDisposed();
            return GetFilePathInternal(slotId, relativePath);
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

        private SaveMetadataV2 LoadMetadataInternal(string slotId)
        {
            string slotDir = GetSlotPathInternal(slotId);
            string manifestPath = Path.Combine(slotDir, ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                return null;
            }

            string json = File.ReadAllText(manifestPath, Encoding.UTF8);
            SaveMetadataV2 metadata = JsonConvert.DeserializeObject<SaveMetadataV2>(json, JsonSettings);
            if (metadata == null)
            {
                return null;
            }

            metadata.Normalize();
            return metadata;
        }

        private void WriteManifest(string slotDir, SaveMetadataV2 metadata)
        {
            string manifestPath = Path.Combine(slotDir, ManifestFileName);
            string json = JsonConvert.SerializeObject(metadata, JsonSettings);
            byte[] bytes = Encoding.UTF8.GetBytes(json);

            SaveStorage.WriteAtomic(manifestPath, delegate(Stream stream)
            {
                stream.Write(bytes, 0, bytes.Length);
            }, false);
        }

        private void CommitSlot(string tempDir, string slotDir, bool keepBackup)
        {
            if (!Directory.Exists(slotDir))
            {
                Directory.Move(tempDir, slotDir);
                return;
            }

            string oldDir = keepBackup ? GetBackupDirPath(slotDir) : slotDir + RestoreSuffix;
            TryDeleteDirectory(oldDir);
            Directory.Move(slotDir, oldDir);

            try
            {
                Directory.Move(tempDir, slotDir);
            }
            catch
            {
                if (!Directory.Exists(slotDir) && Directory.Exists(oldDir))
                {
                    Directory.Move(oldDir, slotDir);
                }

                throw;
            }

            if (!keepBackup)
            {
                TryDeleteDirectory(oldDir);
            }
        }

        private string GetSlotPathInternal(string slotId)
        {
            return SavePathUtility.CombineSafe(RootPath, slotId);
        }

        private string GetFilePathInternal(string slotId, string relativePath)
        {
            SavePathUtility.ValidateSegment(slotId, "slotId");
            if (string.IsNullOrEmpty(relativePath))
            {
                throw new ArgumentException("相对路径不能为空", "relativePath");
            }

            string slotDir = GetSlotPathInternal(slotId);
            return SavePathUtility.CombineSafe(slotDir, relativePath);
        }

        private string BuildTempDirPath(string slotId)
        {
            return Path.Combine(RootPath, TempPrefix + slotId + "_" + Guid.NewGuid().ToString("N"));
        }

        private static string GetBackupDirPath(string slotDir)
        {
            return slotDir + BackupSuffix;
        }

        private static bool IsInternalDirectory(string name)
        {
            if (string.IsNullOrEmpty(name) || name.StartsWith(".", StringComparison.Ordinal))
            {
                return true;
            }

            return name.EndsWith(BackupSuffix, StringComparison.OrdinalIgnoreCase) ||
                   name.EndsWith(RestoreSuffix, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsContainerFile(string path)
        {
            try
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                {
                    if (stream.Length < SaveContainerFormat.MagicBytes.Length)
                    {
                        return false;
                    }

                    byte[] magic = new byte[SaveContainerFormat.MagicBytes.Length];
                    int read = stream.Read(magic, 0, magic.Length);
                    if (read != magic.Length)
                    {
                        return false;
                    }

                    for (int i = 0; i < magic.Length; i++)
                    {
                        if (magic[i] != SaveContainerFormat.MagicBytes[i])
                        {
                            return false;
                        }
                    }

                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static void TryDeleteDirectory(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Directory.Exists(path))
                {
                    Directory.Delete(path, true);
                }
            }
            catch
            {
                // 清理失败不覆盖原始异常。
            }
        }

        private static JsonSerializerSettings CreateJsonSettings()
        {
            return new JsonSerializerSettings
            {
                Formatting = Formatting.Indented,
                DateTimeZoneHandling = DateTimeZoneHandling.Utc,
                NullValueHandling = NullValueHandling.Ignore,
            };
        }

        private void CheckDisposed()
        {
            if (_disposed)
            {
                throw new ObjectDisposedException("SaveSlotStore");
            }
        }
    }
}
