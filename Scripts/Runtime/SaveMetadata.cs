//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace UGS.Save
{
    /// <summary>
    /// 存档元数据信息
    /// </summary>
    [Serializable]
    public class SaveMetadata
    {
        /// <summary>
        /// 存档ID
        /// </summary>
        public string SaveId;

        /// <summary>
        /// 存档名称
        /// </summary>
        public string Name;
        
        /// <summary>
        /// 存档描述
        /// </summary>
        public string Description;

        /// <summary>
        /// 存档模式
        /// </summary>
        public SaveMode SaveMode;
        
        /// <summary>
        /// 存档格式
        /// </summary>
        public SaveFormat SaveFormat;

        public Dictionary<string, JToken> CustomData = new Dictionary<string, JToken>();

        public void SetCustomData<T>(string key, T value)
        {
            if (string.IsNullOrEmpty(key))
            {
                throw new ArgumentException("key不能为空", nameof(key));
            }

            CustomData ??= new Dictionary<string, JToken>();
            CustomData[key] = value == null ? JValue.CreateNull() : JToken.FromObject(value);
        }

        public bool TryGetCustomData<T>(string key, out T value)
        {
            value = default;

            if (string.IsNullOrEmpty(key) || CustomData == null)
            {
                return false;
            }

            if (!CustomData.TryGetValue(key, out JToken token) || token == null || token.Type == JTokenType.Null)
            {
                return false;
            }

            try
            {
                value = token.ToObject<T>();
                return true;
            }
            catch
            {
                return false;
            }
        }

        public bool RemoveCustomData(string key)
        {
            if (string.IsNullOrEmpty(key) || CustomData == null)
            {
                return false;
            }

            return CustomData.Remove(key);
        }

        public void ClearCustomData()
        {
            CustomData?.Clear();
        }

        /// <summary>
        /// 创建时间
        /// </summary>
        public DateTime CreationTime;

        /// <summary>
        /// 最后修改时间
        /// </summary>
        public DateTime LastWriteTime;
        
        /// <summary>
        /// 获取格式化的创建时间
        /// </summary>
        public string FormattedCreationTime => CreationTime.ToString("yyyy-MM-dd HH:mm:ss");

        /// <summary>
        /// 获取格式化的最后修改时间
        /// </summary>
        public string FormattedLastWriteTime => LastWriteTime.ToString("yyyy-MM-dd HH:mm:ss");
        
        public SaveMetadata()
        {
            CreationTime = DateTime.Now;
            LastWriteTime = DateTime.Now;
            SaveMode = SaveMode.SingleFile;
            SaveFormat = SaveFormat.Json;
        }
        
        public SaveMetadata(string saveId, string name = "", string description = "")
        {
            SaveId = saveId;
            Name = string.IsNullOrEmpty(name) ? saveId : name;
            Description = description;
            CreationTime = DateTime.Now;
            LastWriteTime = DateTime.Now;
            SaveMode = SaveMode.SingleFile;
            SaveFormat = SaveFormat.Json;
        }
        
        public override string ToString()
        {
            return $"SaveId: {SaveId}, Name: {Name}, Mode: {SaveMode}, Format: {SaveFormat}, Created: {FormattedCreationTime}";
        }
    }
}
