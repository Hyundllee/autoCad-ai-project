using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Threading;
using System.Windows.Forms;
using AiCad.Ai;
using AiCad.Engine;

namespace AiCad.Ui
{
    /// <summary>오토캐드 오른쪽에 붙는 MOA CAD AI 도우미 패널 (WinForms — AutoCAD 2023~2027 공통)</summary>
    public sealed class ChatPanel : UserControl
    {
        private readonly Label title = new Label();
        private readonly StatusLine status = new StatusLine();
        private readonly Label usage = new Label();
        private readonly PillButton mic = new PillButton("🎤 말하기");
        private readonly ToolTip tips = new ToolTip();
        private readonly PillButton settingsBtn = new PillButton("⚙ 설정");
        private readonly PillButton undoBtn = new PillButton("↶ 되돌리기");
        private readonly PillButton cutlistBtn = new PillButton("▦ 재단표");
        private readonly PillButton newBtn = new PillButton("＋ 새 대화");
        private readonly ChatView chat = new ChatView();
        private readonly FlowLayoutPanel quick = new FlowLayoutPanel();
        private readonly InputBox input = new InputBox("요청을 입력하세요…");
        private readonly PillButton send = new PillButton("보내기 ➤", true);
        private readonly PillButton stop = new PillButton("■ 중지");
        private readonly Label hint = new Label();
        private readonly System.Windows.Forms.Timer typingTimer = new System.Windows.Forms.Timer { Interval = 400 };

        private AiSession session;
        private CancellationTokenSource cts;
        private Bubble typing;
        private int typingDots;
        private bool busy;

        private static readonly KeyValuePair<string, string>[] Examples =
        {
            new KeyValuePair<string, string>("여닫이장 새로 그리기", "벽 사이 2928, 높이 2345, 깊이 375에 3통 여닫이장 그려줘"),
            new KeyValuePair<string, string>("붙박이장 새로 그리기", "벽 사이 1840, 높이 2340, 깊이 580에 2통 4도어 붙박이장 그려줘. 오른쪽 통 아래에 서랍 넣어줘"),
            new KeyValuePair<string, string>("선반 개수 바꾸기", "가구2 이동선반을 장마다 4개로 바꿔줘"),
            new KeyValuePair<string, string>("지금 가구 설명", "지금 도면에 있는 가구들을 간단히 설명해줘"),
        };

        private static readonly KeyValuePair<string, string>[] Quick =
        {
            new KeyValuePair<string, string>("가구 목록", "지금 도면의 가구 목록과 주요 치수를 알려줘"),
            new KeyValuePair<string, string>("선택한 가구 수정", "도면에서 선택한 가구를 "),
            new KeyValuePair<string, string>("깊이 입력", "가구1 몸통 깊이는 "),
        };

        public ChatPanel()
        {
            Font = Theme.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            DoubleBuffered = true;

            // ---------- 위: 제목 · 상태 · 버튼 ----------
            var header = new Panel { Dock = DockStyle.Top, Height = 126, BackColor = Theme.Bg, Padding = new Padding(12, 10, 12, 6) };
            title.Text = Theme.Brand; title.Font = Theme.Title; title.ForeColor = Theme.Text; title.AutoSize = true; title.Location = new Point(12, 10);
            settingsBtn.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            settingsBtn.Click += (s, e) => OpenSettings();
            status.Location = new Point(12, 38); status.Height = 20;
            // 남은 사용량 (구독 한도 / 콘솔 링크) — 누르면 사용량 페이지
            usage.Location = new Point(26, 60); usage.Height = 18; usage.AutoSize = false; usage.AutoEllipsis = true;
            usage.Font = Theme.Small; usage.ForeColor = Theme.AccentHover; usage.BackColor = Theme.Bg; usage.Cursor = Cursors.Hand;
            usage.Click += (s, e) => OpenUsagePage();
            tips.SetToolTip(usage, "눌러서 사용량 페이지 열기");
            var actions = new FlowLayoutPanel { Location = new Point(12, 86), Height = 34, BackColor = Theme.Bg, WrapContents = false };
            undoBtn.Click += (s, e) => DoUndo();
            cutlistBtn.Click += (s, e) => ShowCutlist();
            newBtn.Click += (s, e) => NewChat();
            actions.Controls.AddRange(new Control[] { undoBtn, cutlistBtn, newBtn });
            header.Controls.AddRange(new Control[] { title, settingsBtn, status, usage, actions });
            header.Resize += (s, e) =>
            {
                settingsBtn.Location = new Point(header.Width - settingsBtn.Width - 12, 8);
                status.Width = header.Width - 24;
                usage.Width = header.Width - 38;
                actions.Width = header.Width - 24;
            };
            var line = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = Theme.Border };

            // ---------- 아래: 빠른 요청 · 입력창 ----------
            var footer = new Panel { Dock = DockStyle.Bottom, Height = 150, BackColor = Theme.Bg, Padding = new Padding(10, 6, 10, 6) };
            quick.Dock = DockStyle.Top; quick.Height = 34; quick.BackColor = Theme.Bg; quick.WrapContents = false; quick.AutoScroll = false;
            foreach (var q in Quick)
            {
                var b = new PillButton(q.Key);
                string prompt = q.Value;
                b.Click += (s, e) => Prefill(prompt);
                quick.Controls.Add(b);
            }
            input.Dock = DockStyle.Fill;
            input.Box.KeyDown += OnInputKey;
            var sendRow = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.Bg };
            hint.Text = "Enter 보내기 · Shift+Enter 줄바꿈"; hint.Font = Theme.Small; hint.ForeColor = Theme.Muted;
            hint.AutoSize = true; hint.Location = new Point(mic.Width + 8, 9);
            mic.Location = new Point(0, 4);
            mic.Click += (s, e) => StartVoice();
            tips.SetToolTip(mic, "Windows 음성 입력(Win+H)으로 말하면 입력창에 글자가 들어가요");
            send.Anchor = stop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            send.Click += (s, e) => Run(input.Box.Text);
            stop.Click += (s, e) => cts?.Cancel();
            stop.Visible = false;
            sendRow.Controls.AddRange(new Control[] { mic, hint, send, stop });
            sendRow.Resize += (s, e) =>
            {
                send.Location = new Point(sendRow.Width - send.Width, 4);
                stop.Location = new Point(sendRow.Width - stop.Width, 4);
            };
            var gap = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Theme.Bg };
            footer.Controls.Add(input); footer.Controls.Add(gap); footer.Controls.Add(quick); footer.Controls.Add(sendRow);
            var line2 = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = Theme.Border };

            chat.Dock = DockStyle.Fill;
            Controls.Add(chat); Controls.Add(line); Controls.Add(header); Controls.Add(line2); Controls.Add(footer);

            typingTimer.Tick += (s, e) =>
            {
                if (typing == null) return;
                typingDots = (typingDots + 1) % 4;
                typing.SetBody("생각 중" + new string('·', typingDots + 1));
            };
        }

        // ---------------- 문서 연결 ----------------
        /// <summary>현재 도면의 세션으로 바꾼다 (도면 탭을 바꾸면 호출됨)</summary>
        public void Bind(AiSession s)
        {
            if (busy) return;
            session = s;
            chat.ClearAll();
            if (s == null) { UpdateStatus(); return; }
            if (s.Transcript.Count == 0) ShowWelcome();
            else foreach (var kv in s.Transcript) chat.Add(new Bubble(kv.Key, kv.Value));
            UpdateStatus();
        }

        private void ShowWelcome()
        {
            int n = session?.Tools.Project.Furniture.Count ?? 0;
            string text = n == 0
                ? "가구 도면을 말로 요청해 보세요. 치수 계산과 작도 규칙은 도우미가 알아서 맞춰요.\n아래 예시를 누르면 입력창에 채워져요. 기존 가구 목록 파일은 명령줄의 AIIMPORT로 불러올 수 있어요."
                : $"이 도면에 AI 가구 {n}개가 있어요. 무엇을 바꿀까요? 도면에서 가구를 선택한 뒤 \"이거\"라고 말해도 돼요.";
            chat.Add(new WelcomeCard("안녕하세요! " + Theme.Brand + "예요.", text, Examples, Prefill));
        }

        private void UpdateStatus()
        {
            string p = AiSettings.Provider;
            bool ready = AiSettings.Ready(p);
            string model = session?.Assistant.Provider?.Model ?? "";
            string ai = (p == AiSettings.OpenAI ? "OpenAI" : p == AiSettings.ClaudeCode ? "Claude 구독" : "Claude") + (model.Length > 0 ? " · " + model : "");
            if (!ready) status.Set(Theme.Warn, ai + (p == AiSettings.ClaudeCode ? " · Claude Code를 찾을 수 없음 — [⚙ 설정] 확인" : " · API 키 없음 — [⚙ 설정]에서 입력"));
            else if (session == null) status.Set(Theme.Muted, ai + " · 열린 도면 없음");
            else if (busy) status.Set(Theme.Accent, ai + " · 작업 중…");
            else status.Set(Theme.Ok, $"{ai} · 가구 {session.Tools.Project.Furniture.Count}개" + CostText());
            UpdateUsage();
            undoBtn.Enabled = session != null && session.UndoStack.Count > 0 && !busy;
            cutlistBtn.Enabled = newBtn.Enabled = session != null && !busy;
        }

        // ---------------- 남은 사용량 ----------------
        private void UpdateUsage()
        {
            string p = AiSettings.Provider;
            if (p == AiSettings.ClaudeCode)
            {
                var li = (session?.Assistant.Provider as ClaudeCodeProvider)?.LastLimit;
                usage.Text = "📊 " + (li != null ? li.Text() : "구독 남은 사용량 — 눌러서 claude.ai에서 확인") + " ›";
                usage.ForeColor = li != null && (li.Status ?? "").Contains("warning") ? Theme.Warn
                                : li != null && li.Status == "rejected" ? Theme.ErrorText : Theme.AccentHover;
            }
            else
            {
                usage.Text = p == AiSettings.OpenAI ? "📊 OpenAI 잔액·사용량 — 눌러서 확인 ›" : "📊 API 크레딧 잔액 — 눌러서 Anthropic 콘솔에서 확인 ›";
                usage.ForeColor = Theme.AccentHover;
            }
        }

        private static void OpenUsagePage()
        {
            string p = AiSettings.Provider;
            string url = p == AiSettings.ClaudeCode ? "https://claude.ai/settings/usage"
                       : p == AiSettings.OpenAI ? "https://platform.openai.com/usage"
                       : "https://console.anthropic.com/settings/billing";
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        // ---------------- 말로 입력 ----------------
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        /// <summary>입력창에 커서를 두고 Windows 음성 입력(Win+H)을 켠다. 말한 내용이 입력창에 글자로 들어온다.</summary>
        private void StartVoice()
        {
            input.Box.Focus();
            input.Box.SelectionStart = input.Box.TextLength;
            var t = new System.Windows.Forms.Timer { Interval = 150 };
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                const byte VK_LWIN = 0x5B, VK_H = 0x48; const uint UP = 0x0002;
                try
                {
                    keybd_event(VK_LWIN, 0, 0, UIntPtr.Zero);
                    keybd_event(VK_H, 0, 0, UIntPtr.Zero);
                    keybd_event(VK_H, 0, UP, UIntPtr.Zero);
                    keybd_event(VK_LWIN, 0, UP, UIntPtr.Zero);
                }
                catch (Exception) { Note("error", "음성 입력을 켜지 못했어요. 입력창을 누른 뒤 키보드에서 Windows 키 + H를 눌러 보세요."); }
            };
            t.Start();
            if (Settings.Get("voice_hint_shown") != "1")
            {
                Settings.Set("voice_hint_shown", "1");
                Note("info", "🎤 말하면 입력창에 글자가 들어가요. 다 말한 뒤 Enter를 누르세요.\n처음이면 Windows 설정 > 시간 및 언어 > 음성에서 한국어 음성 인식을 켜야 할 수 있어요.");
            }
        }

        /// <summary>상태 줄 비용: 이번 요청 · 이 도면 누적 (Claude만 원 단위, 그 외는 토큰 수)</summary>
        private string CostText()
        {
            var a = session?.Assistant;
            if (a == null || a.TotalUsage.Calls == 0) return "";
            if (a.Provider is ClaudeCodeProvider) return "";   // 구독은 아래 줄에 남은 한도로 표시
            string last = Pricing.Text(Pricing.Krw(a.Provider, a.LastUsage));
            string total = Pricing.Text(Pricing.Krw(a.Provider, a.TotalUsage));
            if (last == null) return $" · 이번 {a.LastUsage.Input + a.LastUsage.CacheRead + a.LastUsage.Output:#,##0} 토큰";
            return $" · 이번 {last} · 누적 {total}";
        }

        // ---------------- 표시 ----------------
        private void Note(string kind, string text)
        {
            if (InvokeRequired) { BeginInvoke((Action)(() => Note(kind, text))); return; }
            session?.Transcript.Add(new KeyValuePair<string, string>(kind, text));
            var b = new Bubble(kind, text);
            if (typing != null)
            {
                chat.RemoveItem(typing);
                chat.Add(b);
                typing = new Bubble("typing", "생각 중·");
                chat.Add(typing);
            }
            else chat.Add(b);
        }

        private void Prefill(string text)
        {
            input.Box.Text = text;
            input.Box.Focus();
            input.Box.SelectionStart = input.Box.TextLength;
        }

        // ---------------- 동작 ----------------
        private void OnInputKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter && !e.Shift)   // Enter = 보내기, Shift+Enter = 줄바꿈
            {
                e.SuppressKeyPress = true;
                Run(input.Box.Text);
            }
        }

        private void SetBusy(bool b)
        {
            busy = b;
            input.Box.ReadOnly = b;
            send.Visible = !b; stop.Visible = b;
            if (b)
            {
                typing = new Bubble("typing", "생각 중·");
                chat.Add(typing);
                typingTimer.Start();
            }
            else
            {
                typingTimer.Stop();
                if (typing != null) { chat.RemoveItem(typing); typing = null; chat.ScrollToEnd(); }
            }
            UpdateStatus();
        }

        private async void Run(string text)
        {
            text = (text ?? "").Trim();
            if (busy || text.Length == 0) return;
            if (session == null) { chat.Add(new Bubble("error", "열린 도면이 없습니다. 도면을 연 뒤 다시 시도하세요.")); return; }
            if (!AiSettings.Ready(AiSettings.Provider))
            {
                chat.Add(new Bubble("error", AiSettings.Provider == AiSettings.ClaudeCode
                    ? "Claude Code(claude)를 찾지 못했습니다. Claude Code를 설치·로그인하거나 [⚙ 설정]에서 실행 파일 위치를 넣어 주세요."
                    : "API 키가 없습니다. [⚙ 설정]에서 사용할 AI와 API 키를 넣어 주세요."));
                OpenSettings();
                return;
            }

            input.Box.Clear();
            if (session.Transcript.Count == 0) chat.ClearAll();   // 첫 질문이면 환영 카드 치우기
            Note("user", text);
            session.RefreshFromDwg();
            string before = session.Tools.Project.ToJson(false);
            session.Assistant.OnEvent = (k, t) => Note(k, t);
            cts = new CancellationTokenSource();
            SetBusy(true);
            try
            {
                await session.Assistant.RunAsync(text, cts.Token);
            }
            catch (OperationCanceledException) { Note("info", "중지했습니다."); }
            catch (AiError ex) { Note("error", ex.Message); }
            catch (SpecError ex) { Note("error", ex.Message); }
            catch (Exception ex) { Note("error", "예상하지 못한 오류: " + ex.Message); }
            finally
            {
                // 요청 하나로 바뀐 내용은 [되돌리기] 한 번으로 취소 (중간에 오류가 나도 이미 바뀐 부분 포함)
                if (session.Tools.Project.ToJson(false) != before) session.UndoStack.Push(before);
                cts.Dispose(); cts = null;
                SetBusy(false);
                input.Box.Focus();
                // 요청이 끝난 뒤 할 일 (새 도면 열기 등) — 열리면 도우미가 새 도면으로 넘어간다
                var after = session.Tools.AfterRun;
                session.Tools.AfterRun = null;
                if (after != null)
                {
                    try { after(); }
                    catch (Exception ex) { Note("error", "새 도면을 열지 못했습니다: " + ex.Message); }
                }
            }
        }

        private void DoUndo()
        {
            if (session == null || busy) return;
            try
            {
                Note("info", session.Undo() ? "↶ 마지막 변경을 되돌렸어요." : "되돌릴 변경이 없어요.");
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

        private void ShowCutlist()
        {
            if (session == null || busy) return;
            session.RefreshFromDwg();
            if (session.Tools.Project.Furniture.Count == 0) { Note("info", "아직 도면에 AI 가구가 없어요."); return; }
            try
            {
                var br = session.Tools.Project.Build(session.Tools.Rules);
                using (var f = new CutlistForm(br.Parts, session.Tools.Project.Name, session.Doc.Name))
                    f.ShowDialog(this);
            }
            catch (SpecError ex) { Note("error", ex.Message); }
        }

        private void OpenSettings()
        {
            using (var f = new SettingsForm())
            {
                if (f.ShowDialog(this) == DialogResult.OK) session?.RefreshProvider();
            }
            UpdateStatus();
        }

        /// <summary>상태 줄: 색 점 + 글</summary>
        private sealed class StatusLine : Control
        {
            private Color dot = Theme.Muted;

            public StatusLine()
            {
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Bg; ForeColor = Theme.Muted; Font = Theme.Small;
            }

            public void Set(Color c, string text) { dot = c; Text = text; Invalidate(); }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var b = new SolidBrush(dot)) e.Graphics.FillEllipse(b, 0, Height / 2 - 4, 8, 8);
                TextRenderer.DrawText(e.Graphics, Text, Font, new Rectangle(14, 0, Width - 14, Height), ForeColor,
                                      TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }
        }
    }
}
