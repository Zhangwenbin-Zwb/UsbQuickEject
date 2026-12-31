using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

internal static class Tray
{
    [DllImport("user32.dll")]
    static extern bool DestroyIcon(IntPtr icon);
    [DllImport("user32.dll")]
    static extern bool SetForegroundWindow(IntPtr hwnd);

    // 独立的蓝绿色弹出键，和系统的白色 USB 图标区分开。
    internal static Icon MakeIcon()
    {
        using (var bitmap = new Bitmap(32, 32))
        using (var g = Graphics.FromImage(bitmap))
        using (var fill = new LinearGradientBrush(new Rectangle(0, 0, 32, 32),
                                                  Color.FromArgb(0, 183, 160), Color.FromArgb(0, 104, 168), 70f))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.FillEllipse(fill, 0, 0, 32, 32);
            g.FillPolygon(Brushes.White, new[] { new Point(16, 6), new Point(26, 18), new Point(6, 18) });
            g.FillRectangle(Brushes.White, 7, 21, 18, 4);
            IntPtr handle = bitmap.GetHicon();
            try { return (Icon)Icon.FromHandle(handle).Clone(); }
            finally { DestroyIcon(handle); }
        }
    }

    internal static List<Device> FindDevices()
    {
        var devices = new List<Device>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            try
            {
                if (drive.DriveType != DriveType.Removable && drive.DriveType != DriveType.Fixed) continue;
                devices.Add(Device.Open(drive.Name));
            }
            catch (InvalidOperationException) { } // 非 USB 或不能单独弹出的设备
            catch (IOException) { } // 扫描期间拔出
            catch (UnauthorizedAccessException) { }
            catch (ManagementException) { }
            catch (COMException) { }
        }
        return devices;
    }

    internal static void FillMenu(ContextMenuStrip menu, List<Device> devices, Action<Device> select)
    {
        while (menu.Items.Count != 0) menu.Items[0].Dispose();
        if (devices.Count == 0) menu.Items.Add("未发现可弹出的 USB 盘").Enabled = false;
        foreach (var disk in devices)
        {
            var target = disk;
            string label = target.Root.Substring(0, 2) + "  " + target.Model.Replace("&", "&&");
            menu.Items.Add("解除占用并弹出    " + label, null, delegate { select(target); });
        }
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(Integration.Option(true));
        menu.Items.Add(Integration.Option(false));
        menu.Items.Add("退出托盘", null, delegate { Application.ExitThread(); });
        TrayMenuStyle.Apply(menu);
    }

    internal static void UpdateVisibility(NotifyIcon icon, ContextMenuStrip menu, int count)
    {
        if (count == 0 && menu.Visible) menu.Close();
        icon.Visible = count > 0;
    }

    internal static int Run()
    {
        bool first;
        using (var mutex = new Mutex(false, @"Local\" + DriveListener.Title, out first))
        {
            if (!first) { DriveListener.ShowMenu(); return 0; }
            using (var icon = MakeIcon())
            using (var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true })
            using (var tray = new NotifyIcon { Icon = icon, Text = "USB 安全弹出 · 解除占用并弹出", ContextMenuStrip = menu })
            {
                menu.Items.Add("正在读取 USB 盘…");
                menu.Opening += delegate(object sender, System.ComponentModel.CancelEventArgs e)
                {
                    if (Application.OpenForms.Count != 0) { e.Cancel = true; return; }
                    FillMenu(menu, FindDevices(), EjectWindow.FromTray);
                };
                Action show = delegate
                {
                    if (menu.Visible || Application.OpenForms.Count != 0) return;
                    menu.Show(Cursor.Position);
                    if (menu.Visible) SetForegroundWindow(menu.Handle);
                };
                tray.MouseClick += delegate(object sender, MouseEventArgs e)
                {
                    if (e.Button == MouseButtons.Left) show();
                };
                using (var listener = new DriveListener(delegate {
                    UpdateVisibility(tray, menu, FindDevices().Count);
                }, show))
                    Application.Run();
                tray.Visible = false;
            }
        }
        return 0;
    }
}

// 隐藏的顶层窗口接收 Windows 设备广播，不依赖托盘图标是否可见。
internal sealed class DriveListener : NativeWindow, IDisposable
{
    // 不同解压目录各自管理托盘，退出时不会误关另一份程序。
    internal static readonly string Title = InstanceName(Application.ExecutablePath);
    const int MenuMessage = 0x8000 + 42;
    readonly Action show;

    internal static string InstanceName(string path)
    {
        using (var hash = System.Security.Cryptography.SHA256.Create())
            return "UsbQuickEject." + BitConverter.ToString(hash.ComputeHash(
                System.Text.Encoding.UTF8.GetBytes(path.ToUpperInvariant())));
    }
    const int StopMessage = 0x8000 + 41;
    readonly System.Windows.Forms.Timer timer = new System.Windows.Forms.Timer();

    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr FindWindow(string className, string caption);
    [DllImport("user32.dll")]
    static extern bool PostMessage(IntPtr hwnd, int message, IntPtr w, IntPtr l);

    internal static void StopTray()
    {
        IntPtr hwnd = FindWindow(null, Title);
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, StopMessage, IntPtr.Zero, IntPtr.Zero);
    }

    internal static void ShowMenu()
    {
        IntPtr hwnd = FindWindow(null, Title);
        if (hwnd != IntPtr.Zero) PostMessage(hwnd, MenuMessage, IntPtr.Zero, IntPtr.Zero);
    }

    internal DriveListener(Action update, Action showMenu = null)
    {
        show = showMenu;
        CreateHandle(new CreateParams { Caption = Title });
        timer.Tick += delegate
        {
            timer.Stop();
            // 设备到达时，盘符和 WMI 信息有时还没准备好。仅追加一次延时检查。
            if (timer.Interval == 350) { timer.Interval = 2400; timer.Start(); }
            update();
        };
        Schedule();
    }

    void Schedule()
    {
        timer.Stop();
        timer.Interval = 350;
        timer.Start();
    }

    protected override void WndProc(ref Message m)
    {
        const int WM_DEVICECHANGE = 0x219, WM_POWERBROADCAST = 0x218;
        const int DBT_DEVNODES_CHANGED = 7, DBT_DEVICEARRIVAL = 0x8000, DBT_DEVICEREMOVECOMPLETE = 0x8004;
        int kind = unchecked((int)m.WParam.ToInt64());
        if ((m.Msg == WM_DEVICECHANGE && (kind == DBT_DEVNODES_CHANGED || kind == DBT_DEVICEARRIVAL ||
                                         kind == DBT_DEVICEREMOVECOMPLETE)) ||
            (m.Msg == WM_POWERBROADCAST && kind == 18)) Schedule();
        if (m.Msg == MenuMessage && show != null) { show(); return; }
        if (m.Msg == StopMessage && Application.OpenForms.Count == 0) Application.ExitThread();
        else base.WndProc(ref m);
    }

    public void Dispose()
    {
        timer.Dispose();
        DestroyHandle();
    }
}