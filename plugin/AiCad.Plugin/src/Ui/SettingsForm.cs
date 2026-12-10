using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using AiCad.Ai;

namespace AiCad.Ui
{
    /// <summary>AI 연결 설정: 어떤 AI를 쓸지, 모델 이름, API 키, 연결 테스트 (패널과 같은 어두운 디자인)</summary>
    public sealed class SettingsForm : Form
    {
        private sealed class ProviderInfo
        {
            public string Id, Name, Company, Desc, DefaultModel, KeyUrl, KeyHint;
            public string Model, Key;   // 저장 전 입력값
            public bool HasSavedKey;
        }

        private readonly List<ProviderInfo> providers;
        private ProviderInfo current;
        private readonly ProviderCard claudeCard, openaiCard;
        private readonly Label fieldsTitle = new Label();
        private readonly FieldBox model = new FieldBox(false), key = new FieldBox(true);
        private readonly LinkLabel keyLink = new LinkLabel();
        private readonly Label keyState = new Label();
        private readonly PillButton test = new PillButton("연결 테스트");
        private readonly Label testResult = new Label();
        private readonly FlowLayoutPanel presets = new FlowLayoutPanel();

        public SettingsForm()
        {
            providers = new List<ProviderInfo>
            {
                new ProviderInfo
                {
                    Id = AiSettings.Claude, Name = "Claude", Company = "  Anthropic", DefaultModel = ClaudeProvider.DefaultModel,
                    Desc = "도면 수정에 잘 맞아요 (추천)", KeyUrl = "https://console.anthropic.com/settings/keys", KeyHint = "sk-ant-…",
                },
                new ProviderInfo
                {
                    Id = AiSettings.OpenAI, Name = "OpenAI", Company = "  ChatGPT", DefaultModel = OpenAiProvider.DefaultModel,
                    Desc = "ChatGPT 회사의 API", KeyUrl = "https://platform.openai.com/api-keys", KeyHint = "sk-…",
                },
            };
            foreach (var p in providers) { p.Model = AiSettings.Model(p.Id); p.HasSavedKey = AiSettings.HasKey(p.Id); p.Key = ""; }

            Text = Theme.Brand + " — 설정";
            Font = Theme.Body;
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(480, 610);

            int x = 22, w = 436, y = 18;
            var title = new Label { Text = "AI 연결 설정", Font = Theme.Title, ForeColor = Theme.Text, AutoSize = true, Location = new Point(x, y) };
            var sub = new Label
            {
                Text = "사용할 AI를 고르고 API 키를 넣어 주세요.\n요금은 각 AI 회사 계정으로 쓴 만큼 청구돼요.",
                Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = false, Location = new Point(x, y + 30), Size = new Size(w, 36),
            };
            y += 76;

            int cw = (w - 10) / 2;
            claudeCard = new ProviderCard(providers[0]) { Location = new Point(x, y), Size = new Size(cw, 74) };
            openaiCard = new ProviderCard(providers[1]) { Location = new Point(x + cw + 10, y), Size = new Size(cw, 74) };
            claudeCard.Click += (s, e) => Select(providers[0]);
            openaiCard.Click += (s, e) => Select(providers[1]);
            y += 90;

            fieldsTitle.Font = Theme.Bold; fieldsTitle.ForeColor = Theme.Text; fieldsTitle.AutoSize = true; fieldsTitle.Location = new Point(x, y);
            y += 32;
            var keyLabel = Caption("API 키", x, y);
            keyState.Font = Theme.Small; keyState.AutoSize = true;
            keyState.Location = new Point(x + TextRenderer.MeasureText("API 키", Theme.Small).Width + 8, y);
            y += 22;
            key.Location = new Point(x, y); key.Size = new Size(w, 38);
            y += 44;
            keyLink.Font = Theme.Small; keyLink.AutoSize = true; keyLink.Location = new Point(x, y);
            keyLink.LinkColor = Theme.AccentHover; keyLink.ActiveLinkColor = Theme.Accent; keyLink.VisitedLinkColor = Theme.AccentHover;
            keyLink.LinkClicked += (s, e) => OpenUrl(current.KeyUrl);
            y += 32;
            var modelLabel = Caption("모델 (비워 두면 기본값)", x, y);
            y += 22;
            model.Location = new Point(x, y); model.Size = new Size(w, 38);
            y += 44;
            presets.Location = new Point(x, y); presets.Size = new Size(w, 32); presets.BackColor = Theme.Bg; presets.WrapContents = false;
            foreach (var pr in new[] { new[] { "Haiku · 아주 저렴", "claude-haiku-5-5" }, new[] { "Sonnet · 기본", "" }, new[] { "Opus · 고급(2배)", "claude-opus-5-5" } })
            {
                var b = new PillButton(pr[0]); string m = pr[1];
                b.Click += (s2, e2) => { model.Value = m; ShowResult(Theme.Muted, m.Length == 0 ? "기본 모델(Sonnet)을 써요." : $"{m} 모델을 써요."); };
                presets.Controls.Add(b);
            }
            y += 42;

            test.Location = new Point(x, y);
            test.Click += async (s, e) => await TestAsync();
            testResult.Font = Theme.Small; testResult.AutoSize = false;
            testResult.Location = new Point(x + test.Width + 10, y + 5);
            testResult.Size = new Size(w - test.Width - 10, 44);

            var line = new Panel { BackColor = Theme.Border, Location = new Point(0, ClientSize.Height - 104), Size = new Size(ClientSize.Width, 1) };
            var note = new Label
            {
                Text = "API 키는 이 PC의 Windows 계정으로 암호화해서 저장해요.\n다른 사람에게 보내거나 채팅에 붙여넣지 마세요.",
                Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = false, Size = new Size(w, 36), Location = new Point(x, ClientSize.Height - 92),
            };
            var save = new PillButton("저장", true);
            var cancel = new PillButton("취소");
            save.Size = new Size(88, 34); cancel.Size = new Size(88, 34);
            save.Location = new Point(x + w - 88, ClientSize.Height - 48);
            cancel.Location = new Point(x + w - 88 - 96, ClientSize.Height - 48);
            save.Click += (s, e) => { SaveAll(); DialogResult = DialogResult.OK; Close(); };
            cancel.Click += (s, e) => { DialogResult = DialogResult.Cancel; Close(); };

            Controls.AddRange(new Control[] { title, sub, claudeCard, openaiCard, fieldsTitle, keyLabel, keyState, key, keyLink, modelLabel, model, presets, test, testResult, line, note, save, cancel });
            KeyPreview = true;
            KeyDown += (s, e) => { if (e.KeyCode == Keys.Escape) { DialogResult = DialogResult.Cancel; Close(); } };

            Select(AiSettings.Provider == AiSettings.OpenAI ? providers[1] : providers[0]);
        }

        private static Label Caption(string text, int x, int y)
            => new Label { Text = text, Font = Theme.Small, ForeColor = Theme.Muted, AutoSize = true, Location = new Point(x, y) };

        private void Keep()
        {
            if (current == null) return;
            current.Model = model.Value;
            current.Key = key.Value;
        }

        private void Select(ProviderInfo p)
        {
            Keep();
            current = p;
            claudeCard.Selected = p == providers[0];
            openaiCard.Selected = p == providers[1];
            fieldsTitle.Text = $"{p.Name} 연결";
            model.Placeholder = "기본값: " + p.DefaultModel;
            model.Value = p.Model;
            key.Placeholder = p.HasSavedKey ? "저장된 키 사용 중 (바꿀 때만 입력)" : $"여기에 키 붙여넣기 ({p.KeyHint})";
            key.Value = p.Key;
            keyState.Text = p.HasSavedKey ? "✓ 저장됨" : "· 아직 없음";
            keyState.ForeColor = p.HasSavedKey ? Theme.Ok : Theme.Warn;
            keyLink.Text = $"API 키 발급받기 → {new Uri(p.KeyUrl).Host}";
            presets.Visible = p.Id == AiSettings.Claude;
            testResult.Text = "";
        }

        private void SaveAll()
        {
            Keep();
            AiSettings.Provider = current.Id;
            foreach (var p in providers)
            {
                AiSettings.SetModel(p.Id, p.Model);
                if (!string.IsNullOrWhiteSpace(p.Key)) AiSettings.SetKey(p.Id, p.Key);
            }
        }

        /// <summary>짧은 요청 한 번으로 키·모델이 맞는지 확인 (요금 거의 없음)</summary>
        private async System.Threading.Tasks.Task TestAsync()
        {
            Keep();
            string k = !string.IsNullOrWhiteSpace(current.Key) ? current.Key.Trim() : current.HasSavedKey ? AiSettings.Key(current.Id) : "";
            if (string.IsNullOrEmpty(k)) { ShowResult(Theme.Warn, "API 키를 먼저 넣어 주세요."); return; }
            IAiProvider prov = current.Id == AiSettings.OpenAI ? (IAiProvider)new OpenAiProvider(k, current.Model) : new ClaudeProvider(k, current.Model);
            test.Enabled = false;
            ShowResult(Theme.Muted, "확인 중…");
            try
            {
                using (var cts = new CancellationTokenSource(TimeSpan.FromSeconds(40)))
                {
                    await prov.SendAsync(new SystemPrompt("연결 확인용 요청이다. '확인'이라고만 답해라."),
                                         new List<ChatMessage> { ChatMessage.User("연결 확인") }, new List<ToolDef>(), cts.Token);
                }
                ShowResult(Theme.Ok, $"✓ 연결됐어요 ({prov.Model})\n저장을 누르면 바로 쓸 수 있어요.");
            }
            catch (AiError ex) { ShowResult(Theme.ErrorText, ex.Message.Replace("\n  자세히:", "\n")); }
            catch (OperationCanceledException) { ShowResult(Theme.ErrorText, "응답이 너무 늦어요. 인터넷 연결을 확인하세요."); }
            catch (Exception ex) { ShowResult(Theme.ErrorText, "확인 실패: " + ex.Message); }
            finally { test.Enabled = true; }
        }

        private void ShowResult(Color c, string text) { testResult.ForeColor = c; testResult.Text = text; }

        private static void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
        }

        // 제목줄도 어둡게 (Windows 10 20H1 이상·11, 안 되면 무시)
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { int on = 1; DwmSetWindowAttribute(Handle, 20, ref on, 4); }
            catch (Exception) { }
        }

        /// <summary>AI 선택 카드</summary>
        private sealed class ProviderCard : Control
        {
            private readonly ProviderInfo info;
            private bool selected, hover;
            [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public bool Selected { get { return selected; } set { selected = value; Invalidate(); } }

            public ProviderCard(ProviderInfo info)
            {
                this.info = info;
                Cursor = Cursors.Hand;
                SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
                BackColor = Theme.Bg;
            }

            protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                var r = new Rectangle(1, 1, Width - 3, Height - 3);
                using (var path = Theme.Round(r, 12))
                using (var b = new SolidBrush(selected ? Color.FromArgb(34, 56, 92) : hover ? Theme.SurfaceHover : Theme.Surface))
                using (var pen = new Pen(selected ? Theme.Accent : Theme.Border, selected ? 2f : 1f))
                {
                    g.FillPath(b, path);
                    g.DrawPath(pen, path);
                }
                var dot = new Rectangle(Width - 28, 13, 14, 14);
                using (var pen = new Pen(selected ? Theme.Accent : Theme.Muted, 1.5f)) g.DrawEllipse(pen, dot);
                if (selected) using (var b = new SolidBrush(Theme.Accent)) g.FillEllipse(b, dot.X + 3, dot.Y + 3, 8, 8);
                var nameSize = TextRenderer.MeasureText(info.Name, Theme.Bold);
                TextRenderer.DrawText(g, info.Name, Theme.Bold, new Point(14, 11), Theme.Text);
                TextRenderer.DrawText(g, info.Company, Theme.Small, new Point(14 + nameSize.Width - 4, 13), Theme.Muted);
                TextRenderer.DrawText(g, info.Desc, Theme.Small, new Rectangle(14, 38, Width - 28, Height - 44), Theme.Muted, TextFormatFlags.WordBreak);
            }
        }

        /// <summary>둥근 한 줄 입력칸 (안내 문구, 키 보기 버튼)</summary>
        private sealed class FieldBox : Panel
        {
            private readonly TextBox box = new TextBox();
            private readonly Label ph = new Label();
            private readonly Label eye;

            public FieldBox(bool secret)
            {
                BackColor = Theme.Bg;
                SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
                box.BorderStyle = BorderStyle.None; box.BackColor = Theme.Surface; box.ForeColor = Theme.Text; box.Font = Theme.Body;
                box.UseSystemPasswordChar = secret;
                ph.BackColor = Theme.Surface; ph.ForeColor = Theme.Muted; ph.Font = Theme.Body; ph.AutoSize = false;
                ph.Click += (s, e) => box.Focus();
                box.TextChanged += (s, e) => ph.Visible = box.TextLength == 0;
                box.GotFocus += (s, e) => Invalidate();
                box.LostFocus += (s, e) => Invalidate();
                Controls.Add(ph); Controls.Add(box);
                if (secret)
                {
                    eye = new Label { Text = "보기", Font = Theme.Small, ForeColor = Theme.AccentHover, BackColor = Theme.Surface, AutoSize = true, Cursor = Cursors.Hand };
                    eye.Click += (s, e) => { box.UseSystemPasswordChar = !box.UseSystemPasswordChar; eye.Text = box.UseSystemPasswordChar ? "보기" : "숨기기"; };
                    Controls.Add(eye);
                }
                ph.BringToFront();
            }

            [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public string Value { get { return box.Text.Trim(); } set { box.Text = value ?? ""; } }
            [Browsable(false), DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
            public string Placeholder { set { ph.Text = value; } }

            protected override void OnLayout(LayoutEventArgs e)
            {
                base.OnLayout(e);
                int right = eye != null ? eye.PreferredWidth + 20 : 12;
                int h = box.PreferredHeight;
                box.SetBounds(12, (Height - h) / 2, Math.Max(20, Width - 12 - right), h);
                ph.SetBounds(box.Left + 1, box.Top, box.Width - 2, h);
                if (eye != null) eye.Location = new Point(Width - eye.PreferredWidth - 12, (Height - eye.PreferredHeight) / 2);
            }

            protected override void OnPaint(PaintEventArgs e)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
                using (var b = new SolidBrush(Theme.Surface))
                using (var pen = new Pen(box.Focused ? Theme.Accent : Theme.Border))
                {
                    e.Graphics.FillPath(b, path);
                    e.Graphics.DrawPath(pen, path);
                }
            }
        }
    }
}
