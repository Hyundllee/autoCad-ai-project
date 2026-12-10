using System;
using System.Collections.Generic;
using System.IO;
using AiCad.Ai;
using AiCad.Engine;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Shape = AiCad.Engine.Shape;   // AutoCAD에도 Shape(모양 객체)가 있어서 이름을 정해 둠

namespace AiCad
{
    /// <summary>
    /// 도면(문서) 하나에 붙는 AI 작업 상태: 가구 목록, 대화, 되돌리기 기록.
    /// 가구 목록의 원본은 DWG 안(ProjectStore)이고, 요청마다 DWG에서 다시 읽는다.
    /// </summary>
    public sealed class AiSession
    {
        private static readonly Dictionary<Document, AiSession> sessions = new Dictionary<Document, AiSession>();

        public readonly Document Doc;
        public readonly DrawingTools Tools;
        public readonly Assistant Assistant;
        public readonly Stack<string> UndoStack = new Stack<string>();
        public readonly List<KeyValuePair<string, string>> Transcript = new List<KeyValuePair<string, string>>();

        public static AiSession For(Document doc)
        {
            if (doc == null) return null;
            if (!sessions.TryGetValue(doc, out AiSession s))
            {
                s = new AiSession(doc);
                sessions[doc] = s;
            }
            return s;
        }

        public static void Forget(Document doc) => sessions.Remove(doc);

        private AiSession(Document doc)
        {
            Doc = doc;
            var project = ProjectStore.Load(doc.Database) ?? new Project { Name = Path.GetFileNameWithoutExtension(doc.Name) };
            Tools = new DrawingTools(project, Rules.Load(), UserMemory.Load())
            {
                OnChanged = Apply, GetSelection = SelectedFurniture, CaptureShape = CaptureSelectedShape,
                ReloadRules = Rules.Load, LoadMemory = UserMemory.Load, CreateDrawing = CreateDrawing,
            };
            Assistant = new Assistant(Ui.AiSettings.Create(), Tools);
            try { doc.Editor.PointMonitor += OnPointMonitor; } catch (Autodesk.AutoCAD.Runtime.Exception) { }
        }

        // ---------------- 마우스가 가리키는 곳 ----------------
        private Point3d lastPoint;
        private bool hasPoint;
        private ObjectId lastHover = ObjectId.Null;

        /// <summary>도면 위에서 마우스가 움직일 때마다: 위치와 마우스 아래 객체를 기억해 둔다 (가볍게)</summary>
        private void OnPointMonitor(object sender, PointMonitorEventArgs e)
        {
            try
            {
                lastPoint = e.Context.RawPoint;
                hasPoint = true;
                var picked = e.Context.GetPickedEntities();
                lastHover = ObjectId.Null;
                if (picked != null && picked.Length > 0)
                {
                    var ids = picked[0].GetObjectIds();
                    if (ids != null && ids.Length > 0) lastHover = ids[ids.Length - 1];
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
        }

        /// <summary>
        /// "동구리"라고 부른 순간 마우스가 가리키던 곳을 글로: 예) "가구2 · 몸통 도면 · 2번 통 · 하부장 선반 1 (x 5230, y 1180)".
        /// 가리킨 객체는 잠깐 강조해서 보여준다. 도면 위에 마우스가 없었으면 null.
        /// </summary>
        public string PointerTarget(out ObjectId hovered)
        {
            hovered = ObjectId.Null;
            if (!hasPoint) return null;
            string where = $"(x {Math.Round(lastPoint.X)}, y {Math.Round(lastPoint.Y)})";
            string what = "빈 곳";
            try
            {
                if (!lastHover.IsNull && !lastHover.IsErased)
                    using (var tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
                    {
                        if (tr.GetObject(lastHover, OpenMode.ForRead) is Entity ent)
                        {
                            string owner = Drawer.OwnerOf(ent);
                            if (owner == null) what = $"사용자가 그린 {ent.GetType().Name} (레이어 {ent.Layer})";
                            else
                            {
                                string part = Drawer.PartOf(ent);
                                what = owner + (string.IsNullOrEmpty(part) ? " (부분 정보 없음 — AIREDRAW로 다시 그리면 생김)" : " · " + part);
                            }
                            hovered = lastHover;
                        }
                        tr.Commit();
                    }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
            return what + " " + where;
        }

        /// <summary>가리킨 객체를 잠깐 강조 (2초)</summary>
        public void Flash(ObjectId id)
        {
            if (id.IsNull) return;
            try
            {
                using (var tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    (tr.GetObject(id, OpenMode.ForRead) as Entity)?.Highlight();
                    tr.Commit();
                }
                var t = new System.Windows.Forms.Timer { Interval = 2000 };
                t.Tick += (s, e) =>
                {
                    t.Stop(); t.Dispose();
                    try
                    {
                        using (var tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
                        {
                            if (!id.IsErased) (tr.GetObject(id, OpenMode.ForRead) as Entity)?.Unhighlight();
                            tr.Commit();
                        }
                    }
                    catch (Autodesk.AutoCAD.Runtime.Exception) { }
                };
                t.Start();
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
        }

        /// <summary>사용자가 U/Ctrl+Z 등으로 도면을 바꿨을 수 있으니, 요청 전에 DWG의 가구 목록을 다시 읽는다.</summary>
        public void RefreshFromDwg()
        {
            var p = ProjectStore.Load(Doc.Database);
            if (p != null) Tools.Project = p;
            // 다른 도면에서 기억을 바꿨을 수 있으니 기억·규칙도 다시 읽는다
            Tools.Memory = UserMemory.Load();
            Tools.Rules = Rules.Load();
        }

        /// <summary>설정이 바뀌었으면 AI 연결을 새로 만든다 (대화는 유지)</summary>
        public void RefreshProvider() => Assistant.Provider = Ui.AiSettings.Create();

        /// <summary>가구 목록을 도면에 그리고 DWG에 저장한다. 오류가 나면 아무것도 바뀌지 않는다.</summary>
        public void Apply(Project p, BuildResult br)
        {
            var db = Doc.Database;
            DrawResult res;
            using (Doc.LockDocument())
            using (var tr = db.TransactionManager.StartTransaction())
            {
                res = new Drawer(db, tr).Draw(br.Drawing);
                ProjectStore.Save(db, tr, p);
                tr.Commit();
            }
            Doc.Editor.UpdateScreen();
            if (res.Erased == 0 && res.Created > 0) Doc.SendStringToExecute("._ZOOM _E ", true, false, false);
        }

        public void SnapshotForUndo() => UndoStack.Push(Tools.Project.ToJson(false));

        /// <summary>AI가 바꾸기 전 상태로 되돌린다.</summary>
        public bool Undo()
        {
            if (UndoStack.Count == 0) return false;
            var p = Project.FromJson(UndoStack.Pop());
            Apply(p, p.Build(Tools.Rules));
            Tools.Project = p;
            return true;
        }

        /// <summary>
        /// 도면에서 선택한 선들을 기호 모양으로 (사용자가 직접 그린 선 + AI가 그린 의류). 곡선은 점으로 나눠 폴리선으로 바꾼다.
        /// 지원: 선, 폴리선, 호, 원, 스플라인, 타원 등 곡선. 글자·해치·치수는 뺀다.
        /// </summary>
        public Shape CaptureSelectedShape()
        {
            var shape = new Shape();
            try
            {
                var sel = Doc.Editor.SelectImplied();
                if (sel.Status != PromptStatus.OK || sel.Value == null) return null;
                using (var tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (ObjectId id in sel.Value.GetObjectIds())
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Curve cv)) continue;
                        string owner = Drawer.OwnerOf(cv);
                        if (owner != null && !(Drawer.PartOf(cv) ?? "").Contains("의류")) continue;   // AI가 그린 가구 선은 빼고, AI 의류는 포함
                        AddCurve(shape, cv);
                    }
                    tr.Commit();
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { return null; }
            return shape;
        }

        /// <summary>
        /// 새 도면 파일을 만든다: 지금 도면과 같은 폴더(저장 전 도면이면 '문서')에 저장하고, 옮길 가구가 있으면 그려 넣는다.
        /// 창은 요청이 끝난 뒤(AfterRun) 연다 — 작업 중에 도면이 바뀌지 않게.
        /// </summary>
        public string CreateDrawing(string name, Project copy, bool overwrite)
        {
            string folder = null;
            try { if (Doc.IsNamedDrawing) folder = Path.GetDirectoryName(Doc.Name); } catch (System.Exception) { folder = null; }
            if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            string path = Path.Combine(folder, name + ".dwg");
            foreach (Document open in Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager)
                if (string.Equals(open.Name, path, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"'{name}.dwg'가 이미 열려 있습니다. 다른 이름을 쓰세요");
            if (File.Exists(path) && !overwrite)
                throw new InvalidOperationException($"같은 이름 파일이 이미 있습니다: {path}. 덮어쓸지 사용자에게 물어보세요");

            using (var db = new Database(true, true))
            {
                db.Measurement = MeasurementValue.Metric;   // mm 도면
                db.Insunits = UnitsValue.Millimeters;
                if (copy.Furniture.Count > 0)
                {
                    var br = copy.Build(Tools.Rules);
                    var keep = HostApplicationServices.WorkingDatabase;
                    try
                    {
                        HostApplicationServices.WorkingDatabase = db;   // 글자 정렬·치수 스타일이 새 도면 기준으로 계산되게
                        using (var tr = db.TransactionManager.StartTransaction())
                        {
                            new Drawer(db, tr).Draw(br.Drawing);
                            ProjectStore.Save(db, tr, copy);
                            tr.Commit();
                        }
                    }
                    finally { HostApplicationServices.WorkingDatabase = keep; }
                }
                try { db.SaveAs(path, DwgVersion.Current); }
                catch (Autodesk.AutoCAD.Runtime.Exception e) { throw new InvalidOperationException("저장하지 못했습니다: " + e.Message); }
            }
            Tools.AfterRun = () =>
            {
                var nd = Autodesk.AutoCAD.ApplicationServices.Core.Application.DocumentManager.Open(path, false);
                if (copy.Furniture.Count > 0) nd.SendStringToExecute("._ZOOM _E ", true, false, false);
            };
            return path;
        }

        private static Pt P2(Point3d p) => new Pt(p.X, p.Y);

        private static void AddCurve(Shape shape, Curve cv)
        {
            const double Deg = 180.0 / Math.PI;
            if (cv is Line ln)
            {
                shape.Plines.Add(new Shape.PolyPart { Pts = { P2(ln.StartPoint), P2(ln.EndPoint) } });
                return;
            }
            if (cv is Arc arc)
            {
                shape.Arcs.Add(new Shape.ArcPart { C = P2(arc.Center), R = arc.Radius, A1 = arc.StartAngle * Deg, A2 = arc.EndAngle * Deg });
                return;
            }
            var part = new Shape.PolyPart { Closed = cv.Closed };
            if (cv is Polyline pl)
            {
                int segs = pl.Closed ? pl.NumberOfVertices : pl.NumberOfVertices - 1;
                for (int i = 0; i < pl.NumberOfVertices; i++)
                {
                    part.Pts.Add(P2(pl.GetPoint3dAt(i)));
                    if (i < segs && Math.Abs(pl.GetBulgeAt(i)) > 1e-9)          // 휘어진 구간은 8조각으로
                        for (int k = 1; k < 8; k++) part.Pts.Add(P2(pl.GetPointAtParameter(i + k / 8.0)));
                }
            }
            else
            {
                // 원·스플라인·타원 등: 48조각
                double s = cv.StartParam, e = cv.EndParam;
                int n = 48;
                for (int k = 0; k <= n; k++)
                {
                    if (cv.Closed && k == n) break;
                    part.Pts.Add(P2(cv.GetPointAtParameter(s + (e - s) * k / n)));
                }
            }
            if (part.Pts.Count >= 2) shape.Plines.Add(part);
        }

        /// <summary>도면에서 선택된 객체 중 AI 가구: 가구 id와 고른 부분들 (몇 번 통, 도어, 선반 …)</summary>
        public List<Ai.Picked> SelectedFurniture()
        {
            var ids = new List<Ai.Picked>();
            try
            {
                var sel = Doc.Editor.SelectImplied();
                if (sel.Status != PromptStatus.OK || sel.Value == null) return ids;
                using (var tr = Doc.Database.TransactionManager.StartOpenCloseTransaction())
                {
                    foreach (ObjectId id in sel.Value.GetObjectIds())
                    {
                        var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                        string owner = ent == null ? null : Drawer.OwnerOf(ent);
                        if (string.IsNullOrEmpty(owner)) continue;
                        var pk = ids.Find(x => x.Id == owner);
                        if (pk == null) ids.Add(pk = new Ai.Picked { Id = owner });
                        pk.Count++;
                        string part = Drawer.PartOf(ent);
                        if (!string.IsNullOrEmpty(part) && !pk.Parts.Contains(part)) pk.Parts.Add(part);
                    }
                    tr.Commit();
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception) { }
            return ids;
        }
    }
}
