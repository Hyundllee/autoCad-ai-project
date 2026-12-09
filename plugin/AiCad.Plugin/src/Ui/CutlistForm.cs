using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using AiCad.Engine;

namespace AiCad.Ui
{
    /// <summary>재단표 창: 표로 보고, 엑셀(CSV)로 저장하거나 복사한다. AI를 부르지 않으므로 요금이 들지 않는다.</summary>
    public sealed class CutlistForm : Form
    {
        private readonly List<Parts> parts;
        private readonly string name, dwgPath;

        public CutlistForm(List<Parts> parts, string projectName, string dwgPath)
        {
            this.parts = parts;
            name = string.IsNullOrEmpty(projectName) ? "재단표" : projectName;
            this.dwgPath = dwgPath;
            Text = $"{Theme.Brand} — 재단표 ({name})";
            Font = Theme.Body;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(820, 560);
            MinimizeBox = false;

            var grid = new DataGridView
            {
                Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
                RowHeadersVisible = false, SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill, BackgroundColor = SystemColors.Window,
                BorderStyle = BorderStyle.None,
            };
            foreach (var c in new[] { "가구", "구분", "부재", "두께", "가로", "세로", "수량", "비고" }) grid.Columns.Add(c, c);
            grid.Columns[7].FillWeight = 220;
            foreach (int i in new[] { 3, 4, 5, 6 }) grid.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

            bool missing = false;
            foreach (var p in parts)
            {
                foreach (var r in p.Rows)
                {
                    grid.Rows.Add(p.Id, "판재", r.Name, r.T.HasValue ? N(r.T) + "T" : "?", N(r.A), N(r.B), r.Qty, r.Note);
                    if (r.A == null || r.B == null) missing = true;
                }
                foreach (var h in p.Hardware)
                {
                    int row = grid.Rows.Add(p.Id, "철물", h.Name, "", h.Length.HasValue ? N(h.Length) : "", "", h.Qty, h.Note);
                    grid.Rows[row].DefaultCellStyle.ForeColor = Color.DimGray;
                }
            }

            var info = new Label
            {
                Dock = DockStyle.Top, Height = 30, Padding = new Padding(8, 8, 8, 0), ForeColor = missing ? Color.DarkOrange : Color.DimGray,
                Text = missing ? "⚠ 입력되지 않은 값(?)이 있어요. 도우미에게 \"가구1 몸통 깊이는 580이야\"처럼 알려주면 채워져요."
                               : "단위 mm · 가로 × 세로 (측판은 깊이 × 높이) · 같은 부재는 수량을 합쳤어요",
            };
            var save = new Button { Text = "엑셀(CSV)로 저장", AutoSize = true };
            var copy = new Button { Text = "표 복사", AutoSize = true };
            var close = new Button { Text = "닫기", AutoSize = true, DialogResult = DialogResult.Cancel };
            save.Click += (s, e) => SaveCsv();
            copy.Click += (s, e) => { try { Clipboard.SetText(Parts.ToMarkdown(parts, "재단표 — " + name)); } catch (Exception) { } };
            var btns = new FlowLayoutPanel { Dock = DockStyle.Bottom, FlowDirection = FlowDirection.RightToLeft, AutoSize = true, Padding = new Padding(8) };
            btns.Controls.AddRange(new Control[] { close, save, copy });
            CancelButton = close;
            Controls.Add(grid); Controls.Add(info); Controls.Add(btns);
        }

        private static string N(double? v)
        {
            if (v == null) return "?";
            double x = Math.Round(v.Value, 1);
            return x.ToString(x == Math.Floor(x) ? "#,##0" : "#,##0.0", CultureInfo.InvariantCulture);
        }

        private void SaveCsv()
        {
            using (var d = new SaveFileDialog { Filter = "CSV (엑셀) (*.csv)|*.csv", FileName = name + "_재단표.csv" })
            {
                string dir = string.IsNullOrEmpty(dwgPath) ? null : Path.GetDirectoryName(dwgPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) d.InitialDirectory = dir;
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, Parts.ToCsv(parts), new UTF8Encoding(true));
                    MessageBox.Show(this, "저장했어요:\n" + d.FileName, Theme.Brand, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (IOException ex)
                {
                    MessageBox.Show(this, "저장하지 못했어요. 파일이 엑셀에서 열려 있나요?\n" + ex.Message, Theme.Brand, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
    }
}
