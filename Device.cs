using System;
using System.IO;
using System.Management;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

internal sealed class Device
{
    internal string Root, Volume, DiskId, UsbId, Model;
    internal uint Number;
    internal string LastError;

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern bool GetVolumeNameForVolumeMountPoint(string path, StringBuilder name, int size);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security,
                                           uint creation, uint flags, IntPtr template);
    [DllImport("kernel32.dll", CharSet=CharSet.Unicode)]
    static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint length, uint flags);
    [DllImport("kernel32.dll")]
    static extern bool DeviceIoControl(SafeFileHandle file, uint code, byte[] input, int inputSize,
                                       [Out] byte[] result, int size, out int returned, IntPtr overlapped);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Locate_DevNodeW(out uint node, string id, uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_Parent(out uint parent, uint node, uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_Child(out uint child, uint node, uint flags);
    [DllImport("cfgmgr32.dll")]
    static extern uint CM_Get_Sibling(out uint sibling, uint node, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Get_Device_IDW(uint node, StringBuilder id, int length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Get_DevNode_Registry_PropertyW(uint node, uint property, out uint type,
                                                         byte[] buffer, ref uint length, uint flags);
    [DllImport("cfgmgr32.dll", CharSet=CharSet.Unicode)]
    static extern uint CM_Request_Device_EjectW(uint node, out int veto, StringBuilder name, int length, uint flags);

    static void Require(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }

    internal static string ParseRoot(string arg)
    {
        if (arg == null || !System.Text.RegularExpressions.Regex.IsMatch(arg, @"\A[a-zA-Z]:\\?\z"))
            throw new ArgumentException("请在“此电脑”里右键点击要弹出的 USB 盘。");
        return char.ToUpperInvariant(arg[0]) + @":\";
    }

    static string GetVolume(string root)
    {
        var guid = new StringBuilder(100);
        Require(GetVolumeNameForVolumeMountPoint(root, guid, guid.Capacity),
                "无法识别这个卷。请检查硬盘是否仍连接、已解锁并分配了盘符。");
        return guid.ToString();
    }

    // 只读查询卷对应的磁盘号和总线。返回前关闭句柄，避免自己阻塞弹出。
    internal static uint UsbNumber(string root)
    {
        using (var h = CreateFile(@"\\.\" + root.Substring(0, 2), 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            int size;
            var data = new byte[1024];
            Require(!h.IsInvalid &&
                    DeviceIoControl(h, 0x2D1400, new byte[12], 12, data, data.Length, out size, IntPtr.Zero)
                    && size >= 32 && BitConverter.ToUInt32(data, 28) == 7,
                    "只支持 USB 存储设备。未对 " + root + " 执行操作。");
            Require(DeviceIoControl(h, 0x2D1080, null, 0, data, data.Length, out size, IntPtr.Zero)
                    && size >= 12 && BitConverter.ToUInt32(data, 0) == 7, "无法确认 USB 磁盘编号。");
            return BitConverter.ToUInt32(data, 4);
        }
    }

    static string Id(uint node)
    {
        var id = new StringBuilder(256);
        Require(CM_Get_Device_IDW(node, id, id.Capacity, 0) == 0, "无法读取设备标识。");
        return id.ToString();
    }

    static string Service(uint node)
    {
        uint type, length = 512;
        byte[] data = new byte[length];
        Require(CM_Get_DevNode_Registry_PropertyW(node, 5, out type, data, ref length, 0) == 0 && type == 1,
                "无法确认设备使用的驱动程序。");
        return Encoding.Unicode.GetString(data, 0, (int)length).TrimEnd('\0').ToUpperInvariant();
    }

    // 只定位直属 USB 存储控制器，不向上查找 USB 集线器。WD 的 SES 外壳节点不是另一块盘。
    uint Controller()
    {
        uint disk, parent = 0;
        Require(CM_Locate_DevNodeW(out disk, DiskId, 0) == 0 && CM_Get_Parent(out parent, disk, 0) == 0,
                "磁盘已断开或设备信息已改变。");
        string parentId = Id(parent);
        string service = Service(parent);
        Require(parentId.StartsWith(@"USB\VID_", StringComparison.OrdinalIgnoreCase)
                && (service == "USBSTOR" || service == "UASPSTOR"), "无法单独弹出此设备，已保留连接。");
        Require(UsbId == null || UsbId == parentId, "USB 设备已更换，操作已取消。");
        UsbId = parentId;
        uint child;
        Require(CM_Get_Child(out child, parent, 0) == 0, "无法验证 USB 子设备。");
        while (true)
        {
            if (child != disk)
                Require(Id(child).StartsWith(@"SCSI\Enclosure", StringComparison.OrdinalIgnoreCase)
                        || Id(child).StartsWith(@"USBSTOR\Other", StringComparison.OrdinalIgnoreCase),
                        "同一 USB 控制器还连接了其他设备。请使用系统的安全删除功能。");
            uint next;
            uint code = CM_Get_Sibling(out next, child, 0);
            if (code == 0x0D) break; // CR_NO_SUCH_DEVNODE
            Require(code == 0, "无法核对 USB 子设备。");
            child = next;
        }
        return parent;
    }

    internal static Device Open(string path)
    {
        string root = ParseRoot(path);
        DriveType kind = new DriveInfo(root).DriveType;
        Require(kind == DriveType.Fixed || kind == DriveType.Removable, "请选择已连接的 USB 磁盘。");
        var d = new Device { Root = root, Volume = GetVolume(root), Number = UsbNumber(root) };
        const string storage = @"root\Microsoft\Windows\Storage";
        using (var q = new ManagementObjectSearcher(storage,
            "SELECT * FROM MSFT_Disk WHERE Number=" + d.Number))
        using (var rows = q.Get())
        {
            Require(rows.Count == 1, "找不到唯一对应的 USB 磁盘。");
            foreach (ManagementObject m in rows)
            using (m)
            {
                Require(Convert.ToInt32(m["BusType"]) == 7 && false.Equals(m["IsBoot"])
                        && false.Equals(m["IsSystem"]) && !true.Equals(m["IsClustered"]),
                        "已跳过系统盘、启动盘或非独立 USB 盘。");
                d.Model = Convert.ToString(m["FriendlyName"]);
            }
        }
        using (var q = new ManagementObjectSearcher(storage,
            "SELECT DriveLetter FROM MSFT_Partition WHERE DiskNumber=" + d.Number))
        using (var rows = q.Get())
        {
            foreach (ManagementObject part in rows)
            using (part)
            {
                string letter = Convert.ToString(part["DriveLetter"]).Trim('\0');
                Require(letter.Length == 0 || letter == root.Substring(0,1),
                        "同一硬盘还有其他盘符。为避免同时断开，请使用系统的安全删除功能。");
            }
        }
        using (var q = new ManagementObjectSearcher(
            "SELECT PNPDeviceID FROM Win32_DiskDrive WHERE Index=" + d.Number))
        using (var rows = q.Get())
        {
            Require(rows.Count == 1, "无法匹配物理磁盘。");
            foreach (ManagementObject m in rows)
            using (m) d.DiskId = Convert.ToString(m["PNPDeviceID"]);
            Require(d.DiskId.Length > 0, "磁盘没有设备标识。");
        }
        d.Validate();
        return d;
    }

    internal uint Validate()
    {
        Require(GetVolume(Root) == Volume && UsbNumber(Root) == Number, "盘符对应的设备已变化，操作已取消。");
        return Controller();
    }

    // 盘符下的目录可能是指向其他磁盘的联接点。按实际卷标识确认后才操作文档。
    internal void ValidateFile(string path)
    {
        Validate();
        using (var h = CreateFile(path, 0, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
        {
            var resolved = new StringBuilder(32768);
            uint n = h.IsInvalid ? 0 : GetFinalPathNameByHandle(h, resolved, (uint)resolved.Capacity, 1);
            Require(n > 0 && n < resolved.Capacity &&
                resolved.ToString().StartsWith(Volume, StringComparison.OrdinalIgnoreCase),
                "无法确认文件属于这个 USB 盘，请先手动保存并关闭。");
        }
    }

    internal bool Eject()
    {
        uint node = Validate();
        var reason = new StringBuilder(512);
        int veto;
        uint result = CM_Request_Device_EjectW(node, out veto, reason, reason.Capacity, 0);
        if (result == 0) return true;
        string[] reasons = { "系统拒绝弹出", "旧设备阻止了操作", "有文件尚未关闭", "应用正在使用磁盘",
            "服务正在使用磁盘", "仍有文件或文件夹打开", "设备正在使用中", "驱动程序正在使用磁盘",
            "设备不支持弹出", "设备电源状态异常", "设备无法停用", "旧驱动阻止了操作", "当前权限不足", "设备已移除" };
        LastError = (veto >= 0 && veto < reasons.Length ? reasons[veto] : reasons[0])
            + "  (CM 0x" + result.ToString("X") + " / " + veto + ")"
            + (reason.Length == 0 ? "" : Environment.NewLine + reason);
        return false;
    }
}
