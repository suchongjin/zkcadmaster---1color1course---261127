using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace WarpKnittingCAD.Util
{
    /// <summary>
    /// ColorDatas（<see cref="List{T}"/>[]，T=int[]）的读侧双形态 JSON 转换器。
    /// 写：永远输出紧凑形态（base64 字符串）。
    /// 读：按 token 形状自动识别——字符串＝新紧凑格式（解码还原）；数组＝老逐元素格式（向后兼容，手动重建）；null＝null。
    /// 只挂在 ZKP 读写共用的 <see cref="JsonSerializerSettings"/> 上，且 CanConvert 精确匹配 List&lt;int[]&gt;[]，
    /// 因此只作用于 ZKPFile.JacInfo.ColorDatas 一处。
    /// </summary>
    public class ColorDatasJsonConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType)
        {
            return objectType == typeof(List<int[]>[]);
        }

        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer)
        {
            var data = value as List<int[]>[];
            if (data == null)
            {
                writer.WriteNull();
                return;
            }
            byte[] packed = ColorDatasCodec.Encode(data);
            writer.WriteValue(Convert.ToBase64String(packed));
        }

        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
        {
            switch (reader.TokenType)
            {
                case JsonToken.Null:
                    return null;

                case JsonToken.String:
                    {
                        string s = reader.Value as string;
                        if (string.IsNullOrEmpty(s)) return null;
                        byte[] packed = Convert.FromBase64String(s);
                        return ColorDatasCodec.Decode(packed);
                    }

                case JsonToken.StartArray:
                    {
                        // 老格式：逐元素数组。用 JArray 手动重建，绝不能再调 serializer.Deserialize<List<int[]>[]>——
                        // 那会命中本转换器（CanConvert 匹配同一类型）造成无限递归。
                        var arr = JArray.Load(reader);
                        var result = new List<int[]>[arr.Count];
                        for (int b = 0; b < arr.Count; b++)
                        {
                            if (arr[b].Type == JTokenType.Null) { result[b] = null; continue; }
                            var rowsArr = (JArray)arr[b];
                            var rows = new List<int[]>(rowsArr.Count);
                            foreach (var rowTok in rowsArr)
                            {
                                if (rowTok.Type == JTokenType.Null) { rows.Add(null); continue; }
                                rows.Add(((JArray)rowTok).ToObject<int[]>());
                            }
                            result[b] = rows;
                        }
                        return result;
                    }

                default:
                    throw new JsonSerializationException("ColorDatas：无法识别的 JSON token " + reader.TokenType);
            }
        }
    }
}
