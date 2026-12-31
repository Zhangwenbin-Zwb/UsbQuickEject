using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

// Windows 11 的整卷进程查询可能返回无关进程，只采信本次弹出、同一设备的 225 事件。
internal sealed class Occupant
{
    internal int Pid;
    internal string Name;
    internal DateTime Start;
    internal bool CanClose, CanEnd;

    public override string ToString()
    {
        return Name + "   ·   PID " + Pid + (CanEnd ? "" : "   ·   仅提示");
    }

    internal static bool Matches(string usbId, string diskId, string instance)
    {
        return !String.IsNullOrEmpty(instance) &&
               (String.Equals(instance, usbId, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(instance, diskId, StringComparison.OrdinalIgnoreCase));
    }

    internal static List<Occupant> Read(Device disk, DateTime since)
    {
        var result = new List<Occupant>();
        var seen = new HashSet<int>();
        string time = since.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
        string query = "*[System[Provider[@Name='Microsoft-Windows-Kernel-PnP'] and EventID=225"
                     + " and TimeCreated[@SystemTime >= '" + time + "']]]";
        using (var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query)
                                                { ReverseDirection = true }))
        {
            for (int i = 0; i < 100; i++)
            using (var record = reader.ReadEvent())
            {
                if (record == null) break;
                var fields = record.Properties;
                if (fields.Count < 5 || !Matches(disk.UsbId, disk.DiskId, fields[4].Value as string)) continue;
                int pid = Convert.ToInt32(fields[0].Value);
                if (pid <= 0 || !seen.Add(pid)) continue;
                string name = Path.GetFileName(Convert.ToString(fields[2].Value));
                if (pid == 4) { result.Add(new Occupant { Pid = pid, Name = "System" }); continue; }
                try
                {
                    using (var process = Process.GetProcessById(pid))
                    {
                        if (!String.Equals(process.ProcessName, Path.GetFileNameWithoutExtension(name),
                                           StringComparison.OrdinalIgnoreCase)) continue;
                        var item = new Occupant { Pid = pid, Name = name };
                        result.Add(item);
                        item.Start = process.StartTime.ToUniversalTime();
                        if (item.Start > since || item.DocumentHost || !item.Allowed(process)) continue;
                        item.CanClose = process.MainWindowHandle != IntPtr.Zero;
                        item.CanEnd = true;
                    }
                }
                catch (ArgumentException) { }  // 已退出
                catch (InvalidOperationException) { }
                catch (System.ComponentModel.Win32Exception) { } // 无权访问的进程不提供关闭操作
            }
        }
        return result;
    }

    [DllImport("kernel32.dll")]
    static extern bool IsProcessCritical(IntPtr process, out bool critical);

    bool Allowed(Process p)
    {
        using (var self = Process.GetCurrentProcess())
            if (p.Id == self.Id || p.SessionId == 0 || p.SessionId != self.SessionId) return false;
        bool critical;
        if (!IsProcessCritical(p.Handle, out critical) || critical) return false;
        string path = p.MainModule.FileName;
        return !String.IsNullOrEmpty(path) &&
               !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + @"\",
                                StringComparison.OrdinalIgnoreCase)
               && !String.Equals(p.ProcessName, "explorer", StringComparison.OrdinalIgnoreCase);
    }

    internal bool DocumentHost
    {
        get
        {
            switch (Path.GetFileNameWithoutExtension(Name).ToLowerInvariant())
            {
                case "wps": case "et": case "wpp": case "wpspdf":
                case "winword": case "excel": case "powerpnt": return true;
                default: return false;
            }
        }
    }

    internal bool SameProcess(Occupant other)
    {
        return other != null && Pid == other.Pid && Start != default(DateTime) && Start == other.Start
            && String.Equals(Name, other.Name, StringComparison.OrdinalIgnoreCase);
    }

    // 仅对连续两次阻止同一设备的普通桌面应用发送一次关闭请求。
    // Office 宿主可能同时打开其他磁盘的文档，禁止结束整个宿主。
    internal bool CanRequestExit(Occupant previous)
    {
        return SameProcess(previous) && !DocumentHost && CanClose && CanEnd;
    }

    internal bool Release(bool force)
    {
        if (!CanEnd || DocumentHost || (!force && !CanClose)) return false;
        try
        {
            using (var p = Process.GetProcessById(Pid))
            {
                if (!Allowed(p) || p.StartTime.ToUniversalTime() != Start ||
                    !String.Equals(p.ProcessName, Path.GetFileNameWithoutExtension(Name), StringComparison.OrdinalIgnoreCase))
                    return false;
                if (!force) return p.CloseMainWindow();
                p.Kill();
                return true;
            }
        }
        catch (ArgumentException) { return false; }
        catch (InvalidOperationException) { return false; }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }

    internal static bool OnDrive(string root, string path)
    {
        return path != null && path.StartsWith(root, StringComparison.OrdinalIgnoreCase);
    }

    internal static void LeaveExplorer(string root)
    {
        // 只让正在浏览目标盘的资源管理器窗口退回“此电脑”，不退出 Explorer。
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
        foreach (dynamic window in shell.Windows())
        {
            try
            {
                if (!String.Equals(Path.GetFileName((string)window.FullName), "explorer.exe",
                                   StringComparison.OrdinalIgnoreCase)) continue;
                string path = window.Document.Folder.Self.Path;
                if (OnDrive(root, path)) window.Navigate2("shell:MyComputerFolder");
            }
            catch (COMException) { }
            catch (Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
        }
    }
}
