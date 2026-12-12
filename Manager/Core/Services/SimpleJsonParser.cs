using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Manager.Core.Services
{
    /// <summary>
    /// Zero-dependency RFC 8259 JSON reader/writer for startup-hot files
    /// (About.json and loadorder.json) so Manager avoids loading
    /// System.Web.Extensions.dll during startup.
    /// </summary>
    internal static class SimpleJsonParser
    {
        internal static Dictionary<string, object> ParseObject(string json)
        {
            if (json == null)
                throw new InvalidDataException("JSON input is null.");

            var parser = new Parser(json);
            parser.SkipWhitespace();
            object root = parser.ParseValue();
            parser.SkipWhitespace();
            if (!parser.End)
                throw new InvalidDataException("Unexpected trailing characters in JSON.");

            var obj = root as Dictionary<string, object>;
            if (obj == null)
                throw new InvalidDataException("Expected a JSON object.");
            return obj;
        }

        internal static string SerializeStringArrayObject(string propertyName, IList<string> values)
        {
            var sb = new StringBuilder(64 + (values != null ? values.Count * 28 : 0));
            sb.Append('{');
            AppendEscapedString(sb, propertyName ?? string.Empty);
            sb.Append(':');
            if (values == null)
            {
                sb.Append("null");
            }
            else
            {
                sb.Append('[');
                for (int i = 0; i < values.Count; i++)
                {
                    if (i > 0)
                        sb.Append(',');
                    if (values[i] == null)
                        sb.Append("null");
                    else
                        AppendEscapedString(sb, values[i]);
                }
                sb.Append(']');
            }
            sb.Append('}');
            return sb.ToString();
        }

        internal static string GetString(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null)
                return null;
            var s = value as string;
            if (s != null)
                return s;
            if (value is bool)
                return ((bool)value) ? "True" : "False";
            return Convert.ToString(value, CultureInfo.InvariantCulture);
        }

        internal static string[] GetStringArray(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null)
                return null;

            var list = value as List<object>;
            if (list == null)
                return null;

            var result = new string[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                object item = list[i];
                if (item == null)
                    result[i] = null;
                else if (item is string)
                    result[i] = (string)item;
                else
                    result[i] = Convert.ToString(item, CultureInfo.InvariantCulture);
            }
            return result;
        }

        internal static int GetInt32(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null)
                return 0;

            if (value is long)
                return checked((int)(long)value);
            if (value is double)
                return checked((int)(double)value);
            if (value is int)
                return (int)value;

            var s = value as string;
            int parsed;
            if (s != null && int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out parsed))
                return parsed;
            return 0;
        }

        internal static bool GetBool(Dictionary<string, object> obj, string key)
        {
            object value;
            if (obj == null || !obj.TryGetValue(key, out value) || value == null)
                return false;
            if (value is bool)
                return (bool)value;
            var s = value as string;
            bool parsed;
            if (s != null && bool.TryParse(s.Trim(), out parsed))
                return parsed;
            return false;
        }

        internal static void AppendEscapedString(StringBuilder sb, string value)
        {
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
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

        private sealed class Parser
        {
            private readonly string _text;
            private readonly int _length;
            private int _pos;

            internal Parser(string text)
            {
                _text = text;
                _length = text.Length;
                // Skip UTF-8 BOM if present in string.
                if (_length > 0 && _text[0] == '\uFEFF')
                    _pos = 1;
            }

            internal bool End { get { return _pos >= _length; } }

            internal void SkipWhitespace()
            {
                while (_pos < _length)
                {
                    char c = _text[_pos];
                    if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
                        _pos++;
                    else
                        break;
                }
            }

            internal object ParseValue()
            {
                SkipWhitespace();
                if (_pos >= _length)
                    throw new InvalidDataException("Unexpected end of JSON.");

                char c = _text[_pos];
                if (c == '{') return ParseObjectInternal();
                if (c == '[') return ParseArray();
                if (c == '"') return ParseString();
                if (c == 't') return ParseLiteral("true", true);
                if (c == 'f') return ParseLiteral("false", false);
                if (c == 'n') return ParseLiteral("null", null);
                if (c == '-' || (c >= '0' && c <= '9')) return ParseNumber();

                throw new InvalidDataException("Unexpected character '" + c + "' at position " + _pos + ".");
            }

            private Dictionary<string, object> ParseObjectInternal()
            {
                _pos++; // '{'
                var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                SkipWhitespace();
                if (_pos < _length && _text[_pos] == '}')
                {
                    _pos++;
                    return map;
                }

                for (;;)
                {
                    SkipWhitespace();
                    if (_pos >= _length || _text[_pos] != '"')
                        throw new InvalidDataException("Expected string property name in JSON object.");

                    string key = ParseString();
                    SkipWhitespace();
                    if (_pos >= _length || _text[_pos] != ':')
                        throw new InvalidDataException("Expected ':' after property name in JSON object.");
                    _pos++;

                    object value = ParseValue();
                    map[key] = value;

                    SkipWhitespace();
                    if (_pos >= _length)
                        throw new InvalidDataException("Unterminated JSON object.");

                    char next = _text[_pos++];
                    if (next == '}')
                        return map;
                    if (next != ',')
                        throw new InvalidDataException("Expected ',' or '}' in JSON object.");
                }
            }

            private List<object> ParseArray()
            {
                _pos++; // '['
                var list = new List<object>();
                SkipWhitespace();
                if (_pos < _length && _text[_pos] == ']')
                {
                    _pos++;
                    return list;
                }

                for (;;)
                {
                    list.Add(ParseValue());
                    SkipWhitespace();
                    if (_pos >= _length)
                        throw new InvalidDataException("Unterminated JSON array.");

                    char next = _text[_pos++];
                    if (next == ']')
                        return list;
                    if (next != ',')
                        throw new InvalidDataException("Expected ',' or ']' in JSON array.");
                }
            }

            private string ParseString()
            {
                _pos++; // opening '"'
                int start = _pos;
                StringBuilder sb = null;

                while (_pos < _length)
                {
                    char c = _text[_pos++];
                    if (c == '"')
                    {
                        if (sb == null)
                            return _text.Substring(start, _pos - start - 1);
                        return sb.ToString();
                    }

                    if (c == '\\')
                    {
                        if (sb == null)
                        {
                            sb = new StringBuilder(_pos - start + 16);
                            if (_pos - 1 > start)
                                sb.Append(_text, start, _pos - 1 - start);
                        }
                        if (_pos >= _length)
                            throw new InvalidDataException("Unterminated escape sequence in JSON string.");

                        char esc = _text[_pos++];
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
                                if (_pos + 4 > _length)
                                    throw new InvalidDataException("Invalid unicode escape in JSON string.");
                                int code = ParseHex4(_text, _pos);
                                _pos += 4;
                                sb.Append((char)code);
                                break;
                            default:
                                throw new InvalidDataException("Invalid escape character '\\" + esc + "' in JSON string.");
                        }
                    }
                    else if (c < 0x20)
                    {
                        throw new InvalidDataException("Unescaped control character in JSON string.");
                    }
                    else if (sb != null)
                    {
                        sb.Append(c);
                    }
                }

                throw new InvalidDataException("Unterminated JSON string.");
            }

            private static int ParseHex4(string text, int index)
            {
                int value = 0;
                for (int i = 0; i < 4; i++)
                {
                    char c = text[index + i];
                    int digit;
                    if (c >= '0' && c <= '9') digit = c - '0';
                    else if (c >= 'a' && c <= 'f') digit = 10 + (c - 'a');
                    else if (c >= 'A' && c <= 'F') digit = 10 + (c - 'A');
                    else throw new InvalidDataException("Invalid hex digit in unicode escape.");
                    value = (value << 4) | digit;
                }
                return value;
            }

            private object ParseLiteral(string literal, object result)
            {
                if (_pos + literal.Length > _length)
                    throw new InvalidDataException("Unexpected end of JSON literal.");
                for (int i = 0; i < literal.Length; i++)
                {
                    if (_text[_pos + i] != literal[i])
                        throw new InvalidDataException("Invalid JSON literal.");
                }
                _pos += literal.Length;
                return result;
            }

            private object ParseNumber()
            {
                int start = _pos;
                bool isFloat = false;
                if (_text[_pos] == '-')
                    _pos++;
                if (_pos >= _length || _text[_pos] < '0' || _text[_pos] > '9')
                    throw new InvalidDataException("Invalid JSON number.");
                if (_text[_pos] == '0')
                {
                    _pos++;
                }
                else
                {
                    while (_pos < _length && _text[_pos] >= '0' && _text[_pos] <= '9')
                        _pos++;
                }

                if (_pos < _length && _text[_pos] == '.')
                {
                    isFloat = true;
                    _pos++;
                    if (_pos >= _length || _text[_pos] < '0' || _text[_pos] > '9')
                        throw new InvalidDataException("Invalid JSON number fraction.");
                    while (_pos < _length && _text[_pos] >= '0' && _text[_pos] <= '9')
                        _pos++;
                }

                if (_pos < _length && (_text[_pos] == 'e' || _text[_pos] == 'E'))
                {
                    isFloat = true;
                    _pos++;
                    if (_pos < _length && (_text[_pos] == '+' || _text[_pos] == '-'))
                        _pos++;
                    if (_pos >= _length || _text[_pos] < '0' || _text[_pos] > '9')
                        throw new InvalidDataException("Invalid JSON number exponent.");
                    while (_pos < _length && _text[_pos] >= '0' && _text[_pos] <= '9')
                        _pos++;
                }

                string slice = _text.Substring(start, _pos - start);
                if (!isFloat)
                {
                    long integer;
                    if (long.TryParse(slice, NumberStyles.Integer, CultureInfo.InvariantCulture, out integer))
                        return integer;
                }

                double number;
                if (double.TryParse(slice, NumberStyles.Float, CultureInfo.InvariantCulture, out number))
                    return number;
                throw new InvalidDataException("Invalid JSON number '" + slice + "'.");
            }
        }
    }
}
