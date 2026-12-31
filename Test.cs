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