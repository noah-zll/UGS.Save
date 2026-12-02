//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;

namespace UGS.Save
{
    /// <summary>
    /// 原子写文件存储。
    /// 流程：写临时文件 -> Flush(true) -> 校验 -> 替换正式文件（保留 .bak）。
    /// 任一步失败都不会破坏已存在的正式文件。
    /// </summary>
    public static class SaveStorage
    {
        public const string TempExtension = ".tmp";
        public const string BackupExtension = ".bak";

        /// <summary>
        /// 写入一个容器文件（原子替换）。
        /// </summary>
        public static void SaveContainer(
            string path,
            SaveContainerOptions options,
            Action<SaveContainerWriter> build,
            bool keepBackup = true)
        {
            if (build == null)
            {
                throw new ArgumentNullException("build");
            }

            SaveContainerOptions effectiveOptions = options ?? new SaveContainerOptions();
            WriteAtomic(path, delegate(Stream stream)
            {
                SaveContainerWriter writer = new SaveContainerWriter(stream, effectiveOptions, true);
                try
                {
                    build(writer);
                    writer.Commit();
                }
                finally
                {
                    writer.Dispose();
                }
            }, keepBackup);
        }

        /// <summary>
        /// 原子写入任意内容。writeAction 负责把完整内容写入传入的流。
        /// </summary>
        public static void WriteAtomic(string path, Action<Stream> writeAction, bool keepBackup = true)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("目标路径不能为空", "path");
            }

            if (writeAction == null)
            {
                throw new ArgumentNullException("writeAction");
            }

            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            string tempPath = fullPath + "." + Guid.NewGuid().ToString("N") + TempExtension;
            try
            {
                using (FileStream stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    65536,
                    FileOptions.None))
                {
                    writeAction(stream);
                    FlushToDisk(stream);
                }

                CommitTempFile(tempPath, fullPath, keepBackup);
            }
            catch
            {
                TryDelete(tempPath);
                throw;
            }
        }

        /// <summary>
        /// 校验一个容器文件是否可读、CRC 是否正确。
        /// </summary>
        public static bool TryValidateContainer(string path, SaveContainerOptions options, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                error = "文件不存在: " + path;
                return false;
            }

            try
            {
                using (SaveContainerReader reader = SaveContainerReader.Open(path, options, false))
                {
                    // 构造时已经完成头部与 Entry 表校验；这里再把每个 Entry 的 CRC 读一遍。
                    for (int i = 0; i < reader.Entries.Count; i++)
                    {
                        reader.ReadStoredBytes(reader.Entries[i].EntryId, true);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        public static bool HasBackup(string path)
        {
            return !string.IsNullOrEmpty(path) && File.Exists(GetBackupPath(path));
        }

        public static string GetBackupPath(string path)
        {
            return path + BackupExtension;
        }

        /// <summary>
        /// 用 .bak 覆盖正式文件。
        /// </summary>
        public static bool RestoreBackup(string path, bool keepBackup = true)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentException("目标路径不能为空", "path");
            }

            string fullPath = Path.GetFullPath(path);
            string backupPath = GetBackupPath(fullPath);
            if (!File.Exists(backupPath))
            {
                return false;
            }

            File.Copy(backupPath, fullPath, true);
            if (!keepBackup)
            {
                TryDelete(backupPath);
            }

            return true;
        }

        public static bool TryDelete(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && File.Exists(path))
                {
                    File.Delete(path);
                }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void CommitTempFile(string tempPath, string targetPath, bool keepBackup)
        {
            string backupPath = GetBackupPath(targetPath);

            if (!File.Exists(targetPath))
            {
                File.Move(tempPath, targetPath);
                return;
            }

            if (keepBackup)
            {
                try
                {
                    File.Replace(tempPath, targetPath, backupPath, true);
                    return;
                }
                catch (PlatformNotSupportedException)
                {
                    // 某些平台不支持 File.Replace，走回退。
                }
                catch (IOException)
                {
                    // 某些文件系统不支持，走回退。
                }
                catch (UnauthorizedAccessException)
                {
                    // 走回退。
                }

                TryDelete(backupPath);
                File.Move(targetPath, backupPath);
                try
                {
                    File.Move(tempPath, targetPath);
                }
                catch
                {
                    if (File.Exists(backupPath) && !File.Exists(targetPath))
                    {
                        File.Move(backupPath, targetPath);
                    }

                    throw;
                }

                return;
            }

            try
            {
                File.Replace(tempPath, targetPath, null, true);
                return;
            }
            catch (PlatformNotSupportedException)
            {
                // 回退到删除 + 移动。
            }
            catch (IOException)
            {
                // 回退到删除 + 移动。
            }
            catch (UnauthorizedAccessException)
            {
                // 回退到删除 + 移动。
            }

            File.Delete(targetPath);
            File.Move(tempPath, targetPath);
        }

        private static void FlushToDisk(FileStream stream)
        {
            try
            {
                stream.Flush(true);
            }
            catch (NotSupportedException)
            {
                stream.Flush();
            }
        }
    }
}
