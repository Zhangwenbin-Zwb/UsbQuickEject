using System;
using System.IO;
using System.Linq;

internal static class Tests
{
    static int passed;

    static void Check(bool ok, string reason)
    {
        if (!ok) throw new Exception("FAIL: " + reason);
        Console.WriteLine("PASS: " + reason);
        passed++;
    }

    static bool Rejects<T>(Action run) where T : Exception
    {
        try { run(); } catch (T) { return true; }
        return false;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

    static void TestDetection()
    {
        // 只给测试进程自己的隐藏窗口发消息，不动实际设备或生产托盘。
        int count = 0, updates = 0;
        using (var icon = new System.Windows.Forms.NotifyIcon())
        using (var menu = new System.Windows.Forms.ContextMenuStrip())
        using (var monitor = new DriveListener(delegate {
            Tray.UpdateVisibility(icon, menu, count);
            updates++;
        }))
        {
            Action<int, int, string> step = (message, number, name) =>
            {
                int before = updates;
                count = number;
                if (message != 0) SendMessage(monitor.Handle, 0x219, new IntPtr(message), IntPtr.Zero);
                var watch = System.Diagnostics.Stopwatch.StartNew();
                while (updates == before && watch.ElapsedMilliseconds < 2500)
                {
                    System.Windows.Forms.Application.DoEvents();
                    System.Threading.Thread.Sleep(10);
                }
                Check(updates > before && icon.Visible == (number > 0), name);
            };
            step(0, 0, "empty startup hides tray");
            step(0x8000, 1, "USB arrival shows tray");
            step(0x8000, 2, "second disk leaves tray visible");
            step(0x8004, 1, "one remaining disk keeps tray");
            step(0x8004, 0, "last removal hides tray");
            step(7, 1, "reconnect restores tray");
        }
    }

    static void TestPortable()
    {
        string dir = Path.Combine(Path.GetTempPath(), "USB 便携版");
        string exe = Path.Combine(dir, "UsbQuickEject.exe");
        string other = Path.Combine(dir, "Other.exe");
        Check(DriveListener.InstanceName(exe) != DriveListener.InstanceName(other), "isolated tray instances");
        Check(DriveListener.InstanceName(exe) == DriveListener.InstanceName(exe.ToUpperInvariant()), "case-insensitive path");
        string test = @"Software\UsbQuickEject-Test-" + Guid.NewGuid().ToString("N");
        var hive = Microsoft.Win32.Registry.CurrentUser;
        try
        {
            using (var root = hive.CreateSubKey(test))
            foreach (bool shell in new[] { false, true })
            {
                string kind = shell ? "verb" : "startup";
                Check(Integration.Current(root, shell) == null, kind + " default off");
                Integration.Set(root, exe, shell, true);
                Check(Integration.Current(root, shell) == "\"" + exe + "\"" + (shell ? " %1" : ""), kind + " paths");
                Check(Rejects<InvalidOperationException>(() => Integration.Set(root, other, shell, true)), kind + " conflict");
                Check(Rejects<InvalidOperationException>(() => Integration.Set(root, other, shell, false)), kind + " keep other copy");
                Integration.Set(root, exe, shell, false);
                Check(Integration.Current(root, shell) == null, kind + " removed");
            }
        }
        finally { hive.DeleteSubKeyTree(test, false); }
    }

    // 用替身记录调用顺序，常规测试绝不接管真实 Office 会话。
    internal sealed class FakeDocument
    {
        public string FullName { get; set; }
        public bool Saved { get; set; }
        public bool ReadOnly { get; set; }
        public FakeDocument Application { get { return this; } }
        public int BackgroundSavingStatus { get { return 0; } }
        internal bool RefuseSave, Closed;
        internal int Saves;
        internal Action BeforeClose;
        public void Save() { Saves++; Saved = !RefuseSave; }
        public void Close()
        {
            if (BeforeClose != null) BeforeClose();
            if (!Saved) throw new Exception("Tried to discard changes");
            Closed = true;
        }
    }

    static void TestSaveFirst()
    {
        string folder = Path.Combine(Path.GetTempPath(), "UsbQuickEject-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        string root = folder + Path.DirectorySeparatorChar;
        string word = Path.Combine(root, "document.docx"), sheet = Path.Combine(root, "sheet.xlsx");
        Action<string> validate = file => {
            if (file != word && file != sheet) throw new Exception("Wrong drive");
        };
        try
        {
            File.WriteAllText(word, "sample");
            File.WriteAllText(sheet, "sample");
            var a = new FakeDocument { FullName = word };
            var b = new FakeDocument { FullName = sheet };
            var other = new FakeDocument { FullName = folder + "-elsewhere\\other.docx" };
            a.BeforeClose = () => Check(b.Saved, "all saves before any close");
            int count = OfficeFiles.SaveAndClose(new object[] { a, b, other }, root, validate);
            Check(count == 2 && a.Closed && b.Closed && a.Saves == 1 && b.Saves == 1, "save then close");
            Check(!other.Closed && other.Saves == 0, "unrelated file untouched");
            Check(!OfficeFiles.OnTarget(root, root + @"..\other.docx"), "reject parent traversal");
            var clean = new FakeDocument { FullName = word, Saved = true, ReadOnly = true };
            OfficeFiles.SaveAndClose(new object[] { clean }, root, validate);
            Check(clean.Closed && clean.Saves == 0, "clean files are never rewritten");
            var pending = new FakeDocument { FullName = word };
            var blocked = new FakeDocument { FullName = sheet, ReadOnly = true };
            Check(Rejects<InvalidOperationException>(() =>
                OfficeFiles.SaveAndClose(new object[] { pending, blocked }, root, validate))
                && blocked.Saves == 0 && !blocked.Closed && !pending.Closed, "read-only unsaved file blocks close");
            blocked.ReadOnly = false;
            blocked.RefuseSave = true;
            Check(Rejects<InvalidOperationException>(() =>
                OfficeFiles.SaveAndClose(new object[] { blocked }, root, validate))
                && blocked.Saves == 1 && !blocked.Closed, "cancelled save keeps file open");
            var changing = new FakeDocument { FullName = word, Saved = true };
            int checks = 0;
            Check(Rejects<InvalidOperationException>(() =>
                OfficeFiles.SaveAndClose(new object[] { changing }, root, file => {
                    if (++checks == 2) changing.Saved = false;
                })) && !changing.Closed, "detect edits made after saving");
            var swapped = new FakeDocument { FullName = word };
            Check(Rejects<InvalidOperationException>(() =>
                OfficeFiles.SaveAndClose(new object[] { swapped }, root, file => { throw new InvalidOperationException(); }))
                && swapped.Saves == 0 && !swapped.Closed, "validate volume before writing");
            File.Delete(word);
            Check(Rejects<InvalidOperationException>(() =>
                OfficeFiles.SaveAndClose(new object[] { swapped }, root, validate)) &&
                swapped.Saves == 0 && !swapped.Closed, "never recreate missing document");
        }
        finally
        {
            File.Delete(word);
            File.Delete(sheet);
            Directory.Delete(folder, false);
        }

        var start = DateTime.UtcNow;
        var app = new Occupant { Pid = 321, Name = "viewer.exe", Start = start, CanClose = true, CanEnd = true };
        var prior = new Occupant { Pid = 321, Name = "viewer.exe", Start = start };
        Check(app.CanRequestExit(prior) && !app.CanRequestExit(null), "requires consecutive vetoes");
        prior.Start = start.AddSeconds(-1);
        Check(!app.CanRequestExit(prior), "ignore reused PID");
        app.Name = "wps.exe";
        Check(!app.CanRequestExit(app) && !app.Release(true), "never kill WPS host");
        app.Name = "POWERPNT.EXE";
        Check(!app.CanRequestExit(app), "never auto-close shared Office process");
    }

    // 只读验证。可选参数为一个实际 USB 盘符，不发送弹出请求，不关闭进程。
    [STAThread]
    static void Main(string[] args)
    {
        Check(Device.ParseRoot("e:") == @"E:\" && Device.ParseRoot(@"E:\") == @"E:\", "drive roots");
        foreach (string s in new[] { "", "E", "E:sub", @"E:\dir", @"\\host\share", "1:", "E:\n", @"\\.\PhysicalDrive0" })
            Check(Rejects<ArgumentException>(() => Device.ParseRoot(s)), "invalid path " + s.Trim());
        Check(Occupant.OnDrive(@"E:\", @"e:\folder") && !Occupant.OnDrive(@"E:\", @"D:\E") &&
              !Occupant.OnDrive(@"E:\", "E:other"), "Explorer drive boundary");
        Check(Occupant.Matches("USB1", "DISK1", "usb1") && Occupant.Matches("USB1", "DISK1", "disk1")
              && !Occupant.Matches("USB1", "DISK1", "USB10") && !Occupant.Matches("USB1", "DISK1", null),
              "exact device event matching");
        string system = Path.GetPathRoot(Environment.SystemDirectory);
        Check(Rejects<InvalidOperationException>(() => Device.Open(system)), "reject system disk");
        TestDetection();
        TestPortable();
        TestSaveFirst();
        var drives = Tray.FindDevices();
        Check(!drives.Any(d => d.Root == system), "tray excludes system disk");
        using (var icon = Tray.MakeIcon()) Check(icon.Handle != IntPtr.Zero, "tray icon");
        using (var menu = new System.Windows.Forms.ContextMenuStrip())
        {
            Device chosen = null;
            Action<Device> pick = d => chosen = d;
            Tray.FillMenu(menu, new System.Collections.Generic.List<Device>(), pick);
            Check(menu.Items.Count == 5 && !menu.Items[0].Enabled, "no drives");
            var one = new Device { Root = @"V:\", Model = "USB A" };
            var two = new Device { Root = @"W:\", Model = "USB B" };
            Tray.FillMenu(menu, new System.Collections.Generic.List<Device> { one, two }, pick);
            Check(menu.Items.Count == 6 && chosen == null, "opening menu never ejects");
            menu.Items[1].PerformClick();
            Check(chosen == two, "second device dispatch");
            menu.Items[0].PerformClick();
            Check(chosen == one, "first device dispatch");
            Tray.FillMenu(menu, drives, pick);
            foreach (var item in drives) Console.WriteLine("USB: " + item.Root + " " + item.Model);
        }
        if (args.Length == 1)
        {
            var disk = Device.Open(args[0]);
            Check(disk.UsbId.StartsWith(@"USB\", StringComparison.OrdinalIgnoreCase), disk.Model);
            Check(drives.Count(d => d.UsbId == disk.UsbId && d.Volume == disk.Volume) == 1, "connected disk appears once");
            string old = disk.Volume;
            disk.Volume = "simulated-previous-volume";
            Check(Rejects<InvalidOperationException>(() => disk.Validate()), "drive letter reuse");
            disk.Volume = old;
            disk.Validate();
            Check(!Occupant.Read(disk, DateTime.UtcNow.AddMinutes(1)).Any(), "ignore old events");
        }
        Console.WriteLine("{0} tests passed", passed);
    }
}
