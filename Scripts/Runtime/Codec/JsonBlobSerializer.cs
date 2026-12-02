//------------------------------------------------------------
// UGS Save System
// Copyright © 2023 UGS Team. All rights reserved.
//------------------------------------------------------------

using System;
using System.IO;
using System.Text;
using Newtonsoft.Json;

namespace UGS.Save
{
    /// <summary>
    /// JSON 字节/流式序列化器。默认不缩进，适合作为容器 Entry。
    /// 如需可读输出，可传入带 Formatting.Indented 的 settings。
    /// </summary>
    public class JsonBlobSerializer : ISaveBlobSerializer
    {
        private readonly JsonSerializerSettings _settings;

        public JsonBlobSerializer()
            : this(null)
        {
        }

        public JsonBlobSerializer(JsonSerializerSettings settings)
        {
            _settings = settings ?? new JsonSerializerSettings
            {
                Formatting = Formatting.None,
            };
        }

        public SaveCodec Codec
        {
            get { return SaveCodec.Json; }
        }

        public void Serialize<T>(Stream output, T data) where T : class
        {
            if (output == null)
            {
                throw new ArgumentNullException("output");
            }

            if (data == null)
            {
                throw new ArgumentNullException("data");
            }

            string json = JsonConvert.SerializeObject(data, _settings);
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            output.Write(bytes, 0, bytes.Length);
        }

        public T Deserialize<T>(Stream input) where T : class
        {
            if (input == null)
            {
                throw new ArgumentNullException("input");
            }

            using (StreamReader reader = new StreamReader(input, Encoding.UTF8, true, 1024, true))
            {
                string json = reader.ReadToEnd();
                return JsonConvert.DeserializeObject<T>(json, _settings);
            }
        }
    }
}
