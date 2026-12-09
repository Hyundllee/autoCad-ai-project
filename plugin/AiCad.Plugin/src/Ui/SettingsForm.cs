using System;
using System.Diagnostics;
using System.Drawing;
using System.Windows.Forms;

namespace AiCad.Ui
{
    /// <summary>AI 연결 설정: 어떤 AI를 쓸지, 모델 이름, API 키</summary>
    public sealed class SettingsForm : Form
    {
        private readonly ComboBox provider = new ComboBox();
        private readonly TextBox claudeModel = new TextBox(), claudeKey = new TextBox();
        private readonly TextBox openaiModel = new TextBox(), openaiKey = new TextBox();
        private const string KeyPlaceholder = "(저장됨 — 바꿀 때만 입력)";

        public SettingsForm()
        {
            Text = Theme.Brand + " — 설정";
            Font = new Font("Malgun Gothic", 9f);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            ClientSize = new Size(460, 360);

            var t = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(12), AutoScroll = true };
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 110));
            t.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            provider.DropDownStyle = ComboBoxStyle.DropDownList;
            provider.Items.AddRange(new object[] { "Claude (Anthropic)", "OpenAI" });
            provider.SelectedIndex = AiSettings.Provider == AiSettings.OpenAI ? 1 : 0;
            Row(t, "사용할 AI", provider);

            Header(t, "Claude (Anthropic)");
            claudeModel.Text = AiSettings.Model(AiSettings.Claude);
            SetHint(claudeModel, "비우면 " + Ai.ClaudeProvider.DefaultModel);
            Row(t, "모델", claudeModel);
            KeyBox(claudeKey, AiSettings.Claude);
            Row(t, "API 키", claudeKey);
            Row(t, "", Link("API 키 발급: console.anthropic.com", "https://console.anthropic.com/settings/keys"));

            Header(t, "OpenAI");
            openaiModel.Text = AiSettings.Model(AiSettings.OpenAI);
            SetHint(openaiModel, "비우면 " + Ai.OpenAiProvider.DefaultModel);
            Row(t, "모델", openaiModel);
            KeyBox(openaiKey, AiSettings.OpenAI);
            Row(t, "API 키", openaiKey);
            Row(t, "", Link("API 키 발급: platform.openai.com", "https://platform.openai.com/api-keys"));

            var note = new Label
            {
                Text = "API 키는 이 PC의 Windows 계정으로 암호화되어 저장됩니다. AI 사용 요금은 각 회사 계정으로 청구됩니다.",
                AutoSize = true, MaximumSize = new Size(420, 0), ForeColor = Color.DimGray, Margin = new Padding(0, 10, 0, 0),
            };
            t.Controls.Add(note, 0, t.RowCount); t.SetColumnSpan(note, 2); t.RowCount++;

            var ok = new Button { Text = "저장", DialogResult = DialogResult.OK, AutoSize = true };
            var cancel = new Button { Text = "취소", DialogResult = DialogResult.Cancel, AutoSize = true };
            ok.Click += (s, e) => Save();
            var btns = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
            btns.Controls.Add(cancel); btns.Controls.Add(ok);
            AcceptButton = ok; CancelButton = cancel;
            Controls.Add(t); Controls.Add(btns);
        }

        private static void Row(TableLayoutPanel t, string label, Control c)
        {
            t.Controls.Add(new Label { Text = label, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(0, 6, 0, 0) }, 0, t.RowCount);
            c.Dock = DockStyle.Fill;
            t.Controls.Add(c, 1, t.RowCount);
            t.RowCount++;
        }

        private static void Header(TableLayoutPanel t, string text)
        {
            var l = new Label { Text = text, AutoSize = true, Font = new Font("Malgun Gothic", 9f, FontStyle.Bold), Margin = new Padding(0, 12, 0, 2) };
            t.Controls.Add(l, 0, t.RowCount); t.SetColumnSpan(l, 2); t.RowCount++;
        }

        private static LinkLabel Link(string text, string url)
        {
            var l = new LinkLabel { Text = text, AutoSize = true };
            l.LinkClicked += (s, e) =>
            {
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception) { }
            };
            return l;
        }

        private static void SetHint(TextBox box, string hint)
        {
            var tip = new ToolTip();
            tip.SetToolTip(box, hint);
            if (box.Text.Length == 0) box.Text = "";
        }

        private static void KeyBox(TextBox box, string provider)
        {
            box.UseSystemPasswordChar = true;
            if (AiSettings.HasKey(provider))
            {
                box.UseSystemPasswordChar = false;
                box.Text = KeyPlaceholder;
                box.ForeColor = Color.Gray;
                box.Enter += (s, e) =>
                {
                    if (box.Text != KeyPlaceholder) return;
                    box.Text = ""; box.ForeColor = SystemColors.WindowText; box.UseSystemPasswordChar = true;
                };
            }
        }

        private void Save()
        {
            AiSettings.Provider = provider.SelectedIndex == 1 ? AiSettings.OpenAI : AiSettings.Claude;
            AiSettings.SetModel(AiSettings.Claude, claudeModel.Text);
            AiSettings.SetModel(AiSettings.OpenAI, openaiModel.Text);
            if (claudeKey.Text != KeyPlaceholder && claudeKey.Text.Trim().Length > 0) AiSettings.SetKey(AiSettings.Claude, claudeKey.Text);
            if (openaiKey.Text != KeyPlaceholder && openaiKey.Text.Trim().Length > 0) AiSettings.SetKey(AiSettings.OpenAI, openaiKey.Text);
        }
    }
}
