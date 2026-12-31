using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

internal sealed partial class EjectWindow
{
    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    readonly Label title = new Label(), info = new Label(), reason = new Label(), hint = new Label();
    readonly ListBox apps = new ListBox();
    readonly Button close = new DialogButton(), end = new DialogButton(), retry = new DialogButton(), cancel = new DialogButton();
    readonly System.Windows.Forms.Timer motion = new System.Windows.Forms.Timer { Interval = 25 };
    readonly System.Windows.Forms.Timer dismiss = new System.Windows.Forms.Timer { Interval = 2600 };
    readonly float scale;
    readonly bool dark;
    readonly Color secondary, accent, surface, footer, divider, selected;
    readonly Font heading, body;
    bool expanded;
    int footerTop;
    Rectangle ring;

    internal static bool DarkMode()
    {
        return !SystemInformation.HighContrast && 0.Equals(Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1));
    }

    int Px(int value) { return (int)Math.Round(value * scale); }
    void Place(Control c, int x, int y, int w, int h) { c.SetBounds(Px(x), Px(y), Px(w), Px(h)); }

    Color Theme(int light, int night, Color accessible)
    {
        return SystemInformation.HighContrast ? accessible : Color.FromArgb((dark ? night : light) | unchecked((int)0xff000000));
    }

    EjectWindow(string path)
    {
        root = path;
        dark = DarkMode();
        using (var screen = Graphics.FromHwnd(IntPtr.Zero)) scale = screen.DpiX / 96f;
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.CenterScreen;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowIcon = false;
        DoubleBuffered = true;
        Text = "USB 安全弹出";
        BackColor = Theme(0xf9f9f9, 0x252525, SystemColors.Window);
        ForeColor = Theme(0x1a1a1a, 0xffffff, SystemColors.WindowText);
        secondary = Theme(0x5e5e5e, 0xcccccc, SystemColors.WindowText);
        accent = Theme(0x0067c0, 0x60cdff, SystemColors.Highlight);
        surface = Theme(0xffffff, 0x323232, SystemColors.Window);
        selected = Theme(0xe5f1fb, 0x404040, SystemColors.Highlight);
        footer = Theme(0xf3f3f3, 0x202020, SystemColors.Control);
        divider = Theme(0xe3e3e3, 0x3a3a3a, SystemColors.WindowText);
        body = new Font("Microsoft YaHei UI", 14 * scale, GraphicsUnit.Pixel);
        heading = new Font(body.FontFamily, 18 * scale, FontStyle.Bold, GraphicsUnit.Pixel);
        Font = body;
        title.Font = heading;
        foreach (var label in new[] { title, info, reason, hint })
        {
            label.TextAlign = ContentAlignment.MiddleLeft;
            label.UseMnemonic = false;
            label.AutoEllipsis = true;
            label.ForeColor = label == title ? ForeColor : secondary;
        }
        Place(reason, 24, 78, 440, 44);
        apps.IntegralHeight = false;
        apps.BorderStyle = BorderStyle.None;
        apps.BackColor = surface;
        apps.ForeColor = ForeColor;
        apps.DrawMode = DrawMode.OwnerDrawFixed;
        apps.ItemHeight = Px(36);
        apps.DrawItem += DrawApp;
        apps.AccessibleName = "占用设备的程序";
        apps.SelectedIndexChanged += delegate {
            var p = apps.SelectedItem as Occupant;
            close.Enabled = !busy && p != null && p.CanClose;
            end.Enabled = !busy && p != null && p.CanEnd;
        };
        close.Text = "关闭应用并重试";
        end.Text = "强制结束…";
        retry.Text = "重试";
        cancel.Text = "取消";
        close.Click += delegate { Act(false); };
        end.Click += delegate { Act(true); };
        retry.Click += delegate { Start(null, false); };
        cancel.Click += delegate { Close(); };
        AcceptButton = retry;
        CancelButton = cancel;
        Controls.AddRange(new Control[] { title, info, reason, apps, hint, close, end, retry, cancel });
        motion.Tick += delegate { Invalidate(ring); };
        dismiss.Tick += delegate { dismiss.Stop(); Close(); };
        Shown += delegate { Start(null, false); };
        FormClosing += delegate(object sender, FormClosingEventArgs e) {
            if (busy && e.CloseReason == CloseReason.UserClosing) e.Cancel = true;
        };
        SetLayout(false);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (SystemInformation.HighContrast) return;
        int useDark = dark ? 1 : 0, caption = ColorTranslator.ToWin32(BackColor);
        DwmSetWindowAttribute(Handle, 20, ref useDark, 4);  // DWMWA_USE_IMMERSIVE_DARK_MODE
        DwmSetWindowAttribute(Handle, 35, ref caption, 4);  // DWMWA_CAPTION_COLOR
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { motion.Dispose(); dismiss.Dispose(); }
        base.Dispose(disposing);
        if (disposing) { body.Dispose(); heading.Dispose(); }
    }

    void SetLayout(bool details)
    {
        expanded = details;
        SuspendLayout();
        int width = details ? 488 : 386;
        int top = details ? 10 : 15;
        ring = new Rectangle(Px(24), Px(top + 8), Px(36), Px(36));
        Place(title, 77, top, width - 101, 28);
        Place(info, 77, top + 32, width - 101, 24);
        foreach (Control c in Controls)
            if (c != title && c != info) c.Visible = details;
        if (details)
        {
            int rows = Math.Min(apps.Items.Count, 3);
            int height = rows * 36;
            apps.Visible = close.Visible = end.Visible = rows != 0;
            if (rows > 0) Place(apps, 24, 132, 440, height);
            hint.Text = rows > 0 ? "请先保存文件。强制结束应用可能会丢失未保存的更改。"
                                 : "未检测到占用程序。请关闭相关文件，稍后重试。";
            Place(hint, 24, (rows > 0 ? 140 : 122) + height, 440, 32);
            footerTop = (rows > 0 ? 182 : 172) + height;
            Place(close, 24, footerTop + 18, 138, 34);
            Place(end, 170, footerTop + 18, 104, 34);
            Place(retry, 292, footerTop + 18, 82, 34);
            Place(cancel, 382, footerTop + 18, 82, 34);
        }
        ClientSize = new Size(Px(width), Px(details ? footerTop + 70 : 98));
        ResumeLayout();
        if (Visible) CenterToScreen();
        Invalidate();
    }

    void DrawApp(object sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= apps.Items.Count) return;
        bool active = (e.State & DrawItemState.Selected) != 0 && apps.Items[e.Index] is Occupant;
        using (var fill = new SolidBrush(active ? selected : surface)) e.Graphics.FillRectangle(fill, e.Bounds);
        if (active)
            using (var stripe = new SolidBrush(accent))
                e.Graphics.FillRectangle(stripe, 0, e.Bounds.Y + Px(8), Px(3), Px(20));
        var bounds = Rectangle.Inflate(e.Bounds, -Px(12), 0);
        var color = active && SystemInformation.HighContrast ? SystemColors.HighlightText : ForeColor;
        TextRenderer.DrawText(e.Graphics, apps.Items[e.Index].ToString(), body, bounds, color,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        if (SystemInformation.HighContrast) e.DrawFocusRectangle();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        if (expanded)
        {
            using (var brush = new SolidBrush(footer)) g.FillRectangle(brush, 0, Px(footerTop), ClientSize.Width, Px(70));
            using (var pen = new Pen(divider))
            {
                g.DrawLine(pen, 0, Px(footerTop), ClientSize.Width, Px(footerTop));
                if (apps.Visible) g.DrawRectangle(pen, Rectangle.Inflate(apps.Bounds, 1, 1));
            }
        }
        var status = busy ? accent : expanded ? Theme(0x9d5d00, 0xfce100, ForeColor) : Theme(0x0f7b0f, 0x6ccb5f, ForeColor);
        g.SmoothingMode = SmoothingMode.AntiAlias;
        g.TranslateTransform(ring.X, ring.Y);
        g.ScaleTransform(scale, scale);
        using (var pen = new Pen(status, 3) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
        {
            if (busy)
            {
                using (var track = new Pen(Color.FromArgb(40, status), 3)) g.DrawEllipse(track, 2, 2, 32, 32);
                float phase = (Environment.TickCount & 0x7fffffff) % 1600 / 1600f;
                float sweep = 146 - 106 * (float)Math.Cos(phase * Math.PI * 2);
                g.DrawArc(pen, 2, 2, 32, 32, phase * 720 - 90 - sweep / 2, sweep);
            }
            else
            {
                pen.Width = 2.5f;
                g.DrawEllipse(pen, 2, 2, 32, 32);
                if (expanded)
                {
                    g.DrawLine(pen, 18, 10, 18, 20);
                    g.DrawLine(pen, 18, 25, 18, 25.3f);
                }
                else g.DrawLines(pen, new[] { new Point(10, 18), new Point(16, 24), new Point(26, 13) });
            }
        }
    }

    sealed class DialogButton : Button
    {
        protected override void OnPaint(PaintEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnPaint(e); return; }
            var w = (EjectWindow)Parent;
            bool primary = this == w.retry;
            bool hover = Enabled && ClientRectangle.Contains(PointToClient(MousePosition));
            var fill = primary ? w.accent : w.surface;
            if (hover) fill = (MouseButtons & MouseButtons.Left) != 0 || primary ?
                ControlPaint.Dark(fill, 0.08f) : (w.dark ? Color.FromArgb(65,65,65) : Color.FromArgb(246,246,246));
            var g = e.Graphics;
            g.Clear(w.footer);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = w.Px(8);
            using (var path = new GraphicsPath())
            {
                path.AddArc(0, 0, d, d, 180, 90);
                path.AddArc(Width - d - 1, 0, d, d, 270, 90);
                path.AddArc(Width - d - 1, Height - d - 1, d, d, 0, 90);
                path.AddArc(0, Height - d - 1, d, d, 90, 90);
                path.CloseFigure();
                using (var brush = new SolidBrush(Enabled ? fill : w.BackColor)) g.FillPath(brush, path);
                using (var pen = new Pen(primary ? fill : w.Theme(0xd7d7d7, 0x464646, w.ForeColor))) g.DrawPath(pen, path);
            }
            Color text = !Enabled ? w.Theme(0x999999, 0x939393, w.ForeColor) :
                primary ? (w.dark ? Color.Black : Color.White) : w.ForeColor;
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, text,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -4, -4), text, fill);
        }
    }
}

internal sealed class TrayMenuStyle : ToolStripRenderer
{
    readonly bool dark = EjectWindow.DarkMode();
    Color Line { get { return dark ? Color.FromArgb(70,70,70) : Color.FromArgb(220,220,220); } }

    internal static void Apply(ContextMenuStrip menu)
    {
        if (SystemInformation.HighContrast)
        {
            menu.ResetBackColor();
            menu.ResetForeColor();
            menu.RenderMode = ToolStripRenderMode.System;
            return;
        }
        var theme = new TrayMenuStyle();
        menu.BackColor = theme.dark ? Color.FromArgb(43,43,43) : Color.FromArgb(249,249,249);
        menu.ForeColor = theme.dark ? Color.White : Color.FromArgb(26,26,26);
        menu.Renderer = theme;
        foreach (ToolStripItem item in menu.Items)
            if (item is ToolStripMenuItem) item.Padding = new Padding(4, 6, 12, 6);
    }

    protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
    {
        e.Graphics.Clear(e.ToolStrip.BackColor);
    }

    protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
    {
        if (!e.Item.Selected || !e.Item.Enabled) return;
        using (var brush = new SolidBrush(dark ? Color.FromArgb(64,64,64) : Color.FromArgb(231,231,231)))
            e.Graphics.FillRectangle(brush, 2, 1, e.Item.Width - 4, e.Item.Height - 2);
    }

    protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
    {
        var r = new Rectangle(e.TextRectangle.X, 0, e.Item.Width - e.TextRectangle.X - 10, e.Item.Height);
        TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, r,
            e.Item.Enabled ? e.ToolStrip.ForeColor : SystemColors.GrayText,
            TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.HidePrefix);
    }

    protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
    {
        var r = e.ImageRectangle;
        r.Y = e.Item.Height / 2 - 8;
        e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(e.ToolStrip.ForeColor, 1.8f))
            e.Graphics.DrawLines(pen, new[] { new Point(r.Left+2, r.Top+8), new Point(r.Left+6,r.Top+12), new Point(r.Left+14,r.Top+4) });
    }

    protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
    {
        using (var pen = new Pen(Line)) e.Graphics.DrawLine(pen, 6, e.Item.Height / 2, e.Item.Width - 6, e.Item.Height / 2);
    }

    protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
    {
        using (var pen = new Pen(Line)) e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
    }
}