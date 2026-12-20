using System;
using System.Globalization;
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
        private readonly PillButton ear = new PillButton("👂 동구리");
        private readonly Label pin = new Label();
        private readonly VoiceListener voice = new VoiceListener();
        /// <summary>🎤 말하기: 한 문장만 듣는 음성 인식 (동구리가 꺼져 있을 때)</summary>
        private readonly VoiceListener dictation = new VoiceListener();
        /// <summary>동구리가 켜져 있을 때 🎤를 누르면: 이 시각까지 들은 말은 부르는 말 없이 입력창으로</summary>
        private DateTime dictateUntil = DateTime.MinValue;
        private bool voiceErrorShown;
        private readonly System.Windows.Forms.Timer autoSend = new System.Windows.Forms.Timer { Interval = 1300 };
        private string pinText, autoText;
        private DateTime waitRequestUntil = DateTime.MinValue;
        private bool voiceReadyShown;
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
            new KeyValuePair<string, string>("주방 하부장 그리기", "벽 사이 3035, 천장 2300에 주방 하부장 그려줘. 걸레받이 150, 몸통 740, 상판 12T, 양쪽 휠라 20, 왼쪽부터 w.445 2단 서랍장, w.1000 싱크볼장, w.600 식기세척기, w.200 양념장, w.750 2단 서랍장"),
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
            footer = new Panel { Dock = DockStyle.Bottom, Height = FooterBase, BackColor = Theme.Bg, Padding = new Padding(10, 6, 10, 6) };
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
            input.Box.TextChanged += (s, e) => FitFooter();
            var sendRow = new Panel { Dock = DockStyle.Bottom, Height = 34, BackColor = Theme.Bg };
            hint.Text = "Enter 보내기 · Shift+Enter 줄바꿈"; hint.Font = Theme.Small; hint.ForeColor = Theme.Muted;
            hint.AutoSize = true;
            mic.Location = new Point(0, 4);
            ear.Location = new Point(mic.Width + 6, 4);
            hint.Location = new Point(ear.Right + 8, 9);
            ear.Click += (s, e) => ToggleListen();
            tips.SetToolTip(ear, "켜 두면 '" + WakeWordText + "'라고 부를 때 마우스가 가리키는 곳을 알아듣고 말한 요청을 보내요");
            pin.Dock = DockStyle.Top; pin.Height = 24; pin.Visible = false; pin.AutoEllipsis = true;
            pin.Font = Theme.Small; pin.ForeColor = Theme.Text; pin.BackColor = Color.FromArgb(34, 56, 92); pin.Padding = new Padding(8, 4, 8, 0);
            pin.Cursor = Cursors.Hand;
            pin.Click += (s, e) => ClearPin();
            tips.SetToolTip(pin, "누르면 지워요");
            pin.VisibleChanged += (s, e) => FitFooter();
            autoSend.Tick += (s, e) => { autoSend.Stop(); if (!busy && autoText != null && input.Box.Text.Trim() == autoText) Run(autoText); autoText = null; };
            voice.OnLine = (k, t) => { if (IsHandleCreated) BeginInvoke((Action)(() => OnVoice(k, t))); };
            voice.OnExit = code => { if (IsHandleCreated) BeginInvoke((Action)(() => OnListenExit(code))); };
            dictation.OnLine = (k, t) => { if (IsHandleCreated) BeginInvoke((Action)(() => OnDictation(k, t))); };
            dictation.OnExit = code => { if (IsHandleCreated) BeginInvoke((Action)(() => SetMic(false))); };
            mic.Click += (s, e) => StartVoice();
            tips.SetToolTip(mic, "누르고 말하면 입력창에 글자가 들어가요 (보내기는 Enter)");
            send.Anchor = stop.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            send.Click += (s, e) => Run(input.Box.Text);
            stop.Click += (s, e) => cts?.Cancel();
            stop.Visible = false;
            sendRow.Controls.AddRange(new Control[] { mic, ear, hint, send, stop });
            sendRow.Resize += (s, e) =>
            {
                send.Location = new Point(sendRow.Width - send.Width, 4);
                stop.Location = new Point(sendRow.Width - stop.Width, 4);
            };
            var gap = new Panel { Dock = DockStyle.Top, Height = 4, BackColor = Theme.Bg };
            footer.Controls.Add(input); footer.Controls.Add(gap); footer.Controls.Add(pin); footer.Controls.Add(quick); footer.Controls.Add(sendRow);
            // 대화 목록과 입력칸 사이 손잡이: 마우스로 위아래로 끌어 입력칸 높이를 바꾼다 (다음에도 그 높이)
            var line2 = new Panel { Dock = DockStyle.Bottom, Height = 7, BackColor = Theme.Bg, Cursor = Cursors.SizeNS };
            tips.SetToolTip(line2, "위아래로 끌어서 입력칸 높이 조절 (두 번 누르면 원래대로)");
            line2.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border)) e.Graphics.DrawLine(pen, 0, 3, line2.Width, 3);
                using (var b = new SolidBrush(Theme.Muted))
                    for (int k = -2; k <= 2; k++) e.Graphics.FillEllipse(b, line2.Width / 2 + k * 7 - 2, 1, 4, 4);
            };
            int dragY = 0, dragH = 0; bool dragging = false;
            line2.MouseDown += (s, e) => { if (e.Button != MouseButtons.Left) return; dragging = true; dragY = Cursor.Position.Y; dragH = footer.Height; line2.Capture = true; };
            line2.MouseMove += (s, e) =>
            {
                if (!dragging) return;
                int maxH = Math.Max(FooterBase, (int)(Height * 0.75));
                userFooter = Math.Max(FooterBase, Math.Min(maxH, dragH - (Cursor.Position.Y - dragY) - (pin.Visible ? pin.Height : 0)));
                FitFooter();
            };
            line2.MouseUp += (s, e) => { if (!dragging) return; dragging = false; line2.Capture = false; Settings.Set("footer_h", userFooter.ToString(CultureInfo.InvariantCulture)); };
            line2.DoubleClick += (s, e) => { userFooter = FooterBase; Settings.Set("footer_h", ""); FitFooter(); };
            if (int.TryParse(Settings.Get("footer_h"), NumberStyles.Integer, CultureInfo.InvariantCulture, out int savedH) && savedH >= FooterBase) userFooter = savedH;

            chat.Dock = DockStyle.Fill;
            Controls.Add(chat); Controls.Add(line); Controls.Add(header); Controls.Add(line2); Controls.Add(footer);
            FitFooter();   // 저장해 둔 입력칸 높이
            releaseFocus.Tick += (s, e) => { releaseFocus.Stop(); Commands.KeepPanelFocus(false); };
            input.Box.TextChanged += (s, e) => { if (releaseFocus.Enabled) { releaseFocus.Stop(); releaseFocus.Start(); } };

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

        // ---------------- 항상 듣기: "동구리, 여기 …" ----------------
        private static string WakeWordText
        {
            get { string w = Settings.Get("wake_word"); return string.IsNullOrWhiteSpace(w) ? WakeWord.Default : w.Trim(); }
        }

        private void ToggleListen() => SetListening(!voice.Running);

        private void SetListening(bool on)
        {
            if (on)
            {
                voiceErrorShown = false;
                dictation.Stop(); SetMic(false);
                try { voice.Start(VoiceLang); }
                catch (Exception ex) { Note("error", VoiceListener.Explain(ex.Message)); on = false; }
            }
            else voice.Stop();
            ear.Text = on ? "👂 듣는 중" : "👂 " + WakeWordText;
            ear.Primary = on;
            ear.Invalidate();
            if (!on) waitRequestUntil = DateTime.MinValue;
        }

        private void OnVoice(string kind, string text)
        {
            switch (kind)
            {
                case "READY":
                    // 음성 인식이 다시 되면 (언어 팩·온라인 음성 인식을 켠 뒤) 🎤도 다시 플러그인이 직접 듣게
                    if (Settings.Get("voice_engine") == "typing") Settings.Set("voice_engine", "");
                    if (!voiceReadyShown)
                    {
                        voiceReadyShown = true;
                        Note("info", $"👂 듣고 있어요. 마우스를 바꿀 곳에 올리고 \"{WakeWordText}, 여기 선반 하나 더 넣어줘\"처럼 말해 보세요.\n끄려면 [👂 듣는 중]을 한 번 더 누르세요.");
                    }
                    return;
                case "ERR":
                    if (!voiceErrorShown)
                    {
                        voiceErrorShown = true;
                        bool missing = VoiceListener.IsMissingEngine(text);
                        Note(missing ? "info" : "error", VoiceListener.Explain(text) + (missing ? "\n그동안은 [🎤 말하기]를 누르면 Windows 음성 입력으로 받아 적어요." : ""));
                        if (missing) Settings.Set("voice_engine", "typing");
                    }
                    SetListening(false);
                    return;
                case "STATUS":
                    // 시간 초과·못 알아들음은 조용히 계속 듣는다. 네트워크·마이크 문제는 상태 줄에 보여 준다 (3번 연속이면 ERR로 옴)
                    if (text != "TimeoutExceeded" && text != "NoMatch" && text != "UserCanceled" && text != "PauseLimitExceeded")
                        status.Set(Theme.Warn, "👂 음성 인식: " + StatusText(text));
                    return;
                case "TEXT":
                    break;
                default:
                    return;   // INFO 등은 기록(voice.log)에만
            }
            string request;
            if (DateTime.Now < dictateUntil)              // 🎤를 눌렀을 때: 부르는 말 없이 입력창에 넣기만
            {
                dictateUntil = DateTime.MinValue;
                SetMic(false);
                InsertDictated(text);
                return;
            }
            if (DateTime.Now < waitRequestUntil)          // 방금 "동구리"만 부르고 이어서 말한 요청
            {
                waitRequestUntil = DateTime.MinValue;
                if (!WakeWord.Match(text, WakeWordText, out request)) request = text;
            }
            else if (WakeWord.Match(text, WakeWordText, out request))
            {
                PinHere();
                if (request.Length == 0)
                {
                    waitRequestUntil = DateTime.Now.AddSeconds(8);
                    status.Set(Theme.Accent, "👂 네, 말씀하세요…");
                    return;
                }
            }
            else return;   // 부르는 말 없이 한 말은 무시
            if (string.IsNullOrWhiteSpace(request)) return;
            if (busy) { Note("info", "지금 작업 중이에요. 끝난 뒤에 다시 말해 주세요."); return; }
            input.Box.Text = request;
            input.Box.SelectionStart = request.Length;
            autoText = request;
            autoSend.Stop(); autoSend.Start();   // 잠깐 보여 주고 보낸다 (그 사이 고치면 안 보냄)
        }

        private static string VoiceLang
        {
            get { string l = Settings.Get("voice_lang"); return string.IsNullOrWhiteSpace(l) ? "ko-KR" : l.Trim(); }
        }

        private static string StatusText(string st)
        {
            switch (st)
            {
                case "NetworkFailure": return "인터넷 연결이 안 돼요";
                case "MicrophoneUnavailable": return "마이크를 찾지 못했어요";
                case "AudioQualityFailure": return "소리가 작거나 시끄러워요";
                default: return st;
            }
        }

        /// <summary>항상 듣기가 끝났을 때: 오류 줄 없이 끝났으면 이유를 알려 준다</summary>
        private void OnListenExit(int code)
        {
            if (!voice.Running && ear.Primary)
            {
                if (code != 0 && !voiceErrorShown)
                {
                    voiceErrorShown = true;
                    Note("error", $"음성 인식이 멈췄어요 (코드 {code}). [👂]을 다시 눌러 보고, 계속 안 되면 이 파일 내용을 보내 주세요:\n{VoiceListener.LogPath}");
                }
                SetListening(false);
            }
        }

        private void SetMic(bool on)
        {
            mic.Text = on ? "🎙 말하세요…" : "🎤 말하기";
            mic.Primary = on;
            mic.Invalidate();
        }

        /// <summary>🎤로 들은 말을 입력창 끝에 넣는다 (보내지는 않음)</summary>
        private void InsertDictated(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            string cur = input.Box.Text;
            input.Box.Text = cur.Length == 0 || cur.EndsWith(" ") ? cur + text.Trim() : cur + " " + text.Trim();
            input.Box.SelectionStart = input.Box.TextLength;
            input.Box.Focus();
            status.Set(Theme.Accent, "🎤 받아 적었어요 · Enter로 보내기");
        }

        private void OnDictation(string kind, string text)
        {
            switch (kind)
            {
                case "TEXT":
                    SetMic(false);
                    InsertDictated(text);
                    return;
                case "STATUS":
                    if (text == "TimeoutExceeded" || text == "NoMatch") { SetMic(false); status.Set(Theme.Muted, "🎤 못 알아들었어요. 다시 눌러서 말해 주세요"); }
                    return;
                case "ERR":
                    SetMic(false);
                    // 오류 대신 Windows 음성 입력으로 조용히 넘어간다 (언어 팩이 없는 PC는 다음부터 바로 그쪽으로)
                    if (VoiceListener.IsMissingEngine(text)) Settings.Set("voice_engine", "typing");
                    WindowsVoiceTyping();
                    return;
            }
        }

        /// <summary>지금 마우스가 가리키는 곳을 '여기'로 기억하고 도면에서 잠깐 강조</summary>
        private void PinHere()
        {
            if (session == null) return;
            string target = session.PointerTarget(out var hovered);
            if (target == null) return;
            session.Flash(hovered);
            pinText = target;
            pin.Text = "📍 여기 = " + target + "   ✕";
            pin.Visible = true;
        }

        private void ClearPin()
        {
            pinText = null;
            pin.Visible = false;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { voice.Dispose(); dictation.Dispose(); autoSend.Dispose(); releaseFocus.Dispose(); Commands.KeepPanelFocus(false); }
            base.Dispose(disposing);
        }

        // ---------------- 말로 입력 ----------------
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        /// <summary>
        /// 🎤 말하기: 플러그인이 직접 한 문장을 듣고 입력창에 넣는다 (동구리와 같은 Microsoft 음성 인식).
        /// 예전에는 Windows 음성 입력(Win+H)을 눌러 줬는데, AutoCAD 패널은 마우스가 도면으로 가면 입력 포커스를 잃어서
        /// 글자가 명령줄로 들어가거나 아무 반응이 없었다 → 직접 듣는 방식으로 바꾸고, 실패할 때만 Win+H를 쓴다.
        /// </summary>
        private void StartVoice()
        {
            if (dictation.Running) { dictation.Stop(); SetMic(false); return; }   // 한 번 더 누르면 취소
            if (Settings.Get("voice_engine") == "typing" && !voice.Running) { WindowsVoiceTyping(); return; }   // 이 PC는 Windows 음성 입력으로
            if (voice.Running)
            {
                dictateUntil = DateTime.Now.AddSeconds(10);
                SetMic(true);
                status.Set(Theme.Accent, "🎤 말하세요… (부르는 말 없이)");
                return;
            }
            try
            {
                dictation.Start(VoiceLang, once: true);
                SetMic(true);
                status.Set(Theme.Accent, "🎤 말하세요…");
            }
            catch (Exception)
            {
                SetMic(false);
                WindowsVoiceTyping();
            }
            if (Settings.Get("voice_hint_shown") != "1")
            {
                Settings.Set("voice_hint_shown", "1");
                Note("info", "🎤 누르고 말하면 말한 내용이 입력창에 그대로 들어가요. 확인한 뒤 Enter를 누르세요.");
            }
        }

        /// <summary>예비: 입력창에 커서를 두고 Windows 음성 입력(Win+H)을 켠다</summary>
        private readonly System.Windows.Forms.Timer releaseFocus = new System.Windows.Forms.Timer { Interval = 60000 };

        private void WindowsVoiceTyping()
        {
            // 말하는 동안 패널이 포커스를 붙잡아서 받아 적은 글자가 입력창에 그대로 들어오게 한다 (보내거나 1분 지나면 풀림)
            Commands.KeepPanelFocus(true);
            releaseFocus.Stop(); releaseFocus.Start();
            status.Set(Theme.Accent, "🎤 말하세요 — 말한 내용이 입력창에 그대로 들어가요 (확인 후 Enter)");
            input.Box.Focus();
            input.Box.SelectionStart = input.Box.TextLength;
            var t = new System.Windows.Forms.Timer { Interval = 150 };
            t.Tick += (s, e) =>
            {
                t.Stop(); t.Dispose();
                input.Box.Focus();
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
        private Panel footer;
        private const int FooterBase = 150;
        private int userFooter = FooterBase;   // 손잡이로 정한 입력칸 높이

        /// <summary>입력창 줄 수에 맞춰 아래 칸 높이를 늘린다 (최대 8줄, 넘으면 스크롤)</summary>
        private void FitFooter()
        {
            if (footer == null) return;
            int lines = input.Box.TextLength == 0 ? 1 : input.Box.GetLineFromCharIndex(input.Box.TextLength) + 1;
            int lh = TextRenderer.MeasureText("가", input.Box.Font).Height;
            int extra = Math.Max(0, Math.Min(lines, 8) - 2) * lh;
            footer.Height = Math.Max(userFooter, FooterBase + extra) + (pin.Visible ? pin.Height : 0);
            int visibleLines = Math.Max(1, input.Box.ClientSize.Height / Math.Max(1, lh));
            input.Box.ScrollBars = lines > Math.Max(8, visibleLines) ? ScrollBars.Vertical : ScrollBars.None;
        }

        private void OnInputKey(object sender, KeyEventArgs e)
        {
            if (e.KeyCode != Keys.Enter) return;
            e.SuppressKeyPress = true;   // AutoCAD 패널은 Enter 글자를 명령줄로 가로채기도 해서, 줄바꿈도 여기서 직접 넣는다
            e.Handled = true;
            if (e.Shift)
            {
                var tb = input.Box;
                int at = tb.SelectionStart;
                tb.SelectedText = Environment.NewLine;
                tb.SelectionStart = at + Environment.NewLine.Length;
                tb.ScrollToCaret();
                return;
            }
            Run(input.Box.Text);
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
            Commands.KeepPanelFocus(false); releaseFocus.Stop();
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
            session.Tools.Pointer = pinText;   // 말로 '여기'라고 가리킨 곳 (이 요청에만)
            if (pinText != null) Note("info", "📍 " + pinText);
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
                session.Tools.Pointer = null;
                ClearPin();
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
