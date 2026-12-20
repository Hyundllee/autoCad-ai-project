using System;
using System.Collections.Generic;
using Autodesk.AutoCAD.Colors;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

namespace AiCad
{
    public sealed class DrawResult
    {
        public int Erased;
        public int Skipped;     // 잠긴 레이어 등으로 지우지 못한 이전 객체
        public int Created;
        public List<string> Warnings = new List<string>();
    }

    /// <summary>
    /// 도면 JSON을 현재 도면의 모형 공간에 그린다.
    /// 이 플러그인이 만든 객체에는 XData(AICAD)를 붙여 두고, 다시 그릴 때 그 객체만 지운다.
    /// 사용자가 직접 그린 객체는 같은 레이어에 있어도 건드리지 않는다.
    /// </summary>
    public sealed class Drawer
    {
        public const string AppName = "AICAD";

        private readonly Database db;
        private readonly Transaction tr;
        private BlockTableRecord ms;
        private StyleInfo st;
        private ObjectId textStyleId, dimStyleId;
        private HashSet<string> hidden;
        private string tag;
        private DrawResult res;

        public Drawer(Database db, Transaction tr)
        {
            this.db = db;
            this.tr = tr;
        }

        private BlockTableRecord ModelSpace()
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForWrite);
        }

        // ---------------- 지우기 ----------------
        public int EraseManaged(out int skipped)
        {
            skipped = 0;
            int erased = 0;
            var space = ModelSpace();
            foreach (ObjectId id in space)
            {
                if (id.IsErased) continue;
                var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                if (ent == null) continue;
                using (var xd = ent.GetXDataForApplication(AppName))
                {
                    if (xd == null) continue;
                }
                try
                {
                    ent.UpgradeOpen();
                    ent.Erase();
                    erased++;
                }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    skipped++;   // 잠긴 레이어 등
                }
            }
            return erased;
        }

        // ---------------- 그리기 ----------------
        public DrawResult Draw(DrawingData d)
        {
            res = new DrawResult();
            st = d.Style;
            hidden = new HashSet<string>(st.HiddenLayers, StringComparer.OrdinalIgnoreCase);
            tag = string.IsNullOrEmpty(d.Name) ? "drawing" : d.Name;

            res.Erased = EraseManaged(out res.Skipped);
            ms = ModelSpace();
            db.Insunits = UnitsValue.Millimeters;

            EnsureRegApp();
            EnsureLayers();
            textStyleId = EnsureTextStyle();
            dimStyleId = EnsureDimStyle();

            foreach (var r in d.Rects) Add(Rect(r.X0, r.Y0, r.X1, r.Y1), r.Layer, r.Owner, r.Part);
            foreach (var p in d.Plines)
            {
                var pl = new Polyline();
                for (int i = 0; i < p.Pts.Count; i++) pl.AddVertexAt(i, new Point2d(p.Pts[i].X, p.Pts[i].Y), 0, 0, 0);
                pl.Closed = p.Closed;
                Add(pl, p.Layer, p.Owner, p.Part);
            }
            foreach (var l in d.Lines)
            {
                var ln = new Line(P3(l.P), P3(l.Q));
                Add(ln, l.Layer, l.Owner, l.Part);
                if (hidden.Contains(l.Layer)) ln.LinetypeScale = st.HiddenLtScale;
            }
            foreach (var a in d.Arcs)
            {
                var arc = new Arc(P3(a.C), a.R, Rad(a.A1), Rad(a.A2));
                Add(arc, a.Layer, a.Owner, a.Part);
                if (hidden.Contains(a.Layer)) arc.LinetypeScale = st.HiddenLtScale;
            }
            foreach (var h in d.Hatches) AddHatch(h);
            foreach (var dm in d.Dims)
            {
                bool vertical = Math.Abs(dm.P.X - dm.Q.X) < 1e-9;
                var dim = new RotatedDimension(vertical ? Math.PI / 2 : 0, P3(dm.P), P3(dm.Q), P3(dm.Loc),
                                               dm.Text ?? "", dimStyleId);
                Add(dim, dm.Layer, dm.Owner, dm.Part);
                if (dm.TextAt.HasValue) dim.TextPosition = P3(dm.TextAt.Value);   // 좁은 치수: 글자를 치수선 밖으로
            }
            foreach (var t in d.Texts)
            {
                var tx = new DBText();
                tx.SetDatabaseDefaults(db);
                tx.TextString = t.S;
                tx.Height = t.H;
                tx.TextStyleId = textStyleId;
                tx.Justify = AttachmentPoint.MiddleCenter;
                tx.Position = P3(t.At);
                tx.AlignmentPoint = P3(t.At);
                Add(tx, t.Layer, t.Owner, t.Part);
                tx.AdjustAlignment(db);
            }
            return res;
        }

        /// <summary>AI 객체의 소유 가구 id (XData 두 번째 문자열). AI 객체가 아니면 null.</summary>
        public static string OwnerOf(Entity ent)
        {
            using (var xd = ent.GetXDataForApplication(AppName))
            {
                if (xd == null) return null;
                var vals = xd.AsArray();
                return vals.Length >= 3 ? Convert.ToString(vals[2].Value) : "";
            }
        }

        /// <summary>AI 객체의 부분 이름 (XData 세 번째 문자열). 예전 버전으로 그린 객체면 "".</summary>
        public static string PartOf(Entity ent)
        {
            using (var xd = ent.GetXDataForApplication(AppName))
            {
                if (xd == null) return null;
                var vals = xd.AsArray();
                return vals.Length >= 4 ? Convert.ToString(vals[3].Value) : "";
            }
        }

        // ---------------- 도형 ----------------
        private static Point3d P3(Pt p) => new Point3d(p.X, p.Y, 0);
        private static double Rad(double deg) => deg * Math.PI / 180.0;

        private static Polyline Rect(double x0, double y0, double x1, double y1)
        {
            var pl = new Polyline();
            pl.AddVertexAt(0, new Point2d(x0, y0), 0, 0, 0);
            pl.AddVertexAt(1, new Point2d(x1, y0), 0, 0, 0);
            pl.AddVertexAt(2, new Point2d(x1, y1), 0, 0, 0);
            pl.AddVertexAt(3, new Point2d(x0, y1), 0, 0, 0);
            pl.Closed = true;
            return pl;
        }

        private void Add(Entity e, string layer, string owner, string part)
        {
            e.SetDatabaseDefaults(db);
            e.Layer = LayerOrDefault(layer);
            ms.AppendEntity(e);
            tr.AddNewlyCreatedDBObject(e, true);
            e.XData = new ResultBuffer(
                new TypedValue((int)DxfCode.ExtendedDataRegAppName, AppName),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, tag),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, owner ?? ""),
                new TypedValue((int)DxfCode.ExtendedDataAsciiString, part ?? ""));   // 어느 부분인지 (예: 몸통 도면 · 2번 통 · 하부장 선반 1)
            res.Created++;
        }

        private void AddHatch(HatchE h)
        {
            var hatch = new Hatch();
            Add(hatch, h.Layer, h.Owner, h.Part);
            hatch.ColorIndex = st.HatchColor;
            hatch.PatternScale = st.HatchScale;           // 패턴 지정 전에 축척을 넣어야 반영된다
            hatch.SetHatchPattern(HatchPatternType.PreDefined, st.HatchPattern);
            hatch.Associative = false;
            var pts = new Point2dCollection
            {
                new Point2d(h.X0, h.Y0), new Point2d(h.X1, h.Y0),
                new Point2d(h.X1, h.Y1), new Point2d(h.X0, h.Y1), new Point2d(h.X0, h.Y0),
            };
            var bulges = new DoubleCollection { 0, 0, 0, 0, 0 };
            hatch.AppendLoop(HatchLoopTypes.Default, pts, bulges);
            hatch.EvaluateHatch(true);
        }

        // ---------------- 스타일 준비 ----------------
        private string LayerOrDefault(string layer)
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            if (lt.Has(layer)) return layer;
            res.Warnings.Add($"레이어 '{layer}'가 스타일 목록에 없어 새로 만들었습니다");
            MakeLayer(layer, 7, false);
            return layer;
        }

        private void EnsureRegApp()
        {
            var rat = (RegAppTable)tr.GetObject(db.RegAppTableId, OpenMode.ForRead);
            if (rat.Has(AppName)) return;
            rat.UpgradeOpen();
            var r = new RegAppTableRecord { Name = AppName };
            rat.Add(r);
            tr.AddNewlyCreatedDBObject(r, true);
        }

        private ObjectId HiddenLinetype()
        {
            var ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            if (!ltt.Has("HIDDEN"))
            {
                try { db.LoadLineTypeFile("HIDDEN", "acadiso.lin"); }
                catch (Autodesk.AutoCAD.Runtime.Exception)
                {
                    try { db.LoadLineTypeFile("HIDDEN", "acad.lin"); }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { }
                }
                ltt = (LinetypeTable)tr.GetObject(db.LinetypeTableId, OpenMode.ForRead);
            }
            if (ltt.Has("HIDDEN")) return ltt["HIDDEN"];
            res.Warnings.Add("HIDDEN 선종류를 불러오지 못해 점선 레이어를 실선으로 표시합니다");
            return db.ContinuousLinetype;
        }

        private void EnsureLayers()
        {
            ObjectId hiddenLt = ObjectId.Null;
            foreach (var kv in st.Layers)
            {
                bool isHidden = hidden.Contains(kv.Key);
                if (isHidden && hiddenLt.IsNull) hiddenLt = HiddenLinetype();
                MakeLayer(kv.Key, kv.Value, isHidden, hiddenLt);
            }
        }

        private void MakeLayer(string name, int color, bool isHidden, ObjectId hiddenLt = default(ObjectId))
        {
            var lt = (LayerTable)tr.GetObject(db.LayerTableId, OpenMode.ForRead);
            LayerTableRecord rec;
            if (lt.Has(name))
            {
                rec = (LayerTableRecord)tr.GetObject(lt[name], OpenMode.ForWrite);
            }
            else
            {
                rec = new LayerTableRecord { Name = name };
                lt.UpgradeOpen();
                lt.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
            rec.Color = Color.FromColorIndex(ColorMethod.ByAci, (short)color);
            rec.LinetypeObjectId = isHidden && !hiddenLt.IsNull ? hiddenLt : db.ContinuousLinetype;
        }

        private ObjectId EnsureTextStyle()
        {
            var tst = (TextStyleTable)tr.GetObject(db.TextStyleTableId, OpenMode.ForRead);
            TextStyleTableRecord rec;
            if (tst.Has(st.TextStyle))
            {
                rec = (TextStyleTableRecord)tr.GetObject(tst[st.TextStyle], OpenMode.ForWrite);
            }
            else
            {
                rec = new TextStyleTableRecord { Name = st.TextStyle };
                tst.UpgradeOpen();
                tst.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
            rec.FileName = st.Font;
            rec.TextSize = 0;
            rec.XScale = 1;
            return rec.ObjectId;
        }

        private ObjectId EnsureDimStyle()
        {
            var dst = (DimStyleTable)tr.GetObject(db.DimStyleTableId, OpenMode.ForRead);
            DimStyleTableRecord rec;
            if (dst.Has(st.DimStyle))
            {
                rec = (DimStyleTableRecord)tr.GetObject(dst[st.DimStyle], OpenMode.ForWrite);
            }
            else
            {
                rec = new DimStyleTableRecord { Name = st.DimStyle };
                dst.UpgradeOpen();
                dst.Add(rec);
                tr.AddNewlyCreatedDBObject(rec, true);
            }
            var v = st.DimVars;
            double Get(string k, double def) => v.TryGetValue(k, out double x) ? x : def;
            Color Aci(string k, short def) => Color.FromColorIndex(ColorMethod.ByAci, (short)Get(k, def));

            rec.Dimlfac = Get("DIMLFAC", 1);      // 1이 아니면 치수가 배율만큼 틀어진다
            rec.Dimalt = Get("DIMALT", 0) != 0;
            rec.Dimrnd = Get("DIMRND", 0);
            rec.Dimscale = Get("DIMSCALE", 1);
            rec.Dimtxt = Get("DIMTXT", 2.5);
            rec.Dimasz = Get("DIMASZ", 2.5);
            rec.Dimexo = Get("DIMEXO", 0.625);
            rec.Dimexe = Get("DIMEXE", 1.25);
            rec.Dimgap = Get("DIMGAP", 0.625);
            rec.Dimtad = (int)Get("DIMTAD", 1);
            rec.Dimtih = Get("DIMTIH", 0) != 0;
            rec.Dimtoh = Get("DIMTOH", 0) != 0;
            rec.Dimclrt = Aci("DIMCLRT", 3);
            rec.Dimclrd = Aci("DIMCLRD", 8);
            rec.Dimclre = Aci("DIMCLRE", 8);
            rec.Dimdec = (int)Get("DIMDEC", 0);
            rec.Dimzin = (int)Get("DIMZIN", 8);
            rec.Dimtxsty = textStyleId;
            return rec.ObjectId;
        }
    }
}
