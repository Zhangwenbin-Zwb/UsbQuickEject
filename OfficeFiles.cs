using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Threading;

// 只连接已经运行的 WPS / Office，不打开磁盘上的文件，不发送全局快捷键。
internal sealed class OfficeFiles : IDisposable
{
    readonly List<object> references = new List<object>();
    readonly List<object> documents = new List<object>();
    readonly HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    [DllImport("ole32.dll", PreserveSig=false)]
    static extern void GetRunningObjectTable(int reserved, out IRunningObjectTable table);
    [DllImport("ole32.dll", PreserveSig=false)]
    static extern void CreateBindCtx(int reserved, out IBindCtx context);

    object Keep(object value)
    {
        if (value != null && Marshal.IsComObject(value)) references.Add(value);
        return value;
    }

    public void Dispose()
    {
        for (int i = references.Count - 1; i >= 0; i--)
            Marshal.ReleaseComObject(references[i]);
        references.Clear();
    }

    static bool SamePath(string a, string b)
    {
        return String.Equals(a, b, StringComparison.OrdinalIgnoreCase);
    }

    internal static bool OnTarget(string root, string path)
    {
        return Occupant.OnDrive(root, path) && Occupant.OnDrive(root, Path.GetFullPath(path));
    }

    void Collect(string root, string id)
    {
        object active;
        try { active = Marshal.GetActiveObject(id + ".Application"); }
        catch (COMException e)
        {
            // 未安装、类名未注册、当前没有活动实例。
            if (e.HResult == unchecked((int)0x80040154) || e.HResult == unchecked((int)0x800401F3)
                || e.HResult == unchecked((int)0x800401E3)) return;
            throw;
        }
        dynamic app = Keep(active);
        object group;
        if (id == "Word" || id == "KWPS") group = app.Documents;
        else if (id == "Excel" || id == "KET") group = app.Workbooks;
        else group = app.Presentations;
        dynamic collection = Keep(group);
        int count = collection.Count;
        for (int i = 1; i <= count; i++)
        {
            dynamic doc = Keep((object)collection.Item(i));
            string path = doc.FullName;
            if (OnTarget(root, path) && paths.Add(path)) documents.Add((object)doc);
        }
    }

    // GetActiveObject 可能只返回第一个实例。补查已在 ROT 中注册的其他实例的文件。
    void OtherInstances(string root)
    {
        IRunningObjectTable table;
        IBindCtx context;
        IEnumMoniker cursor;
        GetRunningObjectTable(0, out table);
        Keep(table);
        CreateBindCtx(0, out context);
        Keep(context);
        table.EnumRunning(out cursor);
        Keep(cursor);
        var buffer = new IMoniker[1];
        while (cursor.Next(1, buffer, IntPtr.Zero) == 0)
        {
            var moniker = buffer[0];
            string path;
            try
            {
                // 不相关的 COM 对象可能已退出或不提供显示名称。
                try { moniker.GetDisplayName(context, null, out path); }
                catch (COMException) { continue; }
                if (!OnTarget(root, path) || paths.Contains(path)) continue;
                string ext = Path.GetExtension(path).ToLowerInvariant();
                if (!OfficeExtension(ext)) continue;
                object file;
                if (table.GetObject(moniker, out file) != 0 || file == null) continue;
                dynamic doc = Keep(file);
                if (!SamePath((string)doc.FullName, path)) continue;
                // 限定在具有 Office 文档集合的对象，避免调用其他应用的同名方法。
                dynamic owner = Keep((object)doc.Application);
                object group;
                if (ext.StartsWith(".xl") || ext == ".et") group = owner.Workbooks;
                else if (ext.StartsWith(".pp") || ext == ".dps") group = owner.Presentations;
                else group = owner.Documents;
                if (Keep(group) != null && paths.Add(path)) documents.Add(file);
            }
            catch (COMException ex)
            {
                if (ex.HResult != unchecked((int)0x800401E3) && ex.HResult != unchecked((int)0x80010108)) throw;
            }
            finally { Marshal.ReleaseComObject(moniker); }
        }
    }

    static bool OfficeExtension(string ext)
    {
        switch (ext)
        {
            case ".doc": case ".docx": case ".docm": case ".wps": case ".rtf":
            case ".xls": case ".xlsx": case ".xlsm": case ".xlsb": case ".et":
            case ".ppt": case ".pptx": case ".pptm": case ".dps": return true;
            default: return false;
        }
    }

    internal List<object> Find(string root)
    {
        foreach (var id in new[] { "KWPS", "Word", "KET", "Excel", "KWPP", "PowerPoint" })
            Collect(root, id);
        OtherInstances(root);
        return documents;
    }

    static bool Saved(dynamic doc)
    {
        object value = doc.Saved;
        // Word 和 Excel 返回 bool，演示文稿的 msoTrue 是 -1。
        if (value is bool) return (bool)value;
        if (value != null && (value is int || value is short || value.GetType().IsEnum))
        {
            int state = Convert.ToInt32(value);
            if (state == -1 || state == 0) return state == -1;
        }
        throw new InvalidOperationException("应用未提供明确的保存状态，请手动保存并关闭。");
    }

    static void CheckSaved(dynamic doc, string path)
    {
        if (!SamePath((string)doc.FullName, path) || !Saved(doc) || !File.Exists(path))
            throw new InvalidOperationException("无法确认已保存到原文件，请先手动保存。");
    }

    static void WaitForWord(dynamic doc)
    {
        object app = null;
        try
        {
            app = doc.Application;
            for (int i = 0; i < 100; i++)
            {
                if (((dynamic)app).BackgroundSavingStatus == 0) return;
                Thread.Sleep(100);
            }
            throw new InvalidOperationException("文档仍在后台保存，请稍后重试。");
        }
        finally { if (app != null && Marshal.IsComObject(app)) Marshal.ReleaseComObject(app); }
    }

    // 先全部保存，再逐份复核并正常关闭。绝不设置 Saved，也不传入“放弃修改”。
    internal static int SaveAndClose(IEnumerable<object> candidates, string root, Action<string> validate)
    {
        var ready = new List<KeyValuePair<string,object>>();
        foreach (dynamic doc in candidates)
        {
            string path = doc.FullName;
            if (!OnTarget(root, path)) continue;
            validate(path);
            if (!File.Exists(path)) throw new InvalidOperationException("找不到原文件，请先另存为。");
            if (!Saved(doc))
            {
                if (Convert.ToBoolean(doc.ReadOnly)) throw new InvalidOperationException("只读文件有未保存的更改，请先另存为。");
                if (!SamePath((string)doc.FullName, path))
                    throw new InvalidOperationException("文档路径已变化，请检查文件后重试。");
                doc.Save();
            }
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext.StartsWith(".doc") || ext == ".wps" || ext == ".rtf") WaitForWord(doc);
            CheckSaved(doc, path);
            ready.Add(new KeyValuePair<string,object>(path, (object)doc));
        }
        foreach (var pair in ready)
        {
            validate(pair.Key);
            CheckSaved(pair.Value, pair.Key);
            ((dynamic)pair.Value).Close();
        }
        return ready.Count;
    }

    internal static int Prepare(string root, Action<string> validate)
    {
        using (var session = new OfficeFiles())
        {
            int count = SaveAndClose(session.Find(root), root, validate);
            if (count == 0) return 0;
            using (var check = new OfficeFiles())
            {
                if (check.Find(root).Count != 0)
                    throw new InvalidOperationException("仍有文档未关闭，请完成应用中的提示后重试。");
            }
            return count;
        }
    }
}
