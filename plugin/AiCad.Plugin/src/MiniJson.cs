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
