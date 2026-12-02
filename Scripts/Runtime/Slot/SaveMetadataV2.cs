//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;

namespace UGS.Save
{
    /// <summary>
    /// 通用槽位元数据（manifest.json）。
    /// 包侧只放通用字段；种子、生成版本、配置指纹、worldCacheId 等业务信息
    /// 放进 Tags 或 CustomData，不污染包结构。
    /// </summary>
    [Serializable]
    public sealed class SaveMetadataV2
    {
        public const int CurrentFormatVersion = 1;

        public int FormatVersion;

        public string SlotId;

        public string Name;

        public string Description;

        public DateTime CreationTimeUtc;

        public DateTime LastWriteTimeUtc;

        /// <summary>
        /// 业务标签，例如 worldSeed / worldGenVersion / configFingerprint。
        /// </summary>
        public Dictionary<string, string> Tags;

        /// <summary>
        /// 业务自定义元数据（可选）。小数据才放这里，大块数据应作为 Entry。
        /// </summary>
        public byte[] CustomData;

        /// <summary>
        /// 槽位内文件清单。
        /// </summary>
        public List<SaveFileRecord> Files;

        /// <summary>
        /// 清单内文件总字节数。
        /// </summary>
        public long TotalBytes;

        public SaveMetadataV2()
        {
            FormatVersion = CurrentFormatVersion;
            SlotId = string.Empty;
            Name = string.Empty;
            Description = string.Empty;
            CreationTimeUtc = DateTime.UtcNow;
            LastWriteTimeUtc = DateTime.UtcNow;
            Tags = new Dictionary<string, string>(StringComparer.Ordinal);
            Files = new List<SaveFileRecord>();
        }

        public static SaveMetadataV2 Create(string slotId, string name = "", string description = "")
        {
            SaveMetadataV2 metadata = new SaveMetadataV2();
            metadata.SlotId = slotId ?? string.Empty;
            metadata.Name = string.IsNullOrEmpty(name) ? metadata.SlotId : name;
            metadata.Description = description ?? string.Empty;
            return metadata;
        }

        public void SetTag(string key, string value)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("Tag 键不能为空", "key");
            }

            if (Tags == null)
            {
                Tags = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            Tags[key] = value ?? string.Empty;
        }

        public bool TryGetTag(string key, out string value)
        {
            value = null;
            return Tags != null && key != null && Tags.TryGetValue(key, out value);
        }

        public SaveFileRecord GetFile(string relativePath)
        {
            if (Files == null || string.IsNullOrEmpty(relativePath))
            {
                return null;
            }

            for (int i = 0; i < Files.Count; i++)
            {
                if (string.Equals(Files[i].RelativePath, relativePath, StringComparison.OrdinalIgnoreCase))
                {
                    return Files[i];
                }
            }

            return null;
        }

        /// <summary>
        /// 反序列化后修正空字段。
        /// </summary>
        public void Normalize()
        {
            if (FormatVersion <= 0)
            {
                FormatVersion = CurrentFormatVersion;
            }

            if (SlotId == null)
            {
                SlotId = string.Empty;
            }

            if (Name == null)
            {
                Name = string.Empty;
            }

            if (Description == null)
            {
                Description = string.Empty;
            }

            if (Tags == null)
            {
                Tags = new Dictionary<string, string>(StringComparer.Ordinal);
            }

            if (Files == null)
            {
                Files = new List<SaveFileRecord>();
            }

            if (CreationTimeUtc == default(DateTime))
            {
                CreationTimeUtc = DateTime.UtcNow;
            }

            if (LastWriteTimeUtc == default(DateTime))
            {
                LastWriteTimeUtc = CreationTimeUtc;
            }

            for (int i = 0; i < Files.Count; i++)
            {
                SaveFileRecord file = Files[i];
                if (file == null)
                {
                    Files.RemoveAt(i);
                    i--;
                    continue;
                }

                if (file.RelativePath == null)
                {
                    file.RelativePath = string.Empty;
                }
            }
        }

        public override string ToString()
        {
            return string.Format(
                "SlotId={0}, Name={1}, Files={2}, TotalBytes={3}, LastWrite={4:O}",
                SlotId, Name, Files != null ? Files.Count : 0, TotalBytes, LastWriteTimeUtc);
        }
    }
}
