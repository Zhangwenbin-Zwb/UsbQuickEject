using System;
using System.Collections.Generic;
using System.Management;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

// 默认只读。用户主动勾选菜单项时，才在当前用户的注册表中添加对应操作。
internal static class Integration
{
    const string Shell = @"Software\Classes\Drive\shell\UsbQuickEject";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string Name = "UsbQuickEject";

    [DllImport("shell32.dll")]
    static extern void SHChangeNotify(int evt, uint flags, IntPtr item1, IntPtr item2);

    static string DriveFilter()
    {
        var exclude = new List<string>();
        const string scope = @"root\Microsoft\Windows\Storage";
        using (var query = new ManagementObjectSearcher(scope, "SELECT Number FROM MSFT_Disk WHERE BusType <> 7"))
        using (var disks = query.Get())
        foreach (ManagementObject disk in disks)
        using (disk)
        using (var parts = new ManagementObjectSearcher(scope,
            "SELECT DriveLetter FROM MSFT_Partition WHERE DiskNumber=" + Convert.ToUInt32(disk["Number"])))
        using (var rows = parts.Get())
        foreach (ManagementObject row in rows)
        using (row)
        {
            string letter = Convert.ToString(row["DriveLetter"]).ToUpperInvariant();
            if (letter.Length == 1 && letter[0] >= 'A' && letter[0] <= 'Z')
                exclude.Add("System.ItemPathDisplay:~<\"" + letter + ":\"");
        }
        if (exclude.Count == 0) throw new InvalidOperationException("无法确定内置磁盘的盘符。");
        return "NOT (" + String.Join(" OR ", exclude) + ")";
    }

    internal static string Command(string path, bool shell)
    {
        return "\"" + path + "\"" + (shell ? " %1" : "");
    }

    // 测试传入独立的临时注册表根键，避免影响实际右键菜单和登录项。
    internal static string Current(RegistryKey root, bool shell)
    {
        using (var key = root.OpenSubKey(shell ? Shell : Run))
        {
            if (key == null) return null;
            if (!shell) return key.GetValue(Name) == null ? null : Convert.ToString(key.GetValue(Name));
            using (var child = key.OpenSubKey("command"))
                return child == null ? "" : Convert.ToString(child.GetValue(""));
        }
    }

    internal static void Set(RegistryKey root, string path, bool shell, bool enable)
    {
        string cmd = Command(path, shell);
        string old = Current(root, shell);
        if (old != null && !String.Equals(cmd, old, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("此选项已由其他副本使用，请先在原程序中取消勾选。");
        if (!enable && old == null) return;
        if (!shell)
        {
            using (var key = root.CreateSubKey(Run))
            {
                if (enable) key.SetValue(Name, cmd);
                else key.DeleteValue(Name, false);
            }
            return;
        }
        if (enable)
        {
            string filter = DriveFilter();
            using (var verb = root.CreateSubKey(Shell))
            {
                verb.SetValue("MUIVerb", "解除占用并弹出");
                verb.SetValue("Icon", "\"" + path + "\",0");
                verb.SetValue("MultiSelectModel", "Single");
                verb.SetValue("AppliesTo", filter);
                using (var child = verb.CreateSubKey("command")) child.SetValue("", cmd);
            }
        }
        else
        {
            root.DeleteSubKey(Shell + @"\command", false);
            root.DeleteSubKey(Shell, false);
        }
        if (root == Registry.CurrentUser)
            SHChangeNotify(0x08000000, 0, IntPtr.Zero, IntPtr.Zero);
    }

    internal static ToolStripMenuItem Option(bool shell)
    {
        var item = new ToolStripMenuItem(shell ? "添加到驱动器右键菜单" : "登录时启动");
        string exe = Application.ExecutablePath;
        try
        {
            item.Checked = String.Equals(Current(Registry.CurrentUser, shell), Command(exe, shell),
                                         StringComparison.OrdinalIgnoreCase);
        }
        catch (UnauthorizedAccessException) { item.Enabled = false; }
        item.Click += delegate
        {
            try { Set(Registry.CurrentUser, exe, shell, !item.Checked); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "USB 安全弹出", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
        };
        return item;
    }
}