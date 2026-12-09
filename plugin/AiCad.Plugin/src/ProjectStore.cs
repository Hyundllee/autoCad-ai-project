using System.Collections.Generic;
using System.Text;
using AiCad.Engine;
using Autodesk.AutoCAD.DatabaseServices;

namespace AiCad
{
    /// <summary>
    /// 가구 목록(Project)을 DWG 파일 안에 저장한다 (Named Objects Dictionary의 Xrecord).
    /// 도면 파일만 있으면 다음에 열어도 AI가 가구 사양을 그대로 이어서 고칠 수 있다.
    /// AutoCAD의 U(되돌리기)도 도면과 가구 목록을 같이 되돌린다.
    /// </summary>
    public static class ProjectStore
    {
        public const string Key = "AICAD_PROJECT";
        private const int Chunk = 250;

        public static Project Load(Database db)
        {
            using (var tr = db.TransactionManager.StartOpenCloseTransaction())
            {
                var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
                if (!nod.Contains(Key)) return null;
                var xr = tr.GetObject(nod.GetAt(Key), OpenMode.ForRead) as Xrecord;
                if (xr == null || xr.Data == null) return null;
                var sb = new StringBuilder();
                foreach (TypedValue tv in xr.Data)
                    if (tv.TypeCode == (short)DxfCode.Text) sb.Append((string)tv.Value);
                tr.Commit();
                return sb.Length == 0 ? null : Project.FromJson(sb.ToString());
            }
        }

        public static void Save(Database db, Transaction tr, Project p)
        {
            string json = p.ToJson(false);
            var values = new List<TypedValue>();
            for (int i = 0; i < json.Length; i += Chunk)
                values.Add(new TypedValue((int)DxfCode.Text, json.Substring(i, System.Math.Min(Chunk, json.Length - i))));
            if (values.Count == 0) values.Add(new TypedValue((int)DxfCode.Text, "{}"));

            var nod = (DBDictionary)tr.GetObject(db.NamedObjectsDictionaryId, OpenMode.ForRead);
            Xrecord xr;
            if (nod.Contains(Key))
            {
                xr = (Xrecord)tr.GetObject(nod.GetAt(Key), OpenMode.ForWrite);
            }
            else
            {
                nod.UpgradeOpen();
                xr = new Xrecord();
                nod.SetAt(Key, xr);
                tr.AddNewlyCreatedDBObject(xr, true);
            }
            xr.Data = new ResultBuffer(values.ToArray());
        }
    }
}
