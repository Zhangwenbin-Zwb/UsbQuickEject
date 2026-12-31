# 参与 UsbQuickEject 开发

**简体中文** · [English](CONTRIBUTING.en.md) · [项目首页](README.md)

欢迎用中文或英文提交 [Issue](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/issues) 和 [Pull Request](https://github.com/Zhangwenbin-Zwb/UsbQuickEject/pulls)。修复错别字、补测试、改善设备兼容性都可以直接发 PR。计划调整弹出流程或引入新依赖时，建议先开 Issue 讨论。

## 报告问题

请写明 Windows 版本、程序版本、操作步骤、预期结果和实际结果。涉及硬盘时，补充设备类型、文件系统、盘符数量和弹窗中的错误码。请去掉序列号、用户名、私有文件路径和完整系统日志。

## 开始开发

1. Fork 仓库，克隆自己的副本，从最新的 `main` 创建分支。
2. 在 64 位 Windows PowerShell 5.1 中运行下面两条命令。需要 .NET Framework 4.8 和自带的 C# 编译器。
3. 一次提交聚焦一个问题。推送到自己的分支后，向本仓库的 `main` 发起 PR。

```powershell
.\Test.ps1
.\Build.ps1
```

测试在独立临时注册表子键中验证可选设置，并模拟设备插拔。若已连接可用的 USB 测试盘，可运行 `.\Test.ps1 -Drive E:`，按实际情况替换盘符。该命令不会弹出设备或结束应用。手动测试弹出请用已备份的测试盘，先确认写入完成。

## 代码在哪里？

| 文件 | 负责的内容 |
| --- | --- |
| `Device.cs` | 盘符、卷、设备树校验和 Windows 安全移除请求 |
| `Occupants.cs` | 识别本次占用进程，检查能否请求应用退出 |
| `Program.cs`、`WindowStyle.cs` | 重试流程、确认操作、窗口样式 |
| `Tray.cs`、`Integration.cs` | 插拔通知、托盘、右键菜单和登录自启 |
| `Test.cs`、`Build.ps1` | 回归测试和发布文件清单 |

修改设备操作时，保留盘符复用保护、进程身份复核和强制结束前的确认。修复缺陷时，尽量加一项能复现原问题的测试。界面变更请附截图，文档变更请同步两个语言版本。新增源码或资源时，请更新编译和打包清单，不要提交 `dist/`。

项目使用 [MIT 许可证](LICENSE)。
