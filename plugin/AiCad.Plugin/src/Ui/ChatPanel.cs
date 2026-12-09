using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using AiCad.Ai;
using AiCad.Engine;

namespace AiCad.Ui
{
    /// <summary>오토캐드 오른쪽에 붙는 AI 채팅 패널 (WinForms — AutoCAD 2023~2027 공통)</summary>
    public sealed class ChatPanel : UserControl
    {
        private static readonly Color Bg = Color.FromArgb(33, 40, 48);
        private static readonly Color BgInput = Color.FromArgb(44, 52, 62);
        private static readonly Color Fg = Color.FromArgb(230, 233, 237);
        private static readonly Color CUser = Color.FromArgb(120, 190, 255);
        private static readonly Color CTool = Color.FromArgb(150, 158, 168);
        private static readonly Color CError = Color.FromArgb(255, 140, 110);
        private static readonly Color CInfo = Color.FromArgb(140, 220, 160);

        private readonly Label status = new Label();
        private readonly RichTextBox log = new RichTextBox();
        private readonly TextBox input = new TextBox();
        private readonly Button send = new Button();
        private readonly Button undo = new Button();
        private readonly Button stop = new Button();
        private AiSession session;
        private CancellationTokenSource cts;
        private bool busy;

        public ChatPanel()
        {
            Font = new Font("Malgun Gothic", 9f);
            BackColor = Bg;
            ForeColor = Fg;

            var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(2), BackColor = Bg };
            bar.Controls.Add(Btn("설정", (s, e) => OpenSettings()));
            undo.Text = "되돌리기"; Style(undo); undo.Click += (s, e) => DoUndo(); bar.Controls.Add(undo);
            bar.Controls.Add(Btn("재단표", (s, e) => Run("전체 재단표를 보여줘")));
            bar.Controls.Add(Btn("새 대화", (s, e) => NewChat()));

            status.Dock = DockStyle.Fill; status.AutoSize = false; status.Height = 20; status.ForeColor = CTool;
            status.TextAlign = ContentAlignment.MiddleLeft; status.Padding = new Padding(4, 0, 0, 0);

            log.Dock = DockStyle.Fill; log.ReadOnly = true; log.BackColor = Bg; log.ForeColor = Fg; log.BorderStyle = BorderStyle.None;
            log.DetectUrls = true; log.WordWrap = true; log.ScrollBars = RichTextBoxScrollBars.Vertical;

            input.Dock = DockStyle.Fill; input.Multiline = true; input.Height = 64; input.BackColor = BgInput; input.ForeColor = Fg;
            input.BorderStyle = BorderStyle.FixedSingle; input.ScrollBars = ScrollBars.Vertical;
            input.KeyDown += OnInputKey;

            send.Text = "보내기"; Style(send); send.Dock = DockStyle.Fill; send.Click += (s, e) => Run(input.Text);
            stop.Text = "중지"; Style(stop); stop.Dock = DockStyle.Fill; stop.Visible = false; stop.Click += (s, e) => cts?.Cancel();
            var buttons = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = Bg };
            buttons.Controls.Add(send, 0, 0); buttons.Controls.Add(stop, 0, 1);

            var bottom = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, Height = 70, BackColor = Bg };
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            bottom.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 70));
            bottom.Controls.Add(input, 0, 0); bottom.Controls.Add(buttons, 1, 0);

            var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, BackColor = Bg };
            root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 22));
            root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            root.RowStyles.Add(new RowStyle(SizeType.Absolute, 76));
            root.Controls.Add(bar, 0, 0); root.Controls.Add(status, 0, 1); root.Controls.Add(log, 0, 2); root.Controls.Add(bottom, 0, 3);
            Controls.Add(root);
        }

        private Button Btn(string text, EventHandler onClick)
        {
            var b = new Button { Text = text };
            Style(b);
            b.Click += onClick;
            return b;
        }

        private static void Style(Button b)
        {
            b.FlatStyle = FlatStyle.Flat; b.BackColor = BgInput; b.ForeColor = Fg; b.AutoSize = true;
            b.FlatAppearance.BorderColor = Color.FromArgb(70, 80, 92); b.Margin = new Padding(2); b.UseVisualStyleBackColor = false;
        }

        // ---------------- 문서 연결 ----------------
        /// <summary>현재 도면의 세션으로 바꾼다 (도면 탭을 바꾸면 호출됨)</summary>
        public void Bind(AiSession s)
        {
            if (busy) return;
            session = s;
            log.Clear();
            if (s == null) { UpdateStatus(); return; }
            if (s.Transcript.Count == 0)
            {
                int n = s.Tools.Project.Furniture.Count;
                Note("info", n == 0
                    ? "안녕하세요! 가구 도면을 말로 요청해 보세요.\n예: \"벽 사이 2928, 높이 2345, 깊이 375에 3통 여닫이장 그려줘\"\n기존 가구 목록(JSON)이 있으면 AIIMPORT로 불러올 수 있어요."
                    : $"이 도면에 AI 가구 {n}개가 있어요. 무엇을 바꿀까요?");
            }
            else foreach (var kv in s.Transcript) Write(kv.Key, kv.Value);
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            string p = AiSettings.Provider;
            var prov = session?.Assistant.Provider;
            string model = prov?.Model ?? "";
            bool hasKey = AiSettings.HasKey(p);
            status.Text = (p == AiSettings.OpenAI ? "OpenAI" : "Claude") + (model.Length > 0 ? " · " + model : "") +
                          (hasKey ? "" : "  ⚠ API 키 없음 — [설정]") +
                          (session != null ? $"  · 가구 {session.Tools.Project.Furniture.Count}개" : "  · 열린 도면 없음");
            status.ForeColor = hasKey ? CTool : CError;
            undo.Enabled = session != null && session.UndoStack.Count > 0 && !busy;
        }

        // ---------------- 표시 ----------------
        private void Note(string kind, string text)
        {
            session?.Transcript.Add(new System.Collections.Generic.KeyValuePair<string, string>(kind, text));
            Write(kind, text);
        }

        private void Write(string kind, string text)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => Write(kind, text))); return; }
            Color c = kind == "user" ? CUser : kind == "tool" ? CTool : kind == "error" ? CError : kind == "info" ? CInfo : Fg;
            string prefix = kind == "user" ? "나 ▸ " : kind == "assistant" ? "AI ▸ " : "";
            log.SelectionStart = log.TextLength;
            log.SelectionLength = 0;
            log.SelectionColor = c;
            log.SelectionFont = new Font(Font, kind == "user" ? FontStyle.Bold : FontStyle.Regular);
            log.AppendText(prefix + text.Replace("\r\n", "\n") + (kind == "tool" ? "\n" : "\n\n"));
            log.SelectionColor = Fg;
            log.ScrollToCaret();
        }

        // ---------------- 동작 ----------------
        private void OnInputKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)   // Enter = 보내기, Shift+Enter = 줄바꿈
            {
                e.SuppressKeyPress = true;
                Run(input.Text);
            }
        }

        private void SetBusy(bool b)
        {
            busy = b;
            input.Enabled = !b; send.Visible = !b; stop.Visible = b;
            UpdateStatus();
            if (b) status.Text = "생각 중…  (중지하려면 [중지])";
        }

        private async void Run(string text)
        {
            text = (text ?? "").Trim();
            if (busy || text.Length == 0) return;
            if (session == null) { Write("error", "열린 도면이 없습니다. 도면을 연 뒤 다시 시도하세요."); return; }
            if (!AiSettings.HasKey(AiSettings.Provider)) { Write("error", "API 키가 없습니다. [설정]에서 AI와 API 키를 넣어 주세요."); OpenSettings(); return; }

            input.Clear();
            Note("user", text);
            session.RefreshFromDwg();
            string before = session.Tools.Project.ToJson(false);
            session.Assistant.OnEvent = (k, t) => Note(k, t);
            cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                bool changed = await session.Assistant.RunAsync(text, cts.Token);
                if (changed) session.UndoStack.Push(before);
            }
            catch (OperationCanceledException) { Note("error", "중지했습니다."); }
            catch (AiError ex) { Note("error", ex.Message); }
            catch (SpecError ex) { Note("error", ex.Message); }
            catch (Exception ex) { Note("error", "예상하지 못한 오류: " + ex.Message); }
            finally
            {
                if (session.Tools.Project.ToJson(false) != before && (session.UndoStack.Count == 0 || session.UndoStack.Peek() != before))
                    session.UndoStack.Push(before);   // 중간에 오류가 나도 이미 바뀐 도면은 되돌릴 수 있게
                cts.Dispose(); cts = null;
                SetBusy(false);
                input.Focus();
            }
        }

        private void DoUndo()
        {
            if (session == null || busy) return;
            try
            {
                if (session.Undo()) Note("info", "AI의 마지막 변경을 되돌렸습니다.");
                else Note("info", "되돌릴 변경이 없습니다.");
            }
            catch (Exception ex) { Note("error", "되돌리기 실패: " + ex.Message); }
            UpdateStatus();
        }

        private void NewChat()
        {
            if (busy || session == null) return;
            session.Assistant.Reset();
            session.Transcript.Clear();
            Bind(session);
        }

        private void OpenSettings()
        {
            using (var f = new SettingsForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK) session?.RefreshProvider();
            }
            UpdateStatus();
        }
    }
}
