//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;

namespace UGS.Save
{
    /// <summary>
    /// Entry 原始载荷迁移函数。输入/输出都是已解压、已解密的字节。
    /// </summary>
    public delegate byte[] SaveEntryMigration(byte[] payload);

    /// <summary>
    /// 通用迁移注册表：只提供“按 EntryId + FromVersion 链式执行”的机制。
    /// 具体迁移由游戏侧注册，包不解释业务类型。
    /// </summary>
    public sealed class SaveMigrationRegistry
    {
        private struct MigrationKey : IEquatable<MigrationKey>
        {
            public int EntryId;
            public int FromVersion;

            public bool Equals(MigrationKey other)
            {
                return EntryId == other.EntryId && FromVersion == other.FromVersion;
            }

            public override bool Equals(object obj)
            {
                return obj is MigrationKey && Equals((MigrationKey)obj);
            }

            public override int GetHashCode()
            {
                unchecked
                {
                    return (EntryId * 397) ^ FromVersion;
                }
            }
        }

        private sealed class MigrationStep
        {
            public int ToVersion;
            public SaveEntryMigration Migration;
        }

        private readonly Dictionary<MigrationKey, MigrationStep> _steps =
            new Dictionary<MigrationKey, MigrationStep>();

        private readonly object _lock = new object();

        public int Count
        {
            get
            {
                lock (_lock)
                {
                    return _steps.Count;
                }
            }
        }

        /// <summary>
        /// 注册一条迁移：EntryId 的数据从 fromVersion 升到 toVersion。
        /// </summary>
        public void Register(int entryId, int fromVersion, int toVersion, SaveEntryMigration migration)
        {
            if (migration == null)
            {
                throw new ArgumentNullException("migration");
            }

            if (toVersion <= fromVersion)
            {
                throw new ArgumentException("toVersion 必须大于 fromVersion");
            }

            MigrationKey key = new MigrationKey();
            key.EntryId = entryId;
            key.FromVersion = fromVersion;

            MigrationStep step = new MigrationStep();
            step.ToVersion = toVersion;
            step.Migration = migration;

            lock (_lock)
            {
                if (_steps.ContainsKey(key))
                {
                    throw new ArgumentException(string.Format(
                        "Entry {0} 从版本 {1} 的迁移已经注册", entryId, fromVersion));
                }

                _steps.Add(key, step);
            }
        }

        public bool Unregister(int entryId, int fromVersion)
        {
            MigrationKey key = new MigrationKey();
            key.EntryId = entryId;
            key.FromVersion = fromVersion;

            lock (_lock)
            {
                return _steps.Remove(key);
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _steps.Clear();
            }
        }

        public bool TryGetStep(int entryId, int fromVersion, out int toVersion)
        {
            toVersion = 0;
            MigrationStep step;
            if (!TryGetStepInternal(entryId, fromVersion, out step))
            {
                return false;
            }

            toVersion = step.ToVersion;
            return true;
        }

        /// <summary>
        /// 从 fromVersion 链式迁移到 toVersion。缺失中间步骤时返回 false。
        /// </summary>
        public bool TryMigrate(
            int entryId,
            int fromVersion,
            int toVersion,
            byte[] payload,
            out byte[] result,
            out int resultVersion)
        {
            result = payload;
            resultVersion = fromVersion;

            if (fromVersion == toVersion)
            {
                return true;
            }

            if (fromVersion > toVersion)
            {
                return false;
            }

            int currentVersion = fromVersion;
            byte[] currentPayload = payload;
            const int maxSteps = 128;

            for (int i = 0; i < maxSteps; i++)
            {
                MigrationStep step;
                if (!TryGetStepInternal(entryId, currentVersion, out step))
                {
                    return false;
                }

                currentPayload = step.Migration(currentPayload);
                currentVersion = step.ToVersion;

                if (currentVersion > toVersion)
                {
                    return false;
                }

                if (currentVersion == toVersion)
                {
                    result = currentPayload;
                    resultVersion = currentVersion;
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// 链式迁移，缺失步骤时抛出异常。
        /// </summary>
        public byte[] Migrate(int entryId, int fromVersion, int toVersion, byte[] payload)
        {
            byte[] result;
            int resultVersion;
            if (!TryMigrate(entryId, fromVersion, toVersion, payload, out result, out resultVersion))
            {
                throw new SaveContainerException(string.Format(
                    "缺少迁移链: Entry={0}, From={1}, To={2}", entryId, fromVersion, toVersion));
            }

            return result;
        }

        private bool TryGetStepInternal(int entryId, int fromVersion, out MigrationStep step)
        {
            MigrationKey key = new MigrationKey();
            key.EntryId = entryId;
            key.FromVersion = fromVersion;

            lock (_lock)
            {
                return _steps.TryGetValue(key, out step);
            }
        }
    }
}
