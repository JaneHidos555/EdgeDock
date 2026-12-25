https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de

<div align="center">
  <h1>Portside</h1>
  <p><strong>你的任务栏，靠左停。</strong></p>
  <p>一款 Windows 左侧任务栏工具，原名 EdgeDock。把文件、常用网站和应用入口收在屏幕边缘，需要时呼出。</p>
  <p>
    <a href="https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de">观看演示</a> ·
    <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest">下载 Release</a> ·
    <a href="https://github.com/JaneHidos555/EdgeDock/issues">反馈 Issue</a> ·
    <a href="src/codes/group.png">用户交流群</a> ·
    <a href="README.en.md">English</a> · 中文
  </p>
  <p><a href="SIGNING.md">代码签名说明 / Code signing</a></p>
  <p>
  <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/JaneHidos555/EdgeDock?label=version&amp;color=0078d4"></a>
  <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest"><img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4"></a>
  <a href="src"><img alt="C#" src="https://img.shields.io/badge/language-C%23-6f42c1"></a>
  <a href="build.ps1"><img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512bd4"></a>
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-16865c"></a>
  </p>
</div>

## 下载与运行

从 [Releases](https://github.com/JaneHidos555/EdgeDock/releases/latest) 下载 Windows 10 / 11 64 位便携版（文件名带 `windows7` 的是 Windows 7 SP1 版），完整解压到有写入权限的文件夹，再双击 `EdgeDock.exe`（程序文件暂时沿用旧名，方便旧版本自动更新）。程序需要 .NET Framework 4.8。

## 常用功能

- **新消息提醒**。点击屏幕左侧的提醒卡片即可打开应用。识别到应用的托盘图标闪烁后，只看托盘闪烁，减少切换窗口时的误报。
- **应用换图标、网站选浏览器**。长得一样的图标可以加底色、符号或文字；每个网站能指定用哪个浏览器打开。
- **多地区时间**。在主时钟下方显示其他城市的时间，右键可改名或删除。
- **工作区**。把打开的应用、网页、文件夹和窗口位置存成一组，点一下就恢复。连续切换时，以最后点击的工作区为准。
- **系统托盘**。面板会自动补齐缺失的图标。补上的图标支持点击打开应用，暂不支持应用原有的右键菜单。
- **贴边面板**。从屏幕边缘呼出，集中打开常用入口。
- **应用启动台**。按 **Alt + Q** 搜索应用，按 **Enter** 打开。应用分成我的应用、游戏、Windows 自带和附带小工具，右键可以换一类。
- **文件和剪贴板暂存**。把稍后要用的内容放在面板里；可以换存放位置，也可以自动清理旧内容。
- **图片预览**。点暂存中的图片全屏查看，滚轮缩放，按住左键拖动，按 Esc 返回。点卡片上图片以外的区域可复制图片。
- **表情标记**。点笑脸添加标记，按表情筛选暂存内容。展开「+」后，可把常用表情拖到第一排，顺序会自动保存。
- **窗口预览**。鼠标悬停在应用图标上，点击预览切换窗口。
- **控制中心**。切换播放设备、调整音量和亮度。
- **外观设置**。调整主题、皮肤和呼出快捷键。
- **输入路径直接跳转**。在打开的文件夹上方粘贴路径，按 **Enter** 就到；也可以搜这个文件夹里的文件。
- **弄错了能撤销**。在面板里重命名、删除、新建、复制或移动文件，都可以按 **Ctrl + Z** 退回；删除的文件先进回收站。
- **直接管理文件夹**。把文件拖进打开的文件夹，或者复制、剪切、粘贴，和资源管理器互通；在空白处拖框，或用 Ctrl、Shift 可以多选。
- **过渡动画**。滑动、淡入、缩放、回弹、上浮五种样式，快慢可调，也可以关闭。
- **自动更新**。从本仓库的 Releases 检查和下载新版本，可以在「关于」页关闭。
- **用户交流群**。在「关于」页打开群二维码。

## 从源码构建

在 64 位 Windows 10 / 11 上，从项目目录运行 PowerShell。

```powershell
.\build.ps1
```

加上 `-Win7` 参数构建 Windows 7 版。

构建脚本使用 Windows 的 .NET Framework C# 编译器及系统 Windows Runtime 元数据。程序使用同目录的 `data/` 保存本机设置和暂存内容（暂存的图片可以在设置里换到别的位置）。

## 反馈和许可证

欢迎通过 Issues 提交问题，请附上系统版本和复现步骤。程序源码采用 MIT 许可证。


