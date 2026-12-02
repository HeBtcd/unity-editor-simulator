using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace HeBtcd.EditorSimulator.Core
{
    public enum JsonKind
    {
        Null,
        Bool,
        Number,
        String,
        Array,
        Object
    }

    public sealed class JsonException : Exception
    {
        public string Code { get; }
        public int Offset { get; }

        public JsonException(string code, int offset, string message)
            : base(message)
        {
            Code = code ?? "json_error";
            Offset = offset;
        }
    }

    public sealed class JsonValue
    {
        public static readonly JsonValue Null = new JsonValue(JsonKind.Null, false, 0.0, 0L, false, null, null, null);
        public static readonly JsonValue True = new JsonValue(JsonKind.Bool, true, 0.0, 0L, false, null, null, null);
        public static readonly JsonValue False = new JsonValue(JsonKind.Bool, false, 0.0, 0L, false, null, null, null);

        static readonly IReadOnlyList<JsonValue> EmptyArrayList = new List<JsonValue>(0);
        static readonly IReadOnlyDictionary<string, JsonValue> EmptyObjectMap =
            new Dictionary<string, JsonValue>(0, StringComparer.Ordinal);

        public static readonly JsonValue EmptyArray = new JsonValue(JsonKind.Array, false, 0.0, 0L, false, null, EmptyArrayList, null);
        public static readonly JsonValue EmptyObject = new JsonValue(JsonKind.Object, false, 0.0, 0L, false, null, null, EmptyObjectMap);

        public JsonKind Kind { get; }
        public bool BoolValue { get; }
        public double NumberValue { get; }
        public long IntegralValue { get; }
        public bool IsIntegral { get; }
        public string StringValue { get; }
        public IReadOnlyList<JsonValue> ArrayValue { get; }
        public IReadOnlyDictionary<string, JsonValue> ObjectValue { get; }

        JsonValue(
            JsonKind kind,
            bool boolValue,
            double numberValue,
            long integralValue,
            bool isIntegral,
            string stringValue,
            IReadOnlyList<JsonValue> arrayValue,
            IReadOnlyDictionary<string, JsonValue> objectValue)
        {
            Kind = kind;
            BoolValue = boolValue;
            NumberValue = numberValue;
            IntegralValue = integralValue;
            IsIntegral = isIntegral;
            StringValue = stringValue;
            ArrayValue = arrayValue;
            ObjectValue = objectValue;
        }

        public static JsonValue FromBool(bool value) => value ? True : False;

        public static JsonValue FromInt(int value) =>
            new JsonValue(JsonKind.Number, false, value, value, true, null, null, null);

        public static JsonValue FromLong(long value) =>
            new JsonValue(JsonKind.Number, false, value, value, true, null, null, null);

        public static JsonValue FromFloat(float value)
        {
            if (float.IsNaN(value) || float.IsInfinity(value))
                throw new JsonException("non_finite_number", -1, "JSON numbers must be finite.");
            return FromDouble(value);
        }

        public static JsonValue FromDouble(double value)
        {
            if (double.IsNaN(value) || double.IsInfinity(value))
                throw new JsonException("non_finite_number", -1, "JSON numbers must be finite.");
            if (value == 0.0)
                return new JsonValue(JsonKind.Number, false, 0.0, 0L, true, null, null, null);
            const double maxExactSafeInt = 9007199254740992.0;
            if (Math.Abs(value) < maxExactSafeInt && Math.Truncate(value) == value)
            {
                var iv = (long)value;
                return new JsonValue(JsonKind.Number, false, value, iv, true, null, null, null);
            }
            return new JsonValue(JsonKind.Number, false, value, 0L, false, null, null, null);
        }

        public static JsonValue FromString(string value)
        {
            if (value == null) return Null;
            return new JsonValue(JsonKind.String, false, 0.0, 0L, false, value, null, null);
        }

        public static JsonValue FromArray(IReadOnlyList<JsonValue> items)
        {
            if (items == null) throw new ArgumentNullException(nameof(items));
            if (items.Count == 0) return EmptyArray;
            var copy = new List<JsonValue>(items.Count);
            for (var i = 0; i < items.Count; i++)
                copy.Add(items[i] ?? Null);
            return new JsonValue(JsonKind.Array, false, 0.0, 0L, false, null, copy, null);
        }

        public static JsonValue FromObject(IReadOnlyDictionary<string, JsonValue> members)
        {
            if (members == null) throw new ArgumentNullException(nameof(members));
            if (members.Count == 0) return EmptyObject;
            var copy = new Dictionary<string, JsonValue>(members.Count, StringComparer.Ordinal);
            foreach (var kv in members)
            {
                if (kv.Key == null) throw new ArgumentException("JSON object key cannot be null.", nameof(members));
                copy[kv.Key] = kv.Value ?? Null;
            }
            return new JsonValue(JsonKind.Object, false, 0.0, 0L, false, null, null, copy);
        }

        public bool TryGetProperty(string name, out JsonValue value)
        {
            if (Kind == JsonKind.Object && ObjectValue.TryGetValue(name, out value))
                return true;
            value = null;
            return false;
        }

        public bool TryGetInt32(out int value)
        {
            if (Kind == JsonKind.Number && IsIntegral && IntegralValue >= int.MinValue && IntegralValue <= int.MaxValue)
            {
                value = (int)IntegralValue;
                return true;
            }
            value = 0;
            return false;
        }

        public bool TryGetInt64(out long value)
        {
            if (Kind == JsonKind.Number && IsIntegral)
            {
                value = IntegralValue;
                return true;
            }
            value = 0L;
            return false;
        }

        public string ToCanonicalJson() => CanonicalJson.Write(this);

        public override string ToString() => CanonicalJson.Write(this);
    }

    public sealed class JsonObjectBuilder
    {
        readonly Dictionary<string, JsonValue> _members = new Dictionary<string, JsonValue>(StringComparer.Ordinal);

        public JsonObjectBuilder Set(string key, JsonValue value)
        {
            if (key == null) throw new ArgumentNullException(nameof(key));
            _members[key] = value ?? JsonValue.Null;
            return this;
        }

        public JsonObjectBuilder Set(string key, string value) => Set(key, JsonValue.FromString(value));
        public JsonObjectBuilder Set(string key, bool value) => Set(key, JsonValue.FromBool(value));
        public JsonObjectBuilder Set(string key, int value) => Set(key, JsonValue.FromInt(value));
        public JsonObjectBuilder Set(string key, long value) => Set(key, JsonValue.FromLong(value));
        public JsonObjectBuilder Set(string key, float value) => Set(key, JsonValue.FromFloat(value));
        public JsonObjectBuilder Set(string key, double value) => Set(key, JsonValue.FromDouble(value));

        public JsonObjectBuilder SetIfNotNull(string key, JsonValue value)
        {
            if (value != null) Set(key, value);
            return this;
        }

        public JsonObjectBuilder SetIfNotNull(string key, string value)
        {
            if (value != null) Set(key, JsonValue.FromString(value));
            return this;
        }

        public JsonValue Build() => JsonValue.FromObject(_members);

        public IReadOnlyDictionary<string, JsonValue> BuildDictionary() =>
            new Dictionary<string, JsonValue>(_members, StringComparer.Ordinal);
    }

    public static class CanonicalJson
    {
        const int MaxDepth = 128;

        public static JsonValue Parse(string text)
        {
            if (text == null)
                throw new JsonException("null_input", 0, "JSON input cannot be null.");
            var i = 0;
            var value = ParseValue(text, ref i, 0);
            SkipWhitespace(text, ref i);
            if (i != text.Length)
                throw new JsonException("trailing_characters", i, "Unexpected trailing characters at offset " + i + ".");
            return value;
        }

        public static bool TryParse(string text, out JsonValue value, out JsonException error)
        {
            try
            {
                value = Parse(text);
                error = null;
                return true;
            }
            catch (JsonException ex)
            {
                value = null;
                error = ex;
                return false;
            }
        }

        public static string Write(JsonValue value)
        {
            var sb = new StringBuilder();
            WriteValue(sb, value ?? JsonValue.Null);
            return sb.ToString();
        }

        static void SkipWhitespace(string s, ref int i)
        {
            while (i < s.Length)
            {
                var c = s[i];
                if (c == ' ' || c == '\t' || c == '\r' || c == '\n') i++;
                else break;
            }
        }

        static JsonValue ParseValue(string s, ref int i, int depth)
        {
            if (depth > MaxDepth)
                throw new JsonException("max_depth_exceeded", i, "JSON nesting exceeds maximum depth.");

            SkipWhitespace(s, ref i);
            if (i >= s.Length)
                throw new JsonException("unexpected_eof", i, "Unexpected end of JSON input.");

            var c = s[i];
            switch (c)
            {
                case '{': return ParseObject(s, ref i, depth + 1);
                case '[': return ParseArray(s, ref i, depth + 1);
                case '"': return JsonValue.FromString(ParseString(s, ref i));
                case 't':
                    ExpectLiteral(s, ref i, "true");
                    return JsonValue.True;
                case 'f':
                    ExpectLiteral(s, ref i, "false");
                    return JsonValue.False;
                case 'n':
                    ExpectLiteral(s, ref i, "null");
                    return JsonValue.Null;
                default:
                    if (c == '-' || (c >= '0' && c <= '9'))
                        return ParseNumber(s, ref i);
                    throw new JsonException("unexpected_token", i, "Unexpected character '" + c + "' at offset " + i + ".");
            }
        }

        static void ExpectLiteral(string s, ref int i, string literal)
        {
            if (i + literal.Length > s.Length || string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0)
                throw new JsonException("invalid_literal", i, "Expected '" + literal + "' at offset " + i + ".");
            i += literal.Length;
        }

        static JsonValue ParseNumber(string s, ref int i)
        {
            var start = i;
            var hasFractionOrExponent = false;

            if (s[i] == '-') i++;
            if (i >= s.Length)
                throw new JsonException("invalid_number", start, "Incomplete number at offset " + start + ".");

            if (s[i] == '0')
            {
                i++;
                if (i < s.Length && s[i] >= '0' && s[i] <= '9')
                    throw new JsonException("leading_zero", start, "Leading zeros are not allowed in JSON numbers.");
            }
            else if (s[i] >= '1' && s[i] <= '9')
            {
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }
            else
            {
                throw new JsonException("invalid_number", i, "Expected digit in number at offset " + i + ".");
            }

            if (i < s.Length && s[i] == '.')
            {
                hasFractionOrExponent = true;
                i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9')
                    throw new JsonException("invalid_number", i, "Expected fractional digit at offset " + i + ".");
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }

            if (i < s.Length && (s[i] == 'e' || s[i] == 'E'))
            {
                hasFractionOrExponent = true;
                i++;
                if (i < s.Length && (s[i] == '+' || s[i] == '-')) i++;
                if (i >= s.Length || s[i] < '0' || s[i] > '9')
                    throw new JsonException("invalid_number", i, "Expected exponent digit at offset " + i + ".");
                while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            }

            var slice = s.Substring(start, i - start);
            if (!hasFractionOrExponent)
            {
                if (long.TryParse(slice, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var lv))
                    return JsonValue.FromLong(lv);
            }

            if (!double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out var dv)
                || double.IsNaN(dv) || double.IsInfinity(dv))
            {
                throw new JsonException("number_overflow", start, "Number out of finite IEEE-754 range at offset " + start + ".");
            }

            return JsonValue.FromDouble(dv);
        }

        static string ParseString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"')
                throw new JsonException("expected_string", i, "Expected '\"' at offset " + i + ".");

            var start = i;
            i++;
            var sb = new StringBuilder();
            while (i < s.Length)
            {
                var c = s[i++];
                if (c == '"') return sb.ToString();
                if (c < 0x20)
                    throw new JsonException("unescaped_control", i - 1, "Unescaped control character in string at offset " + (i - 1) + ".");
                if (c != '\\')
                {
                    sb.Append(c);
                    continue;
                }

                if (i >= s.Length)
                    throw new JsonException("unterminated_escape", i, "Unterminated escape sequence at offset " + i + ".");

                var esc = s[i++];
                switch (esc)
                {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length)
                            throw new JsonException("invalid_unicode_escape", i, "Truncated \\u escape at offset " + i + ".");
                        var code = ParseHex4(s, i);
                        i += 4;
                        sb.Append((char)code);
                        break;
                    default:
                        throw new JsonException("invalid_escape", i - 1, "Invalid escape '\\" + esc + "' at offset " + (i - 1) + ".");
                }
            }

            throw new JsonException("unterminated_string", start, "Unterminated string starting at offset " + start + ".");
        }

        static int ParseHex4(string s, int offset)
        {
            var value = 0;
            for (var k = 0; k < 4; k++)
            {
                var c = s[offset + k];
                int digit;
                if (c >= '0' && c <= '9') digit = c - '0';
                else if (c >= 'a' && c <= 'f') digit = 10 + (c - 'a');
                else if (c >= 'A' && c <= 'F') digit = 10 + (c - 'A');
                else throw new JsonException("invalid_unicode_escape", offset + k, "Invalid hex digit '" + c + "' in \\u escape.");
                value = (value << 4) | digit;
            }
            return value;
        }

        static JsonValue ParseArray(string s, ref int i, int depth)
        {
            var start = i;
            i++;
            SkipWhitespace(s, ref i);
            if (i >= s.Length)
                throw new JsonException("unterminated_array", start, "Unterminated array starting at offset " + start + ".");
            if (s[i] == ']')
            {
                i++;
                return JsonValue.EmptyArray;
            }

            var items = new List<JsonValue>();
            while (true)
            {
                items.Add(ParseValue(s, ref i, depth));
                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                    throw new JsonException("unterminated_array", start, "Unterminated array starting at offset " + start + ".");
                if (s[i] == ']')
                {
                    i++;
                    return JsonValue.FromArray(items);
                }
                if (s[i] != ',')
                    throw new JsonException("expected_comma", i, "Expected ',' or ']' in array at offset " + i + ".");
                i++;
            }
        }

        static JsonValue ParseObject(string s, ref int i, int depth)
        {
            var start = i;
            i++;
            SkipWhitespace(s, ref i);
            if (i >= s.Length)
                throw new JsonException("unterminated_object", start, "Unterminated object starting at offset " + start + ".");
            if (s[i] == '}')
            {
                i++;
                return JsonValue.EmptyObject;
            }

            var map = new Dictionary<string, JsonValue>(StringComparer.Ordinal);
            while (true)
            {
                SkipWhitespace(s, ref i);
                if (i >= s.Length || s[i] != '"')
                    throw new JsonException("expected_key", i, "Expected object property key at offset " + i + ".");
                var keyOffset = i;
                var key = ParseString(s, ref i);
                if (map.ContainsKey(key))
                    throw new JsonException("duplicate_key", keyOffset, "Duplicate object key '" + key + "' at offset " + keyOffset + ".");

                SkipWhitespace(s, ref i);
                if (i >= s.Length || s[i] != ':')
                    throw new JsonException("expected_colon", i, "Expected ':' after property key at offset " + i + ".");
                i++;

                map[key] = ParseValue(s, ref i, depth);

                SkipWhitespace(s, ref i);
                if (i >= s.Length)
                    throw new JsonException("unterminated_object", start, "Unterminated object starting at offset " + start + ".");
                if (s[i] == '}')
                {
                    i++;
                    return JsonValue.FromObject(map);
                }
                if (s[i] != ',')
                    throw new JsonException("expected_comma", i, "Expected ',' or '}' in object at offset " + i + ".");
                i++;
            }
        }

        static void WriteValue(StringBuilder sb, JsonValue value)
        {
            switch (value.Kind)
            {
                case JsonKind.Null:
                    sb.Append("null");
                    break;
                case JsonKind.Bool:
                    sb.Append(value.BoolValue ? "true" : "false");
                    break;
                case JsonKind.Number:
                    WriteNumber(sb, value);
                    break;
                case JsonKind.String:
                    WriteEscapedString(sb, value.StringValue);
                    break;
                case JsonKind.Array:
                    sb.Append('[');
                    var arr = value.ArrayValue;
                    for (var idx = 0; idx < arr.Count; idx++)
                    {
                        if (idx > 0) sb.Append(',');
                        WriteValue(sb, arr[idx]);
                    }
                    sb.Append(']');
                    break;
                case JsonKind.Object:
                    sb.Append('{');
                    var map = value.ObjectValue;
                    if (map.Count > 0)
                    {
                        var keys = new string[map.Count];
                        var pos = 0;
                        foreach (var k in map.Keys) keys[pos++] = k;
                        Array.Sort(keys, StringComparer.Ordinal);
                        for (var idx = 0; idx < keys.Length; idx++)
                        {
                            if (idx > 0) sb.Append(',');
                            WriteEscapedString(sb, keys[idx]);
                            sb.Append(':');
                            WriteValue(sb, map[keys[idx]]);
                        }
                    }
                    sb.Append('}');
                    break;
                default:
                    throw new JsonException("unsupported_kind", -1, "Unsupported JsonKind: " + value.Kind);
            }
        }

        static void WriteNumber(StringBuilder sb, JsonValue value)
        {
            if (value.IsIntegral)
            {
                sb.Append(value.IntegralValue.ToString(CultureInfo.InvariantCulture));
                return;
            }

            var d = value.NumberValue;
            if (double.IsNaN(d) || double.IsInfinity(d))
                throw new JsonException("non_finite_number", -1, "Cannot serialize non-finite number.");
            if (d == 0.0)
            {
                sb.Append('0');
                return;
            }
            sb.Append(d.ToString("R", CultureInfo.InvariantCulture));
        }

        static void WriteEscapedString(StringBuilder sb, string s)
        {
            sb.Append('"');
            for (var i = 0; i < s.Length; i++)
            {
                var c = s[i];
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\b': sb.Append("\\b"); break;
                    case '\f': sb.Append("\\f"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20)
                        {
                            sb.Append("\\u");
                            sb.Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        }
                        else
                        {
                            sb.Append(c);
                        }
                        break;
                }
            }
            sb.Append('"');
        }
    }
}
