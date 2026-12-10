using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace AiCad.Engine
{
    /// <summary>
    /// 사용자가 "기억해"라고 정한 것: 메모(규칙 문장), 작도 규칙 값 바꾸기, 내 기호 모양(셔츠 등).
    /// %APPDATA%\AiCadAssistant\memory.json 에 저장 → 다음에 AutoCAD를 켜도, 다른 도면이어도, AI를 바꿔도 그대로 쓴다.
    /// AI 모델을 학습시키는 것이 아니라 플러그인이 저장했다가 매번 적용한다.
    /// </summary>
    public sealed class UserMemory
    {
        public sealed class Note
        {
            public string Text;
            public string Rule;     // 바꾼 작도 규칙 (예: door.handle.center_y), 없으면 null
            public double? Value;
        }

        public readonly List<Note> Notes = new List<Note>();
        public readonly Dictionary<string, Shape> Shapes = new Dictionary<string, Shape>();

        /// <summary>저장 위치 (시험할 때 바꿀 수 있음)</summary>
        public static string FilePath =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "AiCadAssistant", "memory.json");

        /// <summary>기억할 수 있는 기호 종류</summary>
        public static readonly Dictionary<string, string> ShapeKinds = new Dictionary<string, string>
        {
            { "garment", "의류(옷걸이에 걸린 옷)" },
        };

        public static UserMemory Load()
        {
            var m = new UserMemory();
            try
            {
                if (!File.Exists(FilePath)) return m;
                if (!(MiniJson.Parse(File.ReadAllText(FilePath, Encoding.UTF8)) is Dictionary<string, object> d)) return m;
                if (d.TryGetValue("notes", out object no) && no is List<object> nl)
                    foreach (var o in nl.OfType<Dictionary<string, object>>())
                        m.Notes.Add(new Note
                        {
                            Text = o.TryGetValue("text", out object t) ? Convert.ToString(t, CultureInfo.InvariantCulture) : "",
                            Rule = o.TryGetValue("rule", out object r) && r != null ? Convert.ToString(r, CultureInfo.InvariantCulture) : null,
                            Value = o.TryGetValue("value", out object v) && v != null ? Convert.ToDouble(v, CultureInfo.InvariantCulture) : (double?)null,
                        });
                if (d.TryGetValue("shapes", out object so) && so is Dictionary<string, object> sd)
                    foreach (var kv in sd)
                        if (kv.Value is Dictionary<string, object> sh) m.Shapes[kv.Key] = Shape.FromDict(sh);
            }
            catch (Exception e) when (e is FormatException || e is IOException || e is InvalidCastException || e is UnauthorizedAccessException) { }
            return m;
        }

        public void Save()
        {
            var d = new Dictionary<string, object>
            {
                { "_설명", "MOA CAD AI 도우미가 기억하는 내 규칙과 기호. 지우려면 채팅에서 '○○ 잊어줘'라고 하거나 이 파일을 지우세요." },
                { "notes", Notes.Select(n => (object)new Dictionary<string, object> { { "text", n.Text }, { "rule", n.Rule }, { "value", n.Value } }).ToList() },
                { "shapes", Shapes.ToDictionary(kv => kv.Key, kv => (object)kv.Value.ToDict()) },
            };
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, MiniJson.Serialize(d, true), new UTF8Encoding(false));
        }

        /// <summary>규칙 값 바꾸기를 Rules에 덮어쓴다 (나중에 정한 것이 이김)</summary>
        public void ApplyTo(Rules rules)
        {
            foreach (var n in Notes)
                if (!string.IsNullOrEmpty(n.Rule) && n.Value.HasValue)
                {
                    try { rules.Set(n.Rule, n.Value.Value); } catch (KeyNotFoundException) { }   // 규칙 파일이 바뀌어 없어진 항목은 무시
                }
            foreach (var kv in Shapes) rules.Shapes[kv.Key] = kv.Value;
        }

        /// <summary>AI 안내문에 넣을 글 (고정 부분, 바뀔 때만 다시 캐시됨)</summary>
        public string PromptText()
        {
            if (Notes.Count == 0 && Shapes.Count == 0) return "";
            var sb = new StringBuilder("## 사용자가 기억하라고 한 것 (항상 따른다)\n");
            for (int i = 0; i < Notes.Count; i++)
            {
                sb.Append($"{i + 1}. {Notes[i].Text}");
                if (!string.IsNullOrEmpty(Notes[i].Rule)) sb.Append($"  [규칙 {Notes[i].Rule} = {Num(Notes[i].Value)} 적용 중]");
                sb.Append('\n');
            }
            foreach (var kv in Shapes)
                sb.Append($"- 내 기호: {ShapeKinds.GetValueOrDefault2(kv.Key)} → 사용자가 저장한 '{kv.Value.Label}' 모양으로 그림\n");
            return sb.ToString();
        }

        private static string Num(double? v) => v.HasValue ? v.Value.ToString("0.###", CultureInfo.InvariantCulture) : "";
    }

    /// <summary>사용자가 그린 기호 모양. (0,0) = 모양의 맨 위 가운데. 단위 mm, 그린 크기 그대로.</summary>
    public sealed class Shape
    {
        public sealed class PolyPart { public List<Pt> Pts = new List<Pt>(); public bool Closed; }
        public sealed class ArcPart { public Pt C; public double R, A1, A2; }

        public string Label = "";
        public readonly List<PolyPart> Plines = new List<PolyPart>();
        public readonly List<ArcPart> Arcs = new List<ArcPart>();

        public bool IsEmpty => Plines.Count == 0 && Arcs.Count == 0;

        /// <summary>도면 좌표의 모양 → (0,0)이 맨 위 가운데가 되도록 옮긴다</summary>
        public void Normalize()
        {
            double minX = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
            void Take(double x, double y) { minX = Math.Min(minX, x); maxX = Math.Max(maxX, x); maxY = Math.Max(maxY, y); }
            foreach (var p in Plines) foreach (var q in p.Pts) Take(q.X, q.Y);
            foreach (var a in Arcs) { Take(a.C.X - a.R, a.C.Y); Take(a.C.X + a.R, a.C.Y + a.R); }
            if (IsEmpty) return;
            double ox = (minX + maxX) / 2, oy = maxY;
            foreach (var p in Plines) for (int i = 0; i < p.Pts.Count; i++) p.Pts[i] = new Pt(R1(p.Pts[i].X - ox), R1(p.Pts[i].Y - oy));
            foreach (var a in Arcs) a.C = new Pt(R1(a.C.X - ox), R1(a.C.Y - oy));
        }

        private static double R1(double v) => Math.Round(v, 2);

        /// <summary>모양 크기 (가로, 세로)</summary>
        public double[] Size()
        {
            double minX = 0, maxX = 0, minY = 0;
            foreach (var p in Plines) foreach (var q in p.Pts) { minX = Math.Min(minX, q.X); maxX = Math.Max(maxX, q.X); minY = Math.Min(minY, q.Y); }
            foreach (var a in Arcs) { minX = Math.Min(minX, a.C.X - a.R); maxX = Math.Max(maxX, a.C.X + a.R); minY = Math.Min(minY, a.C.Y - a.R); }
            return new[] { maxX - minX, -minY };
        }

        /// <summary>(x, y)가 맨 위 가운데가 되게 그린다</summary>
        public void Draw(Canvas c, string layer, double x, double y)
        {
            foreach (var p in Plines) c.Pline(layer, p.Pts.Select(q => new Pt(x + q.X, y + q.Y)).ToList(), p.Closed);
            foreach (var a in Arcs) c.Arc(layer, x + a.C.X, y + a.C.Y, a.R, a.A1, a.A2);
        }

        public Dictionary<string, object> ToDict() => new Dictionary<string, object>
        {
            { "label", Label },
            { "plines", Plines.Select(p => (object)new Dictionary<string, object>
                { { "closed", p.Closed }, { "pts", p.Pts.Select(q => (object)new List<object> { q.X, q.Y }).ToList() } }).ToList() },
            { "arcs", Arcs.Select(a => (object)new Dictionary<string, object>
                { { "c", new List<object> { a.C.X, a.C.Y } }, { "r", a.R }, { "a1", a.A1 }, { "a2", a.A2 } }).ToList() },
        };

        public static Shape FromDict(Dictionary<string, object> d)
        {
            var s = new Shape { Label = d.TryGetValue("label", out object l) ? Convert.ToString(l, CultureInfo.InvariantCulture) : "" };
            if (d.TryGetValue("plines", out object po) && po is List<object> pl)
                foreach (var o in pl.OfType<Dictionary<string, object>>())
                {
                    var pp = new PolyPart { Closed = o.TryGetValue("closed", out object c) && c is bool b && b };
                    if (o.TryGetValue("pts", out object pts) && pts is List<object> plist)
                        foreach (var q in plist.OfType<List<object>>()) pp.Pts.Add(new Pt(D(q[0]), D(q[1])));
                    if (pp.Pts.Count >= 2) s.Plines.Add(pp);
                }
            if (d.TryGetValue("arcs", out object ao) && ao is List<object> al)
                foreach (var o in al.OfType<Dictionary<string, object>>())
                {
                    var c = (List<object>)o["c"];
                    s.Arcs.Add(new ArcPart { C = new Pt(D(c[0]), D(c[1])), R = D(o["r"]), A1 = D(o["a1"]), A2 = D(o["a2"]) });
                }
            return s;
        }

        private static double D(object v) => Convert.ToDouble(v, CultureInfo.InvariantCulture);
    }

    internal static class DictExt
    {
        public static string GetValueOrDefault2(this Dictionary<string, string> d, string k) => d.TryGetValue(k, out string v) ? v : k;
    }
}
