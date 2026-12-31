using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class EjectWindow : Form
{
    readonly string root;
    Device disk;
    bool busy;

    [STAThread]
    static int Main(string[] args)
    {
        Environment.CurrentDirectory = AppDomain.CurrentDomain.BaseDirectory;
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        if (args.Length == 0) return Tray.Run();
        if (args.Length == 1 && args[0] == "--exit-tray") { DriveListener.StopTray(); return 0; }
        string path;
        try { path = Device.ParseRoot(args.Length == 1 ? args[0] : null); }
        catch (ArgumentException ex)
        {
            MessageBox.Show(ex.Message, "USB 安全弹出", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return 2;
        }

        bool first;
        using (var mutex = new Mutex(false, @"Local\UsbQuickEject_" + path[0], out first))
        {
            if (!first) return 3;
            using (var window = new EjectWindow(path)) Application.Run(window);
        }
        return 0;
    }

    internal static void FromTray(Device target)
    {
        bool first;
        using (var mutex = new Mutex(false, @"Local\UsbQuickEject_" + target.Root[0], out first))
        {
            if (!first) return;
            // 保留菜单打开时的设备身份。点击后 Validate 会再次核对卷，避免盘符被复用。
            using (var window = new EjectWindow(target.Root) { disk = target }) window.ShowDialog();
        }
    }

    void Act(bool force)
    {
        var app = apps.SelectedItem as Occupant;
        if (app == null || busy) return;
        if (force && MessageBox.Show(this, "确定要强制结束 " + app.Name + "（PID " + app.Pid + "）并重试吗？\n\n"
                + "这会终止整个进程。其他打开的文件也可能丢失修改，正在写入的数据可能损坏。",
                "确认强制结束", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2)
                != DialogResult.Yes) return;
        Start(app, force);
    }

    void Start(Occupant selected, bool force)
    {
        if (busy) return;
        busy = true;
        title.Text = "正在弹出 " + root[0] + " 盘";
        info.Text = "正在检查文件占用，请勿拔出设备。";
        SetLayout(false);
        if (SystemInformation.UIEffectsEnabled) motion.Start();
        var worker = new Thread(delegate()
        {
            try
            {
                if (disk == null) disk = Device.Open(root);
                var items = Attempt(selected, force);
                BeginInvoke(new Action(delegate { Complete(items); }));
            }
            catch (Exception ex)
            {
                BeginInvoke(new Action(delegate {
                    busy = false;
                    motion.Stop();
                    Hide();
                    MessageBox.Show(ex.Message + "\n\n未确认弹出成功，请勿直接拔线。", Text,
                                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Close();
                }));
            }
        });
        worker.IsBackground = true;
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    List<Occupant> Blockers(DateTime since)
    {
        try { return Occupant.Read(disk, since); }
        catch (System.Diagnostics.Eventing.Reader.EventLogException) { }
        catch (UnauthorizedAccessException) { }
        disk.LastError += "\n无法读取系统事件，请手动关闭占用程序后重试。";
        return new List<Occupant>();
    }

    List<Occupant> Attempt(Occupant selected, bool force)
    {
        DateTime since = DateTime.UtcNow;
        if (disk.Eject()) return null;
        disk.Validate();
        try { Occupant.LeaveExplorer(root); }
        catch (System.Runtime.InteropServices.COMException) { }

        // 先重试弹出。只在新事件仍明确指向用户所选进程时才发送退出请求。
        if (selected != null)
        {
            Thread.Sleep(400);
            foreach (var app in Blockers(since))
            {
                if (app.Pid != selected.Pid || app.Start != selected.Start) continue;
                disk.Validate();
                app.Release(force);
                break;
            }
        }
        foreach (int pause in new[] { 450, 1000, 1500 })
        {
            Thread.Sleep(pause);
            since = DateTime.UtcNow;
            if (disk.Eject()) return null;
        }
        Thread.Sleep(450);
        return Blockers(since);
    }

    void Complete(List<Occupant> items)
    {
        busy = false;
        motion.Stop();
        Invalidate(ring);
        if (items == null)
        {
            title.Text = root[0] + " 盘已安全弹出";
            info.Text = "现在可以拔出 " + disk.Model + "。";
            dismiss.Start();
            return;
        }

        title.Text = "暂时无法弹出 " + root[0] + " 盘";
        info.Text = disk.Model + "  ·  请勿拔出设备";
        reason.Text = disk.LastError;
        apps.Items.Clear();
        close.Enabled = end.Enabled = false;
        foreach (var item in items) apps.Items.Add(item);
        if (items.Count == 1) apps.SelectedIndex = 0;
        SetLayout(true);
        Activate();
        retry.Focus();
    }
}