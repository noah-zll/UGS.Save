//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;

namespace UGS.Save
{
    /// <summary>
    /// 存档路径安全工具：拒绝绝对路径、.. 越界、非法文件名段。
    /// </summary>
    public static class SavePathUtility
    {
        /// <summary>
        /// 校验单段名称（槽位 Id 等），不允许包含路径分隔符。
        /// </summary>
        public static void ValidateSegment(string value, string paramName)
        {
            if (string.IsNullOrEmpty(value))
            {
                throw new ArgumentException("名称不能为空", paramName);
            }

            if (value == "." || value == ".." ||
                value.IndexOf('/') >= 0 || value.IndexOf('\\') >= 0 ||
                value.IndexOf(':') >= 0)
            {
                throw new ArgumentException("名称不能包含路径分隔符或冒号: " + value, paramName);
            }

            char[] invalidChars = Path.GetInvalidFileNameChars();
            if (value.IndexOfAny(invalidChars) >= 0)
            {
                throw new ArgumentException("名称包含非法字符: " + value, paramName);
            }
        }

        /// <summary>
        /// 把相对路径安全地拼到根目录下。允许 fileName 含子目录，但不允许越界。
        /// </summary>
        public static string CombineSafe(string root, string relative)
        {
            if (string.IsNullOrEmpty(root))
            {
                throw new ArgumentException("根目录不能为空", "root");
            }

            if (string.IsNullOrEmpty(relative))
            {
                throw new ArgumentException("相对路径不能为空", "relative");
            }

            if (Path.IsPathRooted(relative))
            {
                throw new ArgumentException("不允许使用绝对路径: " + relative, "relative");
            }

            string normalized = relative.Replace('\\', '/');
            string[] parts = normalized.Split('/');
            char[] invalidChars = Path.GetInvalidFileNameChars();

            for (int i = 0; i < parts.Length; i++)
            {
                string part = parts[i];
                if (part.Length == 0)
                {
                    continue;
                }

                if (part == "..")
                {
                    throw new ArgumentException("路径不允许包含 '..': " + relative, "relative");
                }

                if (part.IndexOf(':') >= 0 || part.IndexOfAny(invalidChars) >= 0)
                {
                    throw new ArgumentException("路径包含非法字符: " + relative, "relative");
                }
            }

            string rootWithSeparator = Path.GetFullPath(root);
            if (!rootWithSeparator.EndsWith(Path.DirectorySeparatorChar.ToString(), StringComparison.Ordinal))
            {
                rootWithSeparator += Path.DirectorySeparatorChar;
            }

            string combined = Path.GetFullPath(Path.Combine(root, relative));
            if (!combined.StartsWith(rootWithSeparator, StringComparison.OrdinalIgnoreCase))
            {
                throw new ArgumentException("路径越出了存档根目录: " + relative, "relative");
            }

            return combined;
        }

        public static void EnsureDirectory(string directory)
        {
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
    }
}
