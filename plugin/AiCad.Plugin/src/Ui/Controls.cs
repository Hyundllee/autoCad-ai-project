using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace AiCad.Ui
{
    /// <summary>패널 색·글꼴 (AutoCAD 어두운 테마에 맞춤)</summary>
    internal static class Theme
    {
        public const string Brand = "MOA CAD AI 도우미";
        public static readonly Color Bg = Color.FromArgb(31, 37, 45);
        public static readonly Color Surface = Color.FromArgb(40, 47, 57);
        public static readonly Color SurfaceHover = Color.FromArgb(52, 61, 73);
        public static readonly Color Border = Color.FromArgb(64, 74, 88);
        public static readonly Color Text = Color.FromArgb(232, 236, 241);
        public static readonly Color Muted = Color.FromArgb(146, 156, 170);
        public static readonly Color Accent = Color.FromArgb(56, 132, 255);
        public static readonly Color AccentHover = Color.FromArgb(84, 152, 255);
        public static readonly Color UserBubble = Color.FromArgb(42, 102, 214);
        public static readonly Color AiBubble = Color.FromArgb(48, 56, 68);
        public static readonly Color ErrorBubble = Color.FromArgb(92, 44, 44);
        public static readonly Color ErrorText = Color.FromArgb(255, 176, 160);
        public static readonly Color Ok = Color.FromArgb(76, 200, 120);
        public static readonly Color Warn = Color.FromArgb(240, 170, 60);

        public static readonly string FontName = "Malgun Gothic";
        public static Font Body = new Font(FontName, 9.5f);
        public static Font Small = new Font(FontName, 8.25f);
        public static Font Bold = new Font(FontName, 9.5f, FontStyle.Bold);
        public static Font Title = new Font(FontName, 11f, FontStyle.Bold);
        public static Font Mono = new Font("DotumChe", 9f);   // 한글 고정폭 (표 정렬용)
        public static Font Symbol = new Font("Segoe UI Symbol", 10f);

        public static GraphicsPath Round(Rectangle r, int radius)
        {
            int d = Math.Max(2, Math.Min(radius * 2, Math.Min(r.Width, r.Height)));
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    /// <summary>대화 목록에 들어가는 항목: 폭이 바뀌면 스스로 크기를 맞춘다</summary>
    internal interface IChatItem
    {
        void LayoutFor(int width);
    }

    /// <summary>둥근 알약 모양 버튼</summary>
    internal sealed class PillButton : Control
    {
        private bool hover, down;
        public bool Primary;
        public Color? Fill = null;

        public PillButton(string text, bool primary = false)
        {
            Text = text;
            Primary = primary;
            Font = Theme.Small;
            ForeColor = Theme.Text;
            Cursor = Cursors.Hand;
            Margin = new Padding(0, 0, 6, 6);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            FitText();
        }

        public void FitText()
        {
            var s = TextRenderer.MeasureText(Text, Font);
            Size = new Size(s.Width + 20, Math.Max(26, s.Height + 10));
        }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); FitText(); Invalidate(); }
        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = new Rectangle(0, 0, Width - 1, Height - 1);
            Color fill = Fill ?? (Primary ? (hover ? Theme.AccentHover : Theme.Accent) : (hover ? Theme.SurfaceHover : Theme.Surface));
            if (down) fill = ControlPaint.Dark(fill, 0.05f);
            if (!Enabled) fill = Theme.Surface;
            using (var path = Theme.Round(r, Height / 2))
            using (var b = new SolidBrush(fill))
            using (var pen = new Pen(Primary ? fill : Theme.Border))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, r, Enabled ? ForeColor : Theme.Muted,
                                  TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>말풍선 하나 (user / assistant / tool / error / info / typing)</summary>
    internal sealed class Bubble : Control, IChatItem
    {
        public readonly string Kind;
        private string body;
        private bool mono;
        private const int PadX = 12, PadY = 8, Side = 10;
        private static readonly TextFormatFlags Flags = TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl | TextFormatFlags.NoPrefix;

        public Bubble(string kind, string text)
        {
            Kind = kind;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
            SetBody(text);
            var menu = new ContextMenuStrip();
            menu.Items.Add("복사", null, (s, e) => { try { Clipboard.SetText(body); } catch (Exception) { } });
            ContextMenuStrip = menu;
        }

        public string Body => body;

        public void SetBody(string text)
        {
            body = Clean(text ?? "");
            mono = body.Contains("|---") || body.Contains("| ---");   // 표가 있으면 고정폭 글꼴
            if (Parent != null) LayoutFor(Parent.ClientSize.Width);
            Invalidate();
        }

        /// <summary>AI 답의 마크다운 기호를 패널에 맞게 정리</summary>
        private static string Clean(string s)
        {
            s = s.Replace("\r\n", "\n").Replace("**", "").Replace("`", "");
            var lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string l = lines[i];
                if (l.StartsWith("### ")) l = l.Substring(4);
                else if (l.StartsWith("## ")) l = "■ " + l.Substring(3);
                else if (l.StartsWith("# ")) l = "■ " + l.Substring(2);
                else if (l.StartsWith("* ")) l = "• " + l.Substring(2);
                else if (l.StartsWith("- ")) l = "• " + l.Substring(2);
                else if (l.StartsWith("> ")) l = l.Substring(2);
                lines[i] = l;
            }
            return string.Join("\n", lines).Trim();
        }

        private Font TextFont => mono ? Theme.Mono : Kind == "tool" ? Theme.Small : Theme.Body;
        private bool Plain => Kind == "tool";

        public void LayoutFor(int width)
        {
            int avail = Math.Max(120, width - Side * 2);
            int maxText = (Kind == "user" ? (int)(avail * 0.82) : mono ? avail : (int)(avail * 0.92)) - (Plain ? 0 : PadX * 2);
            var sz = TextRenderer.MeasureText(body.Length == 0 ? " " : body, TextFont, new Size(Math.Max(60, maxText), int.MaxValue), Flags);
            int w = Plain ? avail : Math.Min(avail, sz.Width + PadX * 2 + 2);
            int h = Plain ? sz.Height + 2 : sz.Height + PadY * 2;
            Size = new Size(w, h);
            Left = Kind == "user" ? width - Side - w : Side;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (Plain)
            {
                TextRenderer.DrawText(g, body, TextFont, new Rectangle(0, 0, Width, Height), Theme.Muted, Flags);
                return;
            }
            Color fill = Kind == "user" ? Theme.UserBubble : Kind == "error" ? Theme.ErrorBubble : Theme.AiBubble;
            Color fg = Kind == "error" ? Theme.ErrorText : Kind == "info" ? Theme.Muted : Kind == "typing" ? Theme.Muted : Theme.Text;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 10))
            using (var b = new SolidBrush(fill))
                g.FillPath(b, path);
            TextRenderer.DrawText(g, body, TextFont, new Rectangle(PadX, PadY, Width - PadX * 2 + 2, Height - PadY * 2 + 2), fg, Flags);
        }
    }

    /// <summary>처음 화면: 인사 + 예시 요청 버튼</summary>
    internal sealed class WelcomeCard : Panel, IChatItem
    {
        private readonly Label title = new Label(), desc = new Label();
        private readonly FlowLayoutPanel chips = new FlowLayoutPanel();

        public WelcomeCard(string heading, string text, IEnumerable<KeyValuePair<string, string>> examples, Action<string> onPick)
        {
            BackColor = Theme.Surface;
            Padding = new Padding(14, 12, 14, 8);
            title.Text = heading; title.Font = Theme.Bold; title.ForeColor = Theme.Text; title.AutoSize = false;
            desc.Text = text; desc.Font = Theme.Small; desc.ForeColor = Theme.Muted; desc.AutoSize = false;
            chips.BackColor = Theme.Surface; chips.WrapContents = true; chips.AutoSize = false;
            foreach (var ex in examples)
            {
                var b = new PillButton(ex.Key);
                string prompt = ex.Value;
                b.Click += (s, e) => onPick(prompt);
                chips.Controls.Add(b);
            }
            Controls.Add(title); Controls.Add(desc); Controls.Add(chips);
        }

        public void LayoutFor(int width)
        {
            int w = Math.Max(160, width - 20), inner = w - Padding.Horizontal;
            var flags = TextFormatFlags.WordBreak;
            int th = TextRenderer.MeasureText(title.Text, title.Font, new Size(inner, int.MaxValue), flags).Height;
            int dh = TextRenderer.MeasureText(desc.Text, desc.Font, new Size(inner, int.MaxValue), flags).Height;
            title.SetBounds(Padding.Left, Padding.Top, inner, th);
            desc.SetBounds(Padding.Left, title.Bottom + 4, inner, dh);
            int ch = chips.GetPreferredSize(new Size(inner, 0)).Height;
            chips.SetBounds(Padding.Left, desc.Bottom + 10, inner, ch);
            Size = new Size(w, chips.Bottom + Padding.Bottom);
            Left = 10;
            Region = new Region(Theme.Round(new Rectangle(0, 0, Width, Height), 12));
        }
    }

    /// <summary>말풍선을 위에서 아래로 쌓는 스크롤 영역</summary>
    internal sealed class ChatView : Panel
    {
        private readonly List<Control> items = new List<Control>();
        private const int Gap = 8;

        public ChatView()
        {
            AutoScroll = true;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
        }

        public void Add(Control c)
        {
            items.Add(c);
            Controls.Add(c);
            Relayout();
            ScrollToEnd();
        }

        public void RemoveItem(Control c)
        {
            if (!items.Remove(c)) return;
            Controls.Remove(c);
            c.Dispose();
            Relayout();
        }

        public void ClearAll()
        {
            foreach (var c in items) { Controls.Remove(c); c.Dispose(); }
            items.Clear();
            AutoScrollPosition = Point.Empty;
        }

        public void Relayout()
        {
            SuspendLayout();
            int w = ClientSize.Width;
            int y = 12 + AutoScrollPosition.Y;
            foreach (var c in items)
            {
                (c as IChatItem)?.LayoutFor(w);
                c.Top = y;
                y += c.Height + (c is Bubble b && b.Kind == "tool" ? 2 : Gap);
            }
            ResumeLayout();
        }

        public void ScrollToEnd()
        {
            if (items.Count == 0) return;
            AutoScrollPosition = new Point(0, DisplayRectangle.Height);
            Relayout();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            Relayout();
        }
    }

    /// <summary>둥근 테두리 입력창 (안내 문구 포함, .NET 4.8~10 공통)</summary>
    internal sealed class InputBox : Panel
    {
        public readonly TextBox Box = new TextBox();
        private readonly Label placeholder = new Label();

        public InputBox(string hint)
        {
            BackColor = Theme.Bg;
            Padding = new Padding(12, 9, 12, 7);
            Box.Multiline = true; Box.BorderStyle = BorderStyle.None; Box.BackColor = Theme.Surface; Box.ForeColor = Theme.Text;
            Box.Font = Theme.Body; Box.Dock = DockStyle.Fill; Box.ScrollBars = ScrollBars.None; Box.AcceptsReturn = true;
            placeholder.Text = hint; placeholder.ForeColor = Theme.Muted; placeholder.BackColor = Theme.Surface; placeholder.Font = Theme.Body;
            placeholder.AutoSize = true; placeholder.Location = new Point(Padding.Left + 1, Padding.Top);
            placeholder.Click += (s, e) => Box.Focus();
            Box.TextChanged += (s, e) => placeholder.Visible = Box.TextLength == 0;
            Box.GotFocus += (s, e) => Invalidate();
            Box.LostFocus += (s, e) => Invalidate();
            Controls.Add(placeholder); Controls.Add(Box);
            placeholder.BringToFront();
            SetStyle(ControlStyles.ResizeRedraw | ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Theme.Round(new Rectangle(0, 0, Width - 1, Height - 1), 12))
            using (var b = new SolidBrush(Theme.Surface))
            using (var pen = new Pen(Box.Focused ? Theme.Accent : Theme.Border))
            {
                g.FillPath(b, path);
                g.DrawPath(pen, path);
            }
        }
    }
}
