using System;
using System.IO;
using System.Text;
using AiCad.Engine;
using AiCad.Ui;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;
using Autodesk.AutoCAD.Windows;
using AcApp = Autodesk.AutoCAD.ApplicationServices.Core.Application;

[assembly: CommandClass(typeof(AiCad.Commands))]
[assembly: ExtensionApplication(typeof(AiCad.PluginApp))]

namespace AiCad
{
    public sealed class PluginApp : IExtensionApplication
    {
        public void Initialize()
        {
            var dm = AcApp.DocumentManager;
            dm.DocumentActivated += (s, e) => Commands.Panel?.Bind(AiSession.For(e.Document));
            dm.DocumentToBeDestroyed += (s, e) => AiSession.Forget(e.Document);
            var ed = dm.MdiActiveDocument?.Editor;
            ed?.WriteMessage($"\n[MOA CAD] 플러그인 {Commands.Version} 로드됨 — AICHAT: MOA CAD AI 도우미 열기, AIIMPORT: 가구 목록 불러오기, AICUTLIST: 재단표 저장, AIINFO: 정보");
        }

        public void Terminate() { }
    }

    public sealed class Commands
    {
        public static string Version => typeof(Commands).Assembly.GetName().Version.ToString(3);

        private static PaletteSet palette;
        internal static ChatPanel Panel;

        /// <summary>음성 입력 중에는 패널이 키보드 포커스를 놓지 않게 (마우스가 도면으로 가도 글자가 명령줄로 새지 않게)</summary>
        internal static void KeepPanelFocus(bool on)
        {
            try { if (palette != null) palette.KeepFocus = on; } catch (System.Exception) { }
        }

        /// <summary>AI 채팅 패널을 열고 닫는다.</summary>
        [CommandMethod("AICAD", "AICHAT", CommandFlags.Modal)]
        public void AiChat()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (palette == null)
            {
                palette = new PaletteSet(Theme.Brand, new Guid("3B1F6C52-8E0A-4C4B-9D61-2C5E7A9F4D10"))
                {
                    Style = PaletteSetStyles.ShowCloseButton | PaletteSetStyles.ShowAutoHideButton | PaletteSetStyles.ShowPropertiesMenu,
                    MinimumSize = new System.Drawing.Size(340, 480),
                };
                Panel = new ChatPanel();
                palette.Add("채팅", Panel);
                palette.Visible = true;
                palette.Dock = DockSides.Right;
            }
            else
            {
                palette.Visible = !palette.Visible;
            }
            if (palette.Visible)
            {
                try { Panel.Bind(AiSession.For(doc)); }
                catch (System.Exception ex) { doc?.Editor.WriteMessage($"\n[MOA CAD] 패널을 준비하지 못했습니다: {ex.Message}"); }
            }
        }

        /// <summary>가구 목록 JSON(engine/projects/*.json)을 이 도면으로 불러와서 그린다. 이후 AI 채팅으로 이어서 고칠 수 있다.</summary>
        [CommandMethod("AICAD", "AIIMPORT", CommandFlags.Modal)]
        public void AiImport()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var opt = new PromptOpenFileOptions("\n가구 목록 JSON 선택") { Filter = "가구 목록 (*.json)|*.json", DialogCaption = "MOA CAD — 가구 목록 불러오기" };
            var r = ed.GetFileNameForOpen(opt);
            if (r.Status != PromptStatus.OK) return;
            try
            {
                var p = Project.FromJson(File.ReadAllText(r.StringResult, Encoding.UTF8));
                if (p.Furniture.Count == 0) { ed.WriteMessage("\n[MOA CAD] 가구 목록이 비어 있습니다. (도면 JSON이 아니라 engine/projects 의 가구 목록 파일을 고르세요)"); return; }
                var s = AiSession.For(doc);
                var br = p.Build(s.Tools.Rules);
                s.SnapshotForUndo();
                s.Apply(p, br);
                s.Tools.Project = p;
                ed.WriteMessage($"\n[MOA CAD] 가구 {p.Furniture.Count}개를 불러와 그렸습니다. AICHAT으로 AI에게 수정을 요청할 수 있습니다.");
                Panel?.Bind(s);
            }
            catch (SpecError ex) { ed.WriteMessage("\n[MOA CAD] " + ex.Message); }
            catch (System.Exception ex) when (ex is FormatException || ex is IOException) { ed.WriteMessage("\n[MOA CAD] 파일을 읽지 못했습니다: " + ex.Message); }
        }

        /// <summary>현재 도면 가구들의 재단표를 CSV(엑셀)와 MD로 저장한다.</summary>
        [CommandMethod("AICAD", "AICUTLIST", CommandFlags.Modal)]
        public void AiCutlist()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;
            var p = ProjectStore.Load(doc.Database);
            if (p == null || p.Furniture.Count == 0) { ed.WriteMessage("\n[MOA CAD] 이 도면에 AI 가구가 없습니다."); return; }
            string baseName = string.IsNullOrEmpty(p.Name) ? "재단표" : p.Name;
            var opt = new PromptSaveFileOptions("\n재단표 저장 위치") { Filter = "CSV (엑셀) (*.csv)|*.csv", DialogCaption = "MOA CAD — 재단표 저장", InitialFileName = baseName + "_재단표.csv" };
            string dwgDir = Path.GetDirectoryName(doc.Name);
            if (!string.IsNullOrEmpty(dwgDir) && Directory.Exists(dwgDir)) opt.InitialDirectory = dwgDir;
            var r = ed.GetFileNameForSave(opt);
            if (r.Status != PromptStatus.OK) return;
            try
            {
                var br = p.Build(Rules.Load());
                File.WriteAllText(r.StringResult, Parts.ToCsv(br.Parts), new UTF8Encoding(true));
                string md = Path.ChangeExtension(r.StringResult, ".md");
                File.WriteAllText(md, Parts.ToMarkdown(br.Parts, "재단표 — " + baseName), new UTF8Encoding(false));
                ed.WriteMessage($"\n[MOA CAD] 재단표 저장: {r.StringResult}\n  (같은 이름의 .md 파일도 저장했습니다)");
            }
            catch (SpecError ex) { ed.WriteMessage("\n[MOA CAD] " + ex.Message); }
            catch (IOException ex) { ed.WriteMessage("\n[MOA CAD] 저장하지 못했습니다 (파일이 엑셀에서 열려 있나요?): " + ex.Message); }
        }

        /// <summary>엔진이 만든 도면 JSON을 골라서 그린다. 이전에 그린 AI 객체는 지우고 새로 그린다.</summary>
        [CommandMethod("AICAD", "AIDRAW", CommandFlags.Modal)]
        public void AiDraw()
        {
            var doc = AcApp.DocumentManager.MdiActiveDocument;
            if (doc == null) return;
            var ed = doc.Editor;

            var opt = new PromptOpenFileOptions("\n도면 JSON 파일 선택")
            {
                Filter = "MOA CAD 도면 데이터 (*.json)|*.json",
                DialogCaption = "MOA CAD — 도면 JSON 선택",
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
                ed.WriteMessage("\n[MOA CAD] 다시 그릴 파일이 없습니다. 먼저 AIDRAW로 파일을 선택하세요.");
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
                doc.Editor.WriteMessage($"\n[MOA CAD] AI 객체 {n}개를 지웠습니다." + (skipped > 0 ? $" (잠긴 레이어 등으로 {skipped}개는 남김)" : ""));
            }
        }

        [CommandMethod("AICAD", "AIINFO", CommandFlags.Modal)]
        public void AiInfo()
        {
            var ed = AcApp.DocumentManager.MdiActiveDocument?.Editor;
            if (ed == null) return;
            var p = ProjectStore.Load(AcApp.DocumentManager.MdiActiveDocument.Database);
            ed.WriteMessage($"\n[MOA CAD] 플러그인 {Version} / .NET {Environment.Version}" +
                            $"\n  AI: {(AiSettings.Provider == AiSettings.OpenAI ? "OpenAI API" : AiSettings.Provider == AiSettings.ClaudeCode ? "Claude 구독 (claude -p)" : "Claude API")} ({(AiSettings.Ready(AiSettings.Provider) ? "준비됨" : "설정 필요")})" +
                            $"\n  이 도면의 AI 가구: {(p == null ? 0 : p.Furniture.Count)}개" +
                            $"\n  작도 규칙: {(File.Exists(Rules.UserRulesPath) ? Rules.UserRulesPath : "기본값 (DLL 내장)")}" +
                            $"\n  기억: {MemoryText()}" +
                            $"\n  마지막 도면 파일: {Settings.LastJson ?? "(없음)"}");
        }

        private static string MemoryText()
        {
            var m = UserMemory.Load();
            if (m.Notes.Count == 0 && m.Shapes.Count == 0) return "없음";
            var lines = new System.Text.StringBuilder($"규칙 {m.Notes.Count}개, 내 기호 {m.Shapes.Count}개 ({UserMemory.FilePath})");
            for (int i = 0; i < m.Notes.Count; i++) lines.Append($"\n    {i + 1}. {m.Notes[i].Text}");
            foreach (var kv in m.Shapes) lines.Append($"\n    기호: {kv.Value.Label}");
            return lines.ToString();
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
                ed.WriteMessage($"\n[MOA CAD] 파일을 읽지 못했습니다: {ex.Message}");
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
                ed.WriteMessage($"\n[MOA CAD] 그리는 중 오류가 나서 아무것도 바꾸지 않았습니다: {ex.ErrorStatus} {ex.Message}");
                return;
            }

            Settings.LastJson = path;
            ed.WriteMessage($"\n[MOA CAD] '{data.Name}' 그리기 완료 — 새로 그림 {res.Created}개, 이전 AI 객체 지움 {res.Erased}개");
            if (res.Skipped > 0) ed.WriteMessage($"\n  ⚠ 잠긴 레이어 등으로 이전 객체 {res.Skipped}개를 지우지 못했습니다");
            foreach (var w in res.Warnings) ed.WriteMessage($"\n  ⚠ {w}");
            ed.WriteMessage("\n  되돌리려면 U (또는 Ctrl+Z) 한 번.");
            doc.SendStringToExecute("._ZOOM _E ", true, false, false);
        }
    }
}
