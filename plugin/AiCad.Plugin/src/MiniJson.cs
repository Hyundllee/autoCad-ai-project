using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace AiCad
{
    /// <summary>
    /// 외부 라이브러리 없이 JSON을 읽는 작은 파서.
    /// .NET Framework 4.8(AutoCAD 2023·2024)과 .NET 8/10에서 같은 코드로 동작하게 하려고 직접 만든다.
    /// 결과: Dictionary&lt;string, object&gt; / List&lt;object&gt; / double / string / bool / null
    /// </summary>
    public static class MiniJson
    {
        public static object Parse(string text)
        {
            var p = new Parser(text);
            p.SkipWs();
            var v = p.ReadValue();
            p.SkipWs();
            if (!p.End) throw p.Error("JSON 뒤에 알 수 없는 내용이 있습니다");
            return v;
        }

        /// <summary>깊은 복사 (Dictionary / List / 값)</summary>
        public static object Clone(object v)
        {
            if (v is Dictionary<string, object> d)
            {
                var o = new Dictionary<string, object>(StringComparer.Ordinal);
                foreach (var kv in d) o[kv.Key] = Clone(kv.Value);
                return o;
            }
            if (v is List<object> l)
            {
                var o = new List<object>(l.Count);
                foreach (var x in l) o.Add(Clone(x));
                return o;
            }
            return v;
        }

        /// <summary>JSON 문자열로 쓰기. 숫자는 int/long/double 모두 지원, 한글은 그대로.</summary>
        public static string Serialize(object v, bool indent = false)
        {
            var sb = new StringBuilder();
            Write(sb, v, indent, 0);
            return sb.ToString();
        }

        private static void Nl(StringBuilder sb, bool indent, int depth)
        {
            if (!indent) return;
            sb.Append('\n').Append(' ', depth * 2);
        }

        private static void Write(StringBuilder sb, object v, bool indent, int depth)
        {
            switch (v)
            {
                case null: sb.Append("null"); return;
                case string s: WriteString(sb, s); return;
                case bool b: sb.Append(b ? "true" : "false"); return;
                case double d:
                    if (double.IsNaN(d) || double.IsInfinity(d)) { sb.Append("null"); return; }
                    sb.Append(d == Math.Floor(d) && Math.Abs(d) < 1e15 ? ((long)d).ToString(CultureInfo.InvariantCulture) : d.ToString("R", CultureInfo.InvariantCulture));
                    return;
                case float f: Write(sb, (double)f, indent, depth); return;
                case int i: sb.Append(i.ToString(CultureInfo.InvariantCulture)); return;
                case long l: sb.Append(l.ToString(CultureInfo.InvariantCulture)); return;
                case System.Collections.IDictionary dict:
                {
                    sb.Append('{');
                    bool first = true;
                    foreach (System.Collections.DictionaryEntry kv in dict)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Nl(sb, indent, depth + 1);
                        WriteString(sb, Convert.ToString(kv.Key, CultureInfo.InvariantCulture));
                        sb.Append(indent ? ": " : ":");
                        Write(sb, kv.Value, indent, depth + 1);
                    }
                    if (!first) Nl(sb, indent, depth);
                    sb.Append('}');
                    return;
                }
                case System.Collections.IEnumerable list:
                {
                    sb.Append('[');
                    bool first = true;
                    foreach (var x in list)
                    {
                        if (!first) sb.Append(',');
                        first = false;
                        Nl(sb, indent, depth + 1);
                        Write(sb, x, indent, depth + 1);
                    }
                    if (!first) Nl(sb, indent, depth);
                    sb.Append(']');
                    return;
                }
                default:
                    WriteString(sb, Convert.ToString(v, CultureInfo.InvariantCulture));
                    return;
            }
        }

        private static void WriteString(StringBuilder sb, string s)
        {
            sb.Append('"');
            foreach (char c in s)
            {
                switch (c)
                {
                    case '"': sb.Append("\\\""); break;
                    case '\\': sb.Append("\\\\"); break;
                    case '\n': sb.Append("\\n"); break;
                    case '\r': sb.Append("\\r"); break;
                    case '\t': sb.Append("\\t"); break;
                    default:
                        if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                        else sb.Append(c);
                        break;
                }
            }
            sb.Append('"');
        }

        private sealed class Parser
        {
            private readonly string s;
            private int i;
            public Parser(string text) { s = text ?? ""; if (s.Length > 0 && s[0] == '﻿') i = 1; }
            public bool End => i >= s.Length;

            public FormatException Error(string msg)
            {
                int line = 1;
                for (int k = 0; k < i && k < s.Length; k++) if (s[k] == '\n') line++;
                return new FormatException($"JSON 읽기 오류 ({line}번째 줄): {msg}");
            }

            public void SkipWs()
            {
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            }

            public object ReadValue()
            {
                if (End) throw Error("값이 없습니다");
                char c = s[i];
                if (c == '{') return ReadObject();
                if (c == '[') return ReadArray();
                if (c == '"') return ReadString();
                if (c == 't' && Match("true")) return true;
                if (c == 'f' && Match("false")) return false;
                if (c == 'n' && Match("null")) return null;
                if (c == '-' || char.IsDigit(c)) return ReadNumber();
                throw Error($"알 수 없는 문자 '{c}'");
            }

            private bool Match(string word)
            {
                if (string.CompareOrdinal(s, i, word, 0, word.Length) != 0) return false;
                i += word.Length;
                return true;
            }

            private Dictionary<string, object> ReadObject()
            {
                var d = new Dictionary<string, object>(StringComparer.Ordinal);
                i++; SkipWs();
                if (!End && s[i] == '}') { i++; return d; }
                while (true)
                {
                    SkipWs();
                    if (End || s[i] != '"') throw Error("이름(\"...\")이 와야 합니다");
                    string key = ReadString();
                    SkipWs();
                    if (End || s[i] != ':') throw Error("':'가 와야 합니다");
                    i++; SkipWs();
                    d[key] = ReadValue();
                    SkipWs();
                    if (End) throw Error("'}'가 없습니다");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == '}') { i++; return d; }
                    throw Error("',' 또는 '}'가 와야 합니다");
                }
            }

            private List<object> ReadArray()
            {
                var list = new List<object>();
                i++; SkipWs();
                if (!End && s[i] == ']') { i++; return list; }
                while (true)
                {
                    SkipWs();
                    list.Add(ReadValue());
                    SkipWs();
                    if (End) throw Error("']'가 없습니다");
                    if (s[i] == ',') { i++; continue; }
                    if (s[i] == ']') { i++; return list; }
                    throw Error("',' 또는 ']'가 와야 합니다");
                }
            }

            private string ReadString()
            {
                var sb = new StringBuilder();
                i++;
                while (true)
                {
                    if (End) throw Error("문자열이 닫히지 않았습니다");
                    char c = s[i++];
                    if (c == '"') return sb.ToString();
                    if (c != '\\') { sb.Append(c); continue; }
                    if (End) throw Error("잘못된 이스케이프");
                    char e = s[i++];
                    switch (e)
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
                            if (i + 4 > s.Length) throw Error("잘못된 \\u 이스케이프");
                            sb.Append((char)int.Parse(s.Substring(i, 4), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                            i += 4;
                            break;
                        default: throw Error($"잘못된 이스케이프 \\{e}");
                    }
                }
            }

            private double ReadNumber()
            {
                int start = i;
                if (s[i] == '-') i++;
                while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.' || s[i] == 'e' || s[i] == 'E' || s[i] == '+' || s[i] == '-')) i++;
                string num = s.Substring(start, i - start);
                if (!double.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                    throw Error($"숫자가 아닙니다: {num}");
                return v;
            }
        }
    }
}
