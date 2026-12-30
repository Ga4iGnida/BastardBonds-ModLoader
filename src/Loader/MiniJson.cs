using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace BBModAPI {
    // Minimal flat JSON parser for mod.json manifests (zero external dependencies, CLR v2.0).
    // Supports objects with string, bool, int/number, null, and string-array values.
    public static class MiniJson {
        public static Dictionary<string, object> ParseObject(string text) {
            int i = (text != null && text.Length > 0 && text[0] == '\uFEFF') ? 1 : 0;
            SkipWs(text, ref i);
            Expect(text, ref i, '{');
            var map = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            SkipWs(text, ref i);
            if (i < text.Length && text[i] == '}') { i++; return map; }
            while (i < text.Length) {
                SkipWs(text, ref i);
                string key = ReadString(text, ref i);
                SkipWs(text, ref i);
                Expect(text, ref i, ':');
                SkipWs(text, ref i);
                map[key] = ReadValue(text, ref i);
                SkipWs(text, ref i);
                if (i < text.Length && text[i] == ',') { i++; continue; }
                Expect(text, ref i, '}');
                return map;
            }
            throw new FormatException("Unterminated JSON object.");
        }

        static object ReadValue(string s, ref int i) {
            if (i >= s.Length) throw new FormatException("Unexpected end of JSON.");
            char c = s[i];
            if (c == '"') return ReadString(s, ref i);
            if (c == '[') return ReadStringArray(s, ref i);
            if (c == 't' && Match(s, ref i, "true")) return true;
            if (c == 'f' && Match(s, ref i, "false")) return false;
            if (c == 'n' && Match(s, ref i, "null")) return null;
            if (c == '-' || (c >= '0' && c <= '9')) return ReadNumber(s, ref i);
            throw new FormatException("Unexpected JSON token at index " + i + ": '" + c + "'.");
        }

        static List<string> ReadStringArray(string s, ref int i) {
            Expect(s, ref i, '[');
            var list = new List<string>();
            SkipWs(s, ref i);
            if (i < s.Length && s[i] == ']') { i++; return list; }
            while (i < s.Length) {
                SkipWs(s, ref i);
                list.Add(ReadString(s, ref i));
                SkipWs(s, ref i);
                if (i < s.Length && s[i] == ',') { i++; continue; }
                Expect(s, ref i, ']');
                return list;
            }
            throw new FormatException("Unterminated JSON array.");
        }

        static string ReadString(string s, ref int i) {
            Expect(s, ref i, '"');
            var sb = new StringBuilder();
            while (i < s.Length) {
                char c = s[i++];
                if (c == '"') return sb.ToString();
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) throw new FormatException("Unterminated escape.");
                char e = s[i++];
                switch (e) {
                    case '"': sb.Append('"'); break;
                    case '\\': sb.Append('\\'); break;
                    case '/': sb.Append('/'); break;
                    case 'b': sb.Append('\b'); break;
                    case 'f': sb.Append('\f'); break;
                    case 'n': sb.Append('\n'); break;
                    case 'r': sb.Append('\r'); break;
                    case 't': sb.Append('\t'); break;
                    case 'u':
                        if (i + 4 > s.Length) throw new FormatException("Invalid unicode escape.");
                        sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                        i += 4;
                        break;
                    default: throw new FormatException("Unknown escape: \\" + e);
                }
            }
            throw new FormatException("Unterminated JSON string.");
        }

        static int ReadNumber(string s, ref int i) {
            int start = i;
            if (s[i] == '-') i++;
            while (i < s.Length && s[i] >= '0' && s[i] <= '9') i++;
            return int.Parse(s.Substring(start, i - start), CultureInfo.InvariantCulture);
        }

        static bool Match(string s, ref int i, string literal) {
            if (i + literal.Length > s.Length) return false;
            if (string.CompareOrdinal(s, i, literal, 0, literal.Length) != 0) return false;
            i += literal.Length;
            return true;
        }

        static void SkipWs(string s, ref int i) {
            while (i < s.Length && (s[i] == ' ' || s[i] == '\t' || s[i] == '\r' || s[i] == '\n')) i++;
        }

        static void Expect(string s, ref int i, char ch) {
            if (i >= s.Length || s[i] != ch)
                throw new FormatException("Expected '" + ch + "' at index " + i + ".");
            i++;
        }
    }
}
