using System; using System.IO; using System.Linq; using System.Collections.Generic; using AiCad; using AiCad.Engine;
class P {
  static List<object> L(params object[] a) => a.ToList();
  static int Main(string[] a) {
    var rules = Rules.Default();
    var proj = Project.FromJson(File.ReadAllText(a[0]));
    if (a.Length > 2) { // 오류 메시지 시험
      try { proj.Build(rules); Console.WriteLine("NOERR"); } catch (SpecError e) { Console.WriteLine(e.Message); } return 0; }
    var r = proj.Build(rules); var d = r.Drawing;
    var ents = new Dictionary<string, object> {
      {"rects", d.Rects.Select(x => (object)L(x.Layer, x.X0, x.Y0, x.X1, x.Y1)).ToList()},
      {"lines", d.Lines.Select(x => (object)L(x.Layer, x.P.X, x.P.Y, x.Q.X, x.Q.Y)).ToList()},
      {"plines", d.Plines.Select(x => (object)L(x.Layer, x.Closed, x.Pts.Select(p => (object)L(p.X, p.Y)).ToList())).ToList()},
      {"arcs", d.Arcs.Select(x => (object)L(x.Layer, x.C.X, x.C.Y, x.R, x.A1, x.A2)).ToList()},
      {"hatches", d.Hatches.Select(x => (object)L(x.X0, x.Y0, x.X1, x.Y1)).ToList()},
      {"dims", d.Dims.Select(x => (object)L(x.P.X, x.P.Y, x.Q.X, x.Q.Y, x.Loc.X, x.Loc.Y, x.Text)).ToList()},
      {"texts", d.Texts.Select(x => (object)L(x.At.X, x.At.Y, x.H, x.S)).ToList()},
    };
    var outd = new Dictionary<string, object> { {"entities", ents}, {"info", r.Info.Cast<object>().ToList()}, {"cutlist", r.Parts.Select(p => (object)p.ToDict()).ToList()},
      {"style_layers", d.Style.Layers.ToDictionary(k => k.Key, k => (object)k.Value)}, {"dimvars", d.Style.DimVars.ToDictionary(k => k.Key, k => (object)k.Value)} };
    File.WriteAllText(a[1], MiniJson.Serialize(outd));
    File.WriteAllText(a[1] + ".md", Parts.ToMarkdown(r.Parts, "재단표 — " + proj.Name));
    File.WriteAllText(a[1] + ".csv", Parts.ToCsv(r.Parts));
    Console.WriteLine($"C# 엔진: 객체 {d.Count}개, 가구 {r.Specs.Count}개");
    return 0; } }
