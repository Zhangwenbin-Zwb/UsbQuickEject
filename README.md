<p align="center">
  <img src="Banner.svg" alt="UsbQuickEject" width="100%">
</p>

<p align="center">
  <strong>简体中文</strong> &nbsp;·&nbsp; <a href="README.en.md">English</a>
</p>

<p align="center">
  <strong>从 Windows 托盘安全弹出 U 盘和移动硬盘，快速定位占用程序。</strong>
</p>

<p align="center">
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/tag/v1.1.0"><img alt="v1.1.0" src="https://img.shields.io/badge/release-v1.1.0-087f83?style=flat-square"></a>
  <img alt="Windows 10 / 11 x64" src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078d4?style=flat-square">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-6549a5?style=flat-square">
  <a href="LICENSE"><img alt="MIT" src="https://img.shields.io/badge/license-MIT-248653?style=flat-square"></a>
</p>

<p align="center">
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/UsbQuickEject-v1.1.0-win-x64-portable.zip"><strong>下载绿色便携版</strong></a> &nbsp; · &nbsp;
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/latest">更新日志</a> &nbsp; · &nbsp;
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/issues/new">反馈问题</a> &nbsp; · &nbsp;
  <a href="CONTRIBUTING.md">参与开发</a>
</p>

<table>
  <tr>
    <td align="center" width="45%"><strong>选择要弹出的盘</strong></td>
    <td align="center" width="55%"><strong>查看占用程序</strong></td>
  </tr>
  <tr>
    <td align="center"><img src="Tray.png" alt="托盘菜单中的 E 盘"></td>
    <td align="center"><img src="Busy.png" alt="Excel 占用 E 盘时的提示示例"></td>
  </tr>
</table>

## 第一次使用

1. **解压到本机硬盘。** 下载 [Windows x64 便携包](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/UsbQuickEject-v1.1.0-win-x64-portable.zip)，双击 `UsbQuickEject.exe`。不要从准备弹出的盘里运行它。
2. **从托盘选盘。** 接入 U 盘或移动硬盘，点任务栏里的蓝绿色弹出图标，核对盘符和型号，选择「解除占用并弹出」。
3. **等到提示「已安全弹出」再拔线。** 如果占用只是暂时的，程序会自动重试，最多 3 次。

没有合适的 USB 盘时，图标会隐藏。再次双击同一个程序就能打开菜单，包括在没有插盘的时候。

## 弹出前自动保存

> [!IMPORTANT]
> 从 v1.1.0 起，点击弹出会把目标盘上可识别的 WPS 和 Microsoft Office 文档的修改**写回原文件**。如需保留旧版，请先另存副本。

1. 仅检查已打开、位于目标卷的 WPS 和 Microsoft Office 文档、工作簿及演示文稿。先保存修改，再逐份复核保存状态并关闭，不退出整个办公软件。
2. 遇到只读文件有修改、保存失败、取消关闭或无法确认保存成功时，暂停弹出。请处理应用内的提示后重试。
3. 其他普通桌面应用连续阻止弹出时，核对进程、启动时间和设备后，尝试正常关闭窗口。请留意保存提示。没有通用接口能替所有软件保存内容。
4. 只有 Windows 确认安全移除后才提示可以拔线。无法确认的占用不会触发自动强制结束。

## Windows 提示设备正在使用，怎么办？

比如你从 U 盘打开了 Excel 表格，窗口关掉了，后台程序还在访问文件。UsbQuickEject 会请求 Windows 正常弹出。如果失败，它会尝试让正在浏览该盘的资源管理器窗口返回「此电脑」，然后重试。

如果仍然弹不出来，请看窗口列出的程序名和 PID（进程编号）。WPS 和 Microsoft Office 的主进程只显示提示，避免误关其他盘上的文档。

| 窗口里看到的情况 | 建议操作 |
| --- | --- |
| 列出了可以关闭的应用 | 保存文件，选中应用，点「关闭应用并重试」。如果应用弹出保存提示，先处理提示。 |
| 只有「仅提示」的进程，或没列出应用 | 等复制、同步或扫描完成，关闭相关文件，再点「重试」。 |
| 应用无响应 | 确认文件已保存、磁盘写入已结束，再考虑「强制结束」。 |

> [!WARNING]
> 「强制结束」会终止选中的整个进程，可能丢失其他文件的未保存修改。程序会再次确认，不会强制卸载磁盘。若 Windows 仍拒绝弹出，请勿直接拔线。

<details>
<summary>为什么有时查不到占用程序？</summary>

进程列表只采用本次弹出失败时与该设备匹配的 Windows 系统日志（Kernel-PnP 事件 225）。Windows 没有记录具体进程时，程序不会猜测。系统进程和部分受保护的应用仅供查看。

</details>

## 便携模式与可选设置

默认无需管理员权限，不安装服务，不创建快捷方式。下面两个选项默认关闭，勾选后只对当前 Windows 用户生效。

- **添加到驱动器右键菜单**　打开「此电脑」，右键单击盘符。Windows 11 下选择「显示更多选项」→「解除占用并弹出」，也可以选中盘符后按 <kbd>Shift</kbd> + <kbd>F10</kbd>。
- **登录时启动**　登录后自动等待 USB 设备接入。最后一块盘移除后，图标自动隐藏。

<details>
<summary>升级、移动或卸载</summary>

在原目录升级时，先点「退出托盘」，再覆盖程序。移动或删除前，请在原副本里取消勾选上述两项，退出托盘后再移动或删除文件夹。不同路径的副本不会互相覆盖注册项。

| 选项 | 注册表位置 |
| --- | --- |
| 右键菜单 | `HKCU\Software\Classes\Drive\shell\UsbQuickEject` |
| 登录自启 | `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 下的 `UsbQuickEject` |

</details>

<details>
<summary>系统要求、支持的设备与下载校验</summary>

- Windows 10 / 11 x64，.NET Framework 4.8 或更高的 4.x 版本。当前软件界面为简体中文。
- 支持 USBSTOR 或 UASPStor 驱动下有盘符、可单独移除的 USB 磁盘。系统盘、启动盘、同一磁盘有多个盘符或无法区分的组合设备会被拒绝。
- 右键菜单会隐藏启用时已知的内置磁盘。新接入的其他磁盘也可能出现菜单，执行前仍会核对总线、设备和卷标识。
- 程序未附带数字签名。可在下载目录运行下面的命令，与 [SHA256SUMS.txt](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/SHA256SUMS.txt) 中对应文件的校验值比对。

```powershell
Get-FileHash .\UsbQuickEject-v1.1.0-win-x64-portable.zip -Algorithm SHA256
```

</details>

## 命令行

| 命令 | 操作 |
| --- | --- |
| `.\UsbQuickEject.exe` | 启动托盘。重复运行同一副本会显示菜单。 |
| `.\UsbQuickEject.exe E:` | 请求弹出 E 盘。执行前请核对盘符。 |
| `.\UsbQuickEject.exe --exit-tray` | 没有弹出任务时，退出本目录的托盘程序。 |

## 从源码构建与贡献

在项目根目录打开 64 位 Windows PowerShell 5.1。构建使用 .NET Framework 自带的 C# 编译器，无需下载额外依赖。

```powershell
.\Test.ps1
.\Build.ps1
```

生成的 EXE、便携包、源码包和校验文件位于 `dist\`。想改进设备识别、完善界面或补充测试？欢迎阅读[贡献指南](CONTRIBUTING.md)，直接提交 [Pull Request](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/pulls)。

## 许可证

[MIT](LICENSE) · Copyright (c) 2026 [Zhangwenbin-Zwb](https://github.com/Zhangwenbin-Zwb)
