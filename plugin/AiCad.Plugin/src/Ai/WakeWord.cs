using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace AiCad.Ai
{
    /// <summary>
    /// 부르는 말(예: "동구리") 찾기. 음성 인식은 비슷한 소리로 적기도 해서("동그리", "동굴이") 비슷한 말도 받는다.
    /// "동구리, 여기 선반 하나 더 넣어줘" → 부름 + 요청 "여기 선반 하나 더 넣어줘"
    /// </summary>
    public static class WakeWord
    {
        public const string Default = "동구리";

        /// <summary>부르는 말과 음성 인식이 잘못 적기 쉬운 비슷한 말들</summary>
        public static List<string> Variants(string word)
        {
            word = Squash(word);
            var list = new List<string> { word };
            if (word == "동구리")
                list.AddRange(new[] { "동그리", "동굴이", "똥구리", "동구이", "동굴리", "통구리", "동구리야", "dongguri" });
            return list.Distinct().OrderByDescending(v => v.Length).ToList();
        }

        /// <summary>
        /// 인식된 글에 부르는 말이 있으면 true. request = 부르는 말 뒤의 요청 (없으면 "").
        /// 부르는 말은 글 앞쪽(처음 몇 글자 안)에 있어야 한다 — 대화 중 우연히 나온 말에 반응하지 않게.
        /// </summary>
        public static bool Match(string heard, string word, out string request)
        {
            request = "";
            if (string.IsNullOrWhiteSpace(heard)) return false;
            string text = heard.Trim();
            // 띄어쓰기를 무시하고 찾되, 요청 부분은 원래 글에서 잘라낸다
            var map = new List<int>();   // squashed 위치 → 원래 위치
            var sq = new StringBuilder();
            for (int i = 0; i < text.Length; i++)
            {
                char c = text[i];
                if (char.IsWhiteSpace(c) || c == ',' || c == '.' || c == '!' || c == '?' || c == '~') continue;
                sq.Append(char.ToLowerInvariant(c)); map.Add(i);
            }
            string s = sq.ToString();
            foreach (var v in Variants(word))
            {
                int at = s.IndexOf(v, StringComparison.Ordinal);
                if (at < 0) continue;
                // 맨 앞이거나, 앞에 "야·저기·어·음·자·헤이" 같은 부르는 소리만 있을 때만 (대화 중 우연히 나온 말 무시)
                if (at > 0 && !Interjections.Contains(s.Substring(0, at))) continue;
                int endSq = at + v.Length;
                // "동구리야", "동구리아", "동구리님" 같은 부르는 꼬리 떼기 — 꼬리 뒤가 띄어쓰기·쉼표·끝일 때만 ("동구리 아래 칸"의 '아'는 남김)
                if (endSq < s.Length && (s[endSq] == '야' || s[endSq] == '아' || s[endSq] == '님'))
                {
                    int orig = map[endSq];
                    bool sepAfter = orig + 1 >= text.Length || char.IsWhiteSpace(text[orig + 1]) || ",.!?~".IndexOf(text[orig + 1]) >= 0;
                    bool sepBefore = orig > 0 && (char.IsWhiteSpace(text[orig - 1]) || ",.!?~".IndexOf(text[orig - 1]) >= 0);
                    if (sepAfter && !sepBefore) endSq++;
                }
                int cut = endSq >= map.Count ? text.Length : map[endSq];
                request = text.Substring(cut).TrimStart(' ', ',', '.', '!', '~').Trim();
                return true;
            }
            return false;
        }

        private static readonly HashSet<string> Interjections = new HashSet<string> { "야", "저기", "어", "음", "자", "헤이", "아", "그", "오케이", "저", "있잖아" };

        private static string Squash(string w) => new string((w ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToLowerInvariant();
    }
}
