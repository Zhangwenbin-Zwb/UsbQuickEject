using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows.Forms;

internal sealed partial class EjectWindow : Form
{
    readonly string root;
    Device disk;
    bool busy, saveBlocked;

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
        saveBlocked = false;
        title.Text = "正在检查 " + root[0] + " 盘的文档";
        info.Text = "保存并关闭文档后再弹出，请勿拔线。";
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

    void Status(string text, string detail)
    {
        BeginInvoke(new Action(delegate { title.Text = text; info.Text = detail; }));
    }

    List<Occupant> Attempt(Occupant selected, bool force)
    {
        disk.Validate();
        int count;
        try
        {
            count = OfficeFiles.Prepare(root, disk.ValidateFile);
        }
        catch (Exception ex)
        {
            saveBlocked = true;
            disk.LastError = ex is InvalidOperationException ? ex.Message :
                "文档应用未能确认保存或关闭。请检查保存提示后重试。";
            return new List<Occupant>();
        }

        string progress = "正在安全弹出 " + root[0] + " 盘";
        Status(progress, count > 0 ? "已确认保存并关闭 " + count + " 份文档，请勿拔线。" : "请勿拔出设备。");
        DateTime first = DateTime.UtcNow;
        if (disk.Eject()) return null;
        disk.Validate();
        try { Occupant.LeaveExplorer(root); }
        catch (System.Runtime.InteropServices.COMException) { }

        Thread.Sleep(500);
        var previous = Blockers(first);
        if (selected != null)
        {
            // 手动操作也要从本次新事件重新核实对象，不采信历史列表。
            var current = previous.Find(selected.SameProcess);
            if (current != null)
            {
                disk.Validate();
                current.Release(force);
            }
        }

        var requested = new HashSet<int>();
        int[] delays = { 200, 600, 1200 };
        for (int retryIndex = 0; retryIndex < delays.Length; retryIndex++)
        {
            Thread.Sleep(delays[retryIndex]);
            DateTime since = DateTime.UtcNow;
            if (disk.Eject()) return null;
            Thread.Sleep(500);
            var current = Blockers(since);
            if (selected == null && retryIndex < delays.Length - 1)
            {
                foreach (var app in current)
                {
                    if (!app.CanRequestExit(previous.Find(app.SameProcess)) || !requested.Add(app.Pid)) continue;
                    disk.Validate();
                    Status("正在请求应用退出", "如有保存提示，请先在 " + app.Name + " 中处理。");
                    app.Release(false);
                }
            }
            previous = current;
        }
        // 事件日志可能晚于弹出请求到达。仅用于展示，操作前仍需本轮新证据。
        if (previous.Count != 0) return previous;
        return Blockers(first);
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

        title.Text = saveBlocked ? "文档尚未安全关闭" : "暂时无法弹出 " + root[0] + " 盘";
        info.Text = disk.Model + "  ·  请勿拔出设备";
        reason.Text = disk.LastError;
        apps.Items.Clear();
        close.Enabled = end.Enabled = false;
        foreach (var item in items) apps.Items.Add(item);
        if (items.Count == 1) apps.SelectedIndex = 0;
        SetLayout(true);
        if (saveBlocked) hint.Text = "请保存并关闭目标盘上的文件，再点“重试”。";
        else if (items.Exists(o => o.DocumentHost))
            hint.Text = "请检查文档的保存提示。为保护其他文件，不会结束办公软件。";
        Activate();
        retry.Focus();
    }
}
