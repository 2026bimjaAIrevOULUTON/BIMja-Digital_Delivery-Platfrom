// The windows' shared look: one header with the BIMja mark, plain Windows controls below it. Works in Navisworks, Revit and AutoCAD.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace BIMja.Agent.Ui
{
    internal static class Look
    {
        public static readonly Color Red = Color.FromArgb(0xC8, 0x10, 0x2E), Soft = Color.FromArgb(0x66, 0x66, 0x6B), Good = Color.FromArgb(0x1E, 0x7A, 0x3C), Warn = Color.FromArgb(0xA8, 0x5A, 0x00);
        public static Font Text(float size = 9f, FontStyle s = FontStyle.Regular) => new Font("Segoe UI", size, s);

        /// <summary>A window with its title and one line on what it does. Put the content in Body and the buttons in Buttons.</summary>
        public static Form Window(string title, string about, int w, int h, out Panel body, out FlowLayoutPanel buttons)
        {
            var f = new Form { Text = "BIMja: " + title, Font = Text(), AutoScaleMode = AutoScaleMode.Dpi, AutoScaleDimensions = new SizeF(96, 96), ClientSize = new Size(w, h), MinimumSize = new Size(Math.Min(w, 520), Math.Min(h, 320)), StartPosition = FormStartPosition.CenterScreen, BackColor = Color.White, ShowInTaskbar = false, MinimizeBox = false, MaximizeBox = false, KeyPreview = true };
            var head = new Panel { Dock = DockStyle.Top, Height = 48 + Math.Min(60, TextRenderer.MeasureText(about, f.Font, new Size(w - 36, 0), TextFormatFlags.WordBreak).Height), BackColor = Color.White, Padding = new Padding(16, 10, 16, 6) };
            var words = new Label { Dock = DockStyle.Fill, Text = about, ForeColor = Soft, AutoEllipsis = true }; var name = new Label { Dock = DockStyle.Top, Height = 26, Text = title, Font = Text(13f, FontStyle.Bold) };
            head.Controls.Add(words); head.Controls.Add(name);
            var line = new Panel { Dock = DockStyle.Top, Height = 2, BackColor = Red };
            body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(16, 12, 16, 4) };
            buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, Padding = new Padding(12, 10, 12, 8), BackColor = Color.FromArgb(0xF6, 0xF6, 0xF7), WrapContents = false };
            f.Controls.Add(body); f.Controls.Add(line); f.Controls.Add(head); f.Controls.Add(buttons);
            return f;
        }
        public static float Dpi(Control c) { using (var g = c.CreateGraphics()) return g.DpiX; }
        public static Button Button(string text, EventHandler click, bool main = false)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(92, 30), Padding = new Padding(8, 0, 8, 0), Margin = new Padding(4, 0, 4, 0), FlatStyle = main ? FlatStyle.Flat : FlatStyle.System };
            if (main) { b.BackColor = Red; b.ForeColor = Color.White; b.FlatAppearance.BorderSize = 0; b.Font = Text(9f, FontStyle.Bold); }
            if (click != null) b.Click += click; return b;
        }
        public static Label Words(string text, DockStyle dock = DockStyle.Top, int height = 40, Color? color = null) => new Label { Text = text, Dock = dock, Height = height, ForeColor = color ?? SystemColors.ControlText, AutoEllipsis = true };
        public static ListView List(params object[] columns)
        {
            var l = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill, BorderStyle = BorderStyle.FixedSingle, MultiSelect = false, ShowItemToolTips = true };
            for (int i = 0; i + 1 < columns.Length; i += 2) l.Columns.Add((string)columns[i], (int)columns[i + 1]); return l;
        }
        /// <summary>The icon of a ribbon button: a red tile with a white drawing.</summary>
        public static Bitmap Icon(string kind, int size)
        {
            var b = new Bitmap(size, size); using (var g = Graphics.FromImage(b))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.ScaleTransform(size / 32f, size / 32f);
                using (var p = new GraphicsPath()) using (var red = new SolidBrush(Red)) { p.AddArc(1, 1, 10, 10, 180, 90); p.AddArc(21, 1, 10, 10, 270, 90); p.AddArc(21, 21, 10, 10, 0, 90); p.AddArc(1, 21, 10, 10, 90, 90); p.CloseFigure(); g.FillPath(red, p); }
                using (var w = new Pen(Color.White, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round }) using (var fill = new SolidBrush(Color.White))
                    switch (kind)
                    {
                        case "context": g.DrawRectangle(w, 8, 6, 16, 20); g.DrawLine(w, 12, 12, 20, 12); g.DrawLine(w, 12, 16, 20, 16); g.DrawLine(w, 12, 20, 17, 20); break;
                        case "run": g.FillPolygon(fill, new[] { new PointF(11, 7), new PointF(25, 16), new PointF(11, 25) }); break;
                        case "agent": g.DrawEllipse(w, 11, 5, 10, 10); g.DrawArc(w, 6, 18, 20, 18, 180, 180); break;
                        default: for (int i = 0; i < 3; i++) { var y = 9 + i * 7; g.DrawLine(w, 7, y, 25, y); g.FillEllipse(fill, i == 1 ? 17 : 9, y - 3, 6, 6); } break;
                    }
            }
            return b;
        }
        public static void Say(IWin32Window owner, string text, MessageBoxIcon icon = MessageBoxIcon.Information) => MessageBox.Show(owner, text, "BIMja", MessageBoxButtons.OK, icon);
        /// <summary>Run a button's work; what goes wrong is shown in words instead of ending the app.</summary>
        public static void Try(IWin32Window owner, Action work) { try { work(); } catch (Exception e) when (!(e is OutOfMemoryException)) { Say(owner, Runner.Plain(e), MessageBoxIcon.Warning); } }
        public static void Copy(string text) { for (int i = 0; ; i++) try { Clipboard.SetText(text); return; } catch (System.Runtime.InteropServices.ExternalException) { if (i == 5) throw new AgentException("Windows did not let BIMja copy this. Try again."); System.Threading.Thread.Sleep(80); } }
        public static void Open(string path) => System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(path) { UseShellExecute = true });
        public static string AskText(IWin32Window owner, string title, string about, string start = "")
        {
            var f = Window(title, about, 520, 170, out var body, out var bar); var t = new TextBox { Dock = DockStyle.Top, Text = start }; body.Controls.Add(t);
            var ok = Button("OK", null, true); ok.DialogResult = DialogResult.OK; var no = Button("Cancel", null); no.DialogResult = DialogResult.Cancel; bar.Controls.Add(ok); bar.Controls.Add(no); f.AcceptButton = ok; f.CancelButton = no;
            using (f) return f.ShowDialog(owner) == DialogResult.OK ? t.Text.Trim() : null;
        }
    }

    /// <summary>The app's main window as the owner, so BIMja's windows stay in front of it.</summary>
    internal sealed class Owner : IWin32Window { public Owner(IntPtr h) { Handle = h; } public IntPtr Handle { get; } }

    internal static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowEnabled(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int key);
        /// <summary>A window of the app is open that has to be closed first (Windows switches the main window off then).</summary>
        public static bool Blocked(IntPtr main) => main != IntPtr.Zero && !IsWindowEnabled(main);
        public static bool EscapeHeld() => (GetAsyncKeyState(0x1B) & 0x8000) != 0;
    }
}
