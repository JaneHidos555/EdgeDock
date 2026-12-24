https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de

# EdgeDock

一款 Windows 贴边工具。把文件、常用网站和应用入口收在屏幕边缘，需要时呼出。

## 下载与运行

从 [Releases](https://github.com/JaneHidos555/EdgeDock/releases) 下载 Windows 10 / 11 64 位便携版（文件名带 `windows7` 的是 Windows 7 SP1 版），完整解压到有写入权限的文件夹，再双击 `EdgeDock.exe`。程序需要 .NET Framework 4.8。

## 常用功能

- **贴边面板**。从屏幕边缘呼出，集中打开常用入口。
- **应用启动台**。按 **Alt + Q** 搜索应用，按 **Enter** 打开。
- **文件和剪贴板暂存**。把稍后要用的内容放在面板里。
- **外观设置**。调整主题、皮肤和呼出快捷键。
- **多选文件**。打开文件夹后，在空白处拖框，或用 Ctrl、Shift 点选。
- **过渡动画**。滑动、淡入、缩放、回弹、上浮五种样式，快慢可调，也可以关闭。
- **自动更新**。从本仓库的 Releases 检查和下载新版本，可以在「关于」页关闭。
- **用户交流群**。在「关于」页打开群二维码。

## 从源码构建

在 64 位 Windows 10 / 11 上，从项目目录运行 PowerShell。

```powershell
.\build.ps1
```

加上 `-Win7` 参数构建 Windows 7 版。

构建脚本使用 Windows 的 .NET Framework C# 编译器及系统 Windows Runtime 元数据。程序使用同目录的 `data/` 保存本机设置和暂存内容。

## 反馈和许可证

欢迎通过 Issues 提交问题，请附上系统版本和复现步骤。程序源码采用 MIT 许可证。
