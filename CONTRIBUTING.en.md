# Contributing to UsbQuickEject

[简体中文](CONTRIBUTING.md) · **English** · [Project overview](README.en.md)

[Issues](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/issues) and [pull requests](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/pulls) are welcome in English or Chinese. Feel free to send a small fix, test or device compatibility improvement directly. For larger changes to the eject flow or new dependencies, consider opening an issue first.

## Report a problem

Include your Windows and app versions, steps to reproduce, expected behavior and actual behavior. For drive issues, include the device type, file system, number of drive letters and any error code in the dialog. Redact serial numbers, usernames and private paths. Avoid posting complete system logs.

## Make a change

1. Fork the repository, clone your fork and create a branch from the latest `main`.
2. Run the commands below in 64-bit Windows PowerShell 5.1. The project uses .NET Framework 4.8 and its bundled C# compiler.
3. Keep the change focused. Push to your fork and open a PR against `main` in this repository.

```powershell
.\Test.ps1
.\Build.ps1
```

Tests simulate device notifications and verify integration settings under a temporary registry key. For an optional check with an attached USB drive, run `.\Test.ps1 -Drive E:` with the correct letter. It will not eject the device or terminate applications. For manual ejection tests, use a backed-up test drive and wait for writes to finish.

## Where to look

| Files | Responsibility |
| --- | --- |
| `Device.cs` | Verify the volume, drive letter and device tree. Request safe ejection. |
| `Occupants.cs` | Identify blocking processes and check whether they can be closed. |
| `Program.cs`, `WindowStyle.cs` | Retry logic, confirmations and dialogs |
| `Tray.cs`, `Integration.cs` | Device notifications, tray menu, Explorer and sign-in options |
| `Test.cs`, `Build.ps1` | Regression tests and release file list |

Preserve device identity checks, process identity checks and confirmation before forced termination. For bug fixes, add a regression test when practical. Include screenshots for UI changes and keep both language versions of the docs in sync. Update compile and packaging lists for new files. Leave `dist/` out of commits.

The project uses the [MIT license](LICENSE).
