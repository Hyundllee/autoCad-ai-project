using System;
using System.IO;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: CommandClass(typeof(AiCad.Commands))]
[assembly: ExtensionApplication(typeof(AiCad.PluginApp))]

namespace AiCad
{
    public sealed class PluginApp : IExtensionApplication
    {
        public void Initialize()
        {
            var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
            ed?.WriteMessage($"\n[AI CAD] 플러그인 {Commands.Version} 로드됨 — AIDRAW: 도면 그리기, AIREDRAW: 다시 그리기, AICLEAR: 지우기, AIINFO: 정보");
        }

        public void Terminate() { }
    }

    public sealed class Commands
    {
        public static string Version => typeof(Commands).Assembly.GetName().Version.ToString(3);

        /// <summary>엔진이 만든 도면 JSON을 골라서 그린다. 이전에 그린 AI 객체는 지우고 새로 그린다.</summary>
        [CommandMethod("AICAD", "AIDRAW", CommandFlags.Modal)]
        public void AiDraw()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var opt = new PromptOpenFileOptions("\n도면 JSON 파일 선택")
            {
                Filter = "AI CAD 도면 (*.json)|*.json",
                DialogCaption = "AI CAD — 도면 JSON 선택",
            };
            string last = Settings.LastJson;
            if (!string.IsNullOrEmpty(last) && File.Exists(last))
            {
                opt.InitialDirectory = Path.GetDirectoryName(last);
                opt.InitialFileName = Path.GetFileName(last);
            }
            var r = ed.GetFileNameForOpen(opt);
            if (r.Status != PromptStatus.OK) return;
            DrawFile(r.StringResult);
        }

        /// <summary>마지막으로 그린 JSON 파일을 다시 읽어서 그린다 (엔진을 다시 실행한 뒤 사용).</summary>
        [CommandMethod("AICAD", "AIREDRAW", CommandFlags.Modal)]
        public void AiRedraw()
        {
            var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
            if (ed == null) return;
            string last = Settings.LastJson;
            if (string.IsNullOrEmpty(last) || !File.Exists(last))
            {
                ed.WriteMessage("\n[AI CAD] 다시 그릴 파일이 없습니다. 먼저 AIDRAW로 파일을 선택하세요.");
                return;
            }
            DrawFile(last);
        }

        /// <summary>이 플러그인이 그린 객체만 지운다. 사용자가 그린 객체는 남는다.</summary>
        [CommandMethod("AICAD", "AICLEAR", CommandFlags.Modal)]
        public void AiClear()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            using (doc.LockDocument())
            using (var tr = doc.Database.TransactionManager.StartTransaction())
            {
                int n = new Drawer(doc.Database, tr).EraseManaged(out int skipped);
                tr.Commit();
                doc.Editor.WriteMessage($"\n[AI CAD] AI 객체 {n}개를 지웠습니다." + (skipped > 0 ? $" (잠긴 레이어 등으로 {skipped}개는 남김)" : ""));
            }
        }

        [CommandMethod("AICAD", "AIINFO", CommandFlags.Modal)]
        public void AiInfo()
        {
            var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
            if (ed == null) return;
            ed.WriteMessage($"\n[AI CAD] 플러그인 {Version} / .NET {Environment.Version}" +
                            $"\n  마지막 도면 파일: {Settings.LastJson ?? "(없음)"}");
        }

        private static void DrawFile(string path)
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            var ed = doc.Editor;
            DrawingData data;
            try
            {
                data = DrawingData.Load(path);
            }
            catch (System.Exception ex) when (ex is FormatException || ex is IOException || ex is UnauthorizedAccessException)
            {
                ed.WriteMessage($"\n[AI CAD] 파일을 읽지 못했습니다: {ex.Message}");
                return;
            }

            DrawResult res;
            try
            {
                using (doc.LockDocument())
                using (var tr = doc.Database.TransactionManager.StartTransaction())
                {
                    res = new Drawer(doc.Database, tr).Draw(data);
                    tr.Commit();
                }
            }
            catch (Autodesk.AutoCAD.Runtime.Exception ex)
            {
                // 트랜잭션이 커밋되지 않았으므로 도면은 그리기 전 상태 그대로다
                ed.WriteMessage($"\n[AI CAD] 그리는 중 오류가 나서 아무것도 바꾸지 않았습니다: {ex.ErrorStatus} {ex.Message}");
                return;
            }

            Settings.LastJson = path;
            ed.WriteMessage($"\n[AI CAD] '{data.Name}' 그리기 완료 — 새로 그림 {res.Created}개, 이전 AI 객체 지움 {res.Erased}개");
            if (res.Skipped > 0) ed.WriteMessage($"\n  ⚠ 잠긴 레이어 등으로 이전 객체 {res.Skipped}개를 지우지 못했습니다");
            foreach (var w in res.Warnings) ed.WriteMessage($"\n  ⚠ {w}");
            ed.WriteMessage("\n  되돌리려면 U (또는 Ctrl+Z) 한 번.");
            doc.SendStringToExecute("._ZOOM _E ", true, false, false);
        }
    }
}
