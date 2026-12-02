//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace UGS.Save.Editor
{
    /// <summary>
    /// 通用容器查看器：查看 .sav 的固定头、Entry 表、CRC、大小与内容预览。
    /// 不包含任何游戏业务语义。
    /// </summary>
    public class SaveContainerWindow : EditorWindow
    {
        private string _path = string.Empty;
        private string _encryptionKey = string.Empty;
        private bool _verifyCrc = true;
        private SaveContainerReader _reader;
        private Vector2 _entryScroll;
        private Vector2 _previewScroll;
        private int _selectedEntryId = -1;
        private string _error;
        private string _preview;

        [MenuItem("Window/UGS/Save Container Viewer")]
        public static void ShowWindow()
        {
            SaveContainerWindow window = GetWindow<SaveContainerWindow>("容器查看器");
            window.minSize = new Vector2(520, 420);
            window.Show();
        }

        private void OnDisable()
        {
            CloseContainer();
        }

        private void OnGUI()
        {
            GUILayout.Label("UGS Save 容器查看器", EditorStyles.boldLabel);
            EditorGUILayout.Space();

            DrawPathRow();
            _encryptionKey = EditorGUILayout.PasswordField("解密密钥", _encryptionKey);
            _verifyCrc = EditorGUILayout.Toggle("读取时校验 CRC", _verifyCrc);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("打开"))
            {
                OpenContainer();
            }

            if (GUILayout.Button("关闭"))
            {
                CloseContainer();
            }

            if (GUILayout.Button("校验整个容器"))
            {
                ValidateContainer();
            }

            EditorGUILayout.EndHorizontal();

            if (!string.IsNullOrEmpty(_error))
            {
                EditorGUILayout.HelpBox(_error, MessageType.Error);
            }

            if (_reader == null)
            {
                EditorGUILayout.HelpBox("选择一个 .sav 容器后点击“打开”。", MessageType.Info);
                return;
            }

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("文件信息", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("路径", _path);
            EditorGUILayout.LabelField("文件大小", FormatSize(_reader.FileLength));
            EditorGUILayout.LabelField("Entry 数量", _reader.Entries.Count.ToString());
            EditorGUILayout.LabelField("容器标志", "0x" + _reader.ContainerFlags.ToString("X8"));

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Entry 列表", EditorStyles.boldLabel);
            _entryScroll = EditorGUILayout.BeginScrollView(_entryScroll, GUILayout.Height(180));
            for (int i = 0; i < _reader.Entries.Count; i++)
            {
                SaveEntryHeader entry = _reader.Entries[i];
                string label = string.Format(
                    "[{0}] {1}  {2}  schema={3}  {4}/{5}  {6}",
                    entry.EntryId,
                    string.IsNullOrEmpty(entry.Name) ? "(unnamed)" : entry.Name,
                    entry.Codec,
                    entry.SchemaVersion,
                    FormatSize(entry.StoredLength),
                    FormatSize(entry.RawLength),
                    entry.Flags);

                if (GUILayout.Button(label, EditorStyles.miniButton))
                {
                    _selectedEntryId = entry.EntryId;
                    _preview = null;
                }
            }

            EditorGUILayout.EndScrollView();

            if (_selectedEntryId >= 0)
            {
                DrawSelectedEntry();
            }
        }

        private void DrawPathRow()
        {
            EditorGUILayout.BeginHorizontal();
            _path = EditorGUILayout.TextField("容器路径", _path);
            if (GUILayout.Button("浏览", GUILayout.Width(60)))
            {
                string selected = EditorUtility.OpenFilePanel("选择存档容器", string.Empty, "sav");
                if (!string.IsNullOrEmpty(selected))
                {
                    _path = selected;
                    _preview = null;
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        private void DrawSelectedEntry()
        {
            EditorGUILayout.Space();
            EditorGUILayout.LabelField("选中 Entry", EditorStyles.boldLabel);

            SaveEntryHeader entry;
            if (!_reader.TryGetEntry(_selectedEntryId, out entry))
            {
                EditorGUILayout.HelpBox("Entry 不存在: " + _selectedEntryId, MessageType.Warning);
                return;
            }

            EditorGUILayout.LabelField("EntryId", entry.EntryId.ToString());
            EditorGUILayout.LabelField("名称", entry.Name);
            EditorGUILayout.LabelField("Codec", entry.Codec.ToString());
            EditorGUILayout.LabelField("SchemaVersion", entry.SchemaVersion.ToString());
            EditorGUILayout.LabelField("Flags", entry.Flags.ToString());
            EditorGUILayout.LabelField("Offset", entry.Offset.ToString());
            EditorGUILayout.LabelField("StoredLength", entry.StoredLength.ToString());
            EditorGUILayout.LabelField("RawLength", entry.RawLength.ToString());
            EditorGUILayout.LabelField("CRC32", "0x" + entry.Crc32.ToString("X8"));
            EditorGUILayout.LabelField("TypeNameHash", "0x" + entry.TypeNameHash.ToString("X16"));

            if (GUILayout.Button("读取内容预览"))
            {
                BuildPreview(entry);
            }

            if (!string.IsNullOrEmpty(_preview))
            {
                _previewScroll = EditorGUILayout.BeginScrollView(_previewScroll, GUILayout.Height(220));
                EditorGUILayout.TextArea(_preview, GUILayout.ExpandHeight(true));
                EditorGUILayout.EndScrollView();
            }
        }

        private void OpenContainer()
        {
            CloseContainer();

            if (string.IsNullOrEmpty(_path))
            {
                _error = "请先选择容器路径";
                return;
            }

            try
            {
                SaveContainerOptions options = new SaveContainerOptions();
                options.EncryptionKey = _encryptionKey;
                options.VerifyCrcOnRead = _verifyCrc;

                _reader = SaveContainerReader.Open(_path, options, false);
                _error = null;
                _preview = null;
                _selectedEntryId = _reader.Entries.Count > 0 ? _reader.Entries[0].EntryId : -1;
            }
            catch (Exception ex)
            {
                _error = ex.Message;
                _reader = null;
            }
        }

        private void ValidateContainer()
        {
            if (string.IsNullOrEmpty(_path))
            {
                _error = "请先选择容器路径";
                return;
            }

            SaveContainerOptions options = new SaveContainerOptions();
            options.EncryptionKey = _encryptionKey;
            options.VerifyCrcOnRead = true;

            string error;
            if (SaveStorage.TryValidateContainer(_path, options, out error))
            {
                _error = null;
                EditorUtility.DisplayDialog("校验通过", "容器头部与所有 Entry CRC 均通过。", "确定");
            }
            else
            {
                _error = "校验失败: " + error;
            }
        }

        private void BuildPreview(SaveEntryHeader entry)
        {
            try
            {
                if (entry.StoredLength > 1024 * 1024)
                {
                    _preview = "Entry 过大，预览已跳过（StoredLength = " + entry.StoredLength + "）。";
                    return;
                }

                byte[] bytes = _reader.ReadRawBytes(entry.EntryId);
                int previewLength = Math.Min(bytes.Length, 4096);
                StringBuilder builder = new StringBuilder(previewLength * 4);
                builder.AppendLine("长度: " + bytes.Length + " 字节，显示前 " + previewLength + " 字节");

                for (int offset = 0; offset < previewLength; offset += 16)
                {
                    int count = Math.Min(16, previewLength - offset);
                    builder.Append(offset.ToString("X8"));
                    builder.Append("  ");

                    for (int i = 0; i < 16; i++)
                    {
                        if (i < count)
                        {
                            builder.Append(bytes[offset + i].ToString("X2"));
                        }
                        else
                        {
                            builder.Append("  ");
                        }

                        builder.Append(' ');
                    }

                    builder.Append(" ");
                    for (int i = 0; i < count; i++)
                    {
                        byte value = bytes[offset + i];
                        builder.Append(value >= 32 && value < 127 ? (char)value : '.');
                    }

                    builder.AppendLine();
                }

                _preview = builder.ToString();
                _error = null;
            }
            catch (Exception ex)
            {
                _preview = null;
                _error = "读取 Entry 失败: " + ex.Message;
            }
        }

        private void CloseContainer()
        {
            if (_reader != null)
            {
                _reader.Dispose();
                _reader = null;
            }

            _selectedEntryId = -1;
            _preview = null;
        }

        private static string FormatSize(long bytes)
        {
            if (bytes < 1024)
            {
                return bytes + " B";
            }

            if (bytes < 1024 * 1024)
            {
                return (bytes / 1024f).ToString("0.0") + " KB";
            }

            return (bytes / (1024f * 1024f)).ToString("0.0") + " MB";
        }
    }
}
