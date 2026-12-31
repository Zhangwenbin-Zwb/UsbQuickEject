<p align="center">
  <img src="Banner.svg" alt="UsbQuickEject" width="100%">
</p>

<p align="center">
  <a href="README.md">简体中文</a> &nbsp;·&nbsp; <strong>English</strong>
</p>

<p align="center">
  <strong>Safely eject USB drives on Windows and see which apps are keeping them busy.</strong>
</p>

<p align="center">
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/tag/v1.1.0"><img alt="v1.1.0" src="https://img.shields.io/badge/release-v1.1.0-087f83?style=flat-square"></a>
  <img alt="Windows 10 / 11 x64" src="https://img.shields.io/badge/Windows-10%20%2F%2011%20x64-0078d4?style=flat-square">
  <img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-6549a5?style=flat-square">
  <a href="LICENSE"><img alt="MIT" src="https://img.shields.io/badge/license-MIT-248653?style=flat-square"></a>
</p>

<p align="center">
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/UsbQuickEject-v1.1.0-win-x64-portable.zip"><strong>Download portable ZIP</strong></a> &nbsp; · &nbsp;
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/latest">Release notes</a> &nbsp; · &nbsp;
  <a href="https://github.com/Zhangwenbin-Zwb/UsbQuickEject/issues/new">Report a bug</a> &nbsp; · &nbsp;
  <a href="CONTRIBUTING.en.md">Contribute</a>
</p>

<table>
  <tr>
    <td align="center" width="45%"><strong>Choose your drive</strong></td>
    <td align="center" width="55%"><strong>Find the blocking app</strong></td>
  </tr>
  <tr>
    <td align="center"><img src="Tray.png" alt="Tray menu with a USB flash drive on E:"></td>
    <td align="center"><img src="Busy.png" alt="An example showing Excel using drive E:"></td>
  </tr>
</table>

## Quick start

1. **Extract the [Windows x64 ZIP](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/UsbQuickEject-v1.1.0-win-x64-portable.zip) to an internal drive.** Run `UsbQuickEject.exe`. Keep it off the drive you plan to eject.
2. **Pick the drive.** Connect your USB flash drive or external disk. Click the teal eject icon in the Windows system tray, check the drive letter and model, then choose **解除占用并弹出** (release and eject).
3. **Wait for 已安全弹出 (safely ejected) before unplugging.** If the drive is briefly busy, the app retries up to three times before showing a list of blockers.

The app’s interface is currently in Simplified Chinese. This guide includes the labels you’ll see on screen. The icon hides when no supported drive is connected. Run the same executable again to open the menu even when the icon is hidden.

## Save before ejecting

> [!IMPORTANT]
> Starting with v1.1.0, ejecting a drive **writes edits back to the original files** for supported WPS and Microsoft Office documents on that drive. Save a separate copy first if you need the previous version.

1. The app looks for open WPS and Microsoft Office documents, workbooks and presentations on the target volume. It saves changes, checks the saved state and closes those files without quitting the entire suite.
2. Ejection pauses if a modified document is read-only, a save fails, a close is canceled or the saved state cannot be verified. Resolve any prompts in the app before retrying.
3. For other desktop apps that repeatedly block removal, the tool verifies the process, start time and device, then requests a normal window close. Watch for save prompts. There is no universal save interface for all apps.
4. Wait for Windows to confirm removal before disconnecting. The tool does not automatically terminate an application when its data cannot be verified.

## What if Windows says the device is in use?

An app such as Excel may still have a file open after you close its window. UsbQuickEject asks Windows to eject the drive normally. If that fails, it tries to move File Explorer windows browsing that drive back to **This PC**, then retries.

If the drive is still busy, look for an app name and process ID (PID) in the dialog. WPS and Microsoft Office host processes are listed for information only to protect documents on other drives.

| What you see | What to do |
| --- | --- |
| An app you can close | Save your work, select the app and choose **关闭应用并重试** (close app and retry). Respond to any save prompts. |
| Only **仅提示** (view only) entries, or no apps listed | Wait for transfers, sync jobs or scans to finish. Close any related files and choose **重试** (retry). |
| An unresponsive app | Consider **强制结束** (end task) only after saving your work and checking that writes have finished. |

> [!WARNING]
> Ending a task stops the entire process. Unsaved changes to other files may be lost. The app asks for confirmation and never forces a volume dismount. If Windows still refuses to eject, leave the drive connected.

<details>
<summary>Why is the list sometimes empty?</summary>

The app checks the Windows System log for Kernel-PnP event 225 entries that match the device and the current eject attempt. Windows may not record a process. System and protected processes are shown for information only.

</details>

## Portable mode and settings

No administrator privileges are required for normal use. The app installs no service or shortcuts. Both settings below are off by default and apply only to the current Windows user.

- **添加到驱动器右键菜单** (add to the drive context menu) — In **This PC**, right-click a drive. On Windows 11, choose **Show more options → 解除占用并弹出**. You can also select the drive and press <kbd>Shift</kbd> + <kbd>F10</kbd>.
- **登录时启动** (start at sign-in) — Listen for devices after you sign in. The icon hides when the last supported drive is removed.

<details>
<summary>Update, move or remove the app</summary>

To upgrade in place, select **退出托盘** (exit) and replace the executable. Before moving or deleting the folder, turn off both settings in the original copy and exit. Copies in different locations will not overwrite each other’s registrations.

| Setting | Registry location |
| --- | --- |
| Drive context menu | `HKCU\Software\Classes\Drive\shell\UsbQuickEject` |
| Start at sign-in | `UsbQuickEject` under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` |

</details>

<details>
<summary>Requirements, supported devices and download verification</summary>

- Windows 10 or 11 x64 with .NET Framework 4.8 or a later 4.x release.
- The app supports individually removable USB disks with a drive letter using USBSTOR or UASPStor. It rejects system and boot disks, disks with multiple drive letters, and devices it cannot isolate safely.
- Enabling the context menu hides known internal drives. Other drives added later may still show the command. The app checks the bus, device and volume before ejection.
- The executable is unsigned. Run the command below in your downloads folder and compare the result with the matching entry in [SHA256SUMS.txt](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/releases/download/v1.1.0/SHA256SUMS.txt).

```powershell
Get-FileHash .\UsbQuickEject-v1.1.0-win-x64-portable.zip -Algorithm SHA256
```

</details>

## Command line

| Command | Action |
| --- | --- |
| `.\UsbQuickEject.exe` | Start the tray app or open the menu of the same running copy. |
| `.\UsbQuickEject.exe E:` | Request safe removal of drive E. Check the drive letter first. |
| `.\UsbQuickEject.exe --exit-tray` | Exit this copy of the tray app when no eject operation is in progress. |

## Build and contribute

Open 64-bit Windows PowerShell 5.1 in the project root. The build uses the C# compiler included with .NET Framework and downloads no dependencies.

```powershell
.\Test.ps1
.\Build.ps1
```

The executable, portable ZIP, source ZIP and checksums are written to `dist\`. Improvements to device detection, the UI and tests are welcome. Read the [contributing guide](CONTRIBUTING.en.md) and open a [pull request](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/pulls).

## License

[MIT](LICENSE) · Copyright (c) 2026 [Zhangwenbin-Zwb](https://github.com/Zhangwenbin-Zwb)
