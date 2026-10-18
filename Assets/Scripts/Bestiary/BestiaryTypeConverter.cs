using System;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DnD.Bestiary
{
    // Earlier indexes may contain the original {type:{choose:[...]}} shape.
    public sealed class BestiaryTypeConverter : JsonConverter
    {
        public override bool CanConvert(Type objectType) => objectType == typeof(string);
        public override object ReadJson(JsonReader reader, Type objectType, object existingValue, JsonSerializer serializer)
            => Display(JToken.Load(reader));
        public override void WriteJson(JsonWriter writer, object value, JsonSerializer serializer) => writer.WriteValue(value as string);
        public static string Display(JToken token)
        {
            if (token == null || token.Type == JTokenType.Null) return "";
            if (token.Type == JTokenType.String) return token.Value<string>();
            if (token is JArray array) return string.Join(" or ", array.Select(Display));
            if (token is JObject obj)
            {
                if (obj["choose"] is JArray choices) return string.Join(" or ", choices.Select(Display));
                if (obj["type"] != null) return Display(obj["type"]);
            }
            return "Unknown type";
        }
    }
}
