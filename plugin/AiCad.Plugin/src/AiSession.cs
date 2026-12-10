using System;
using System.Collections.Generic;
using System.IO;
using AiCad.Ai;
using AiCad.Engine;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;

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
            Tools = new DrawingTools(project, Rules.Load()) { OnChanged = Apply, GetSelection = SelectedFurniture };
            Assistant = new Assistant(Ui.AiSettings.Create(), Tools);
        }

        /// <summary>사용자가 U/Ctrl+Z 등으로 도면을 바꿨을 수 있으니, 요청 전에 DWG의 가구 목록을 다시 읽는다.</summary>
        public void RefreshFromDwg()
        {
            var p = ProjectStore.Load(Doc.Database);
            if (p != null) Tools.Project = p;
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
