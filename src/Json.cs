// Reading and writing JSON, with whatever the system has for it: objects are
// dictionaries, lists are lists, and numbers are numbers.
using System;
using System.Collections;
using System.Collections.Generic;

namespace CrabFight
{
#if NET
    using System.Linq;
    using System.Text.Json;
    using System.Text.Json.Nodes;

    public static class Json
    {
        public static object Read(string text)
        {
            using (JsonDocument document = JsonDocument.Parse(text)) return Of(document.RootElement);
        }

        static object Of(JsonElement e)
        {
            switch (e.ValueKind)
            {
                case JsonValueKind.Object: return e.EnumerateObject().GroupBy(p => p.Name).ToDictionary(g => g.Key, g => Of(g.Last().Value));
                case JsonValueKind.Array: return e.EnumerateArray().Select(Of).ToArray();
                case JsonValueKind.String: return e.GetString();
                case JsonValueKind.Number: return e.GetDouble();
                case JsonValueKind.True: return true;
                case JsonValueKind.False: return false;
                default: return null;
            }
        }

        public static string Write(object value) { return Node(value).ToJsonString(); }

        static JsonNode Node(object value)
        {
            var map = value as IDictionary<string, object>;
            if (map != null)
            {
                var o = new JsonObject();
                foreach (var pair in map) o[pair.Key] = Node(pair.Value);
                return o;
            }
            if (value is string) return JsonValue.Create((string)value);
            if (value is bool) return JsonValue.Create((bool)value);
            if (value is int) return JsonValue.Create((int)value);
            if (value is double) return JsonValue.Create((double)value);
            var list = value as IEnumerable;
            if (list == null) throw new ArgumentException("cannot write " + value);
            var a = new JsonArray();
            foreach (object item in list) a.Add(Node(item));
            return a;
        }
    }
#else
    using System.Web.Script.Serialization;

    public static class Json
    {
        public static object Read(string text) { return new JavaScriptSerializer().DeserializeObject(text); }
        public static string Write(object value) { return new JavaScriptSerializer().Serialize(value); }
    }
#endif
}
