https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de

<div align="center">
  <h1>Portside</h1>
  <p><strong>你的任务栏，靠左停。</strong></p>
  <p>一款 Windows 侧边任务栏工具，原名 EdgeDock。把文件、常用网站和应用入口收在屏幕边缘，需要时呼出。</p>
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

## v2.18.2

新增可自定义轮盘与小胶囊。通过胶囊或快捷键打开面板后，点击面板外即可收起。

## 下载与运行

从 [Releases](https://github.com/JaneHidos555/EdgeDock/releases) 下载 Windows 10 / 11 64 位便携版（文件名带 `windows7` 的是 Windows 7 SP1 版），完整解压到有写入权限的文件夹，再双击 `Portside.exe`。压缩包里的“旧版自动更新用”文件夹是给旧版本自动更新用的，不用打开。程序需要 .NET Framework 4.8。

## 常用功能

- **贴边面板**。从屏幕边缘呼出，集中打开常用入口。
- **应用启动台**。按 **Alt + Q** 搜索应用，按 **Enter** 打开。应用分成我的应用、游戏、Windows 自带和附带小工具，右键可以换一类。
- **文件和剪贴板暂存**。把稍后要用的内容放在面板里；可以换存放位置，也可以自动清理旧内容。
- **外观设置**。调整主题、皮肤和呼出快捷键。
- **输入路径直接跳转**。在打开的文件夹上方粘贴路径，按 **Enter** 就到；也可以搜这个文件夹里的文件。
- **弄错了能撤销**。在面板里重命名、删除、新建、复制或移动文件，都可以按 **Ctrl + Z** 退回；删除的文件先进回收站。
- **新消息提醒**。托盘图标或任务栏按钮闪烁时，屏幕左边弹出小卡片，点一下就打开。
- **应用换图标、网站选浏览器**。长得一样的图标可以加底色、符号或文字；每个网站能指定用哪个浏览器打开。
- **多地区时间**。在时间下面显示其他城市的时间。
- **工作区**。把打开的应用、网页、文件夹和窗口位置存成一组，点一下就恢复。
- **插件**。从社区安装别人做的小功能，或者[自己写一个](plugins/README.md)。插件可以有自己的滑块和开关，也能一直开着连设备；卡片按住 Ctrl 拖到面板任意一侧。插件默认关闭，打开前会先问你。
- **四边停靠**。面板可以放在屏幕左、右、上、下；每一边都有卡片、小岛、抽屉三种样子，都能拖边拉伸。
- **剪贴板**。打开后，复制过的文字和图片自动排在暂存里，点一下再复制。
- **应用编组**。连按两下 Alt，编组就在鼠标上方展开；点哪个图标就打开哪个；也可以一次打开整组，像标签页一样切换。
- **窗口列表**。两列平铺、软件一排、分组列表三种排法，窗口多的软件合成一格，停上去就展开。
- **轻量模式**。不想要那么多功能，可以只在屏幕上留一小条常用软件，点一下打开，停上去预览窗口，有新消息亮红点，右键进设置。
- **全电脑搜索**。启动台里输名字、拼音或首字母，应用、文件、文件夹一起找；文件名只记在本机。
- **启动台分组**。自己建分组，把应用拖进去。
- **内存清理**。右键 CPU 和内存小组件，一键释放，也能自动清理。
- **待办和备忘录**。像小组件一样浮在面板的旁边、上面或下面，点圆圈打勾，随手记事，自动保存，拖边调大小，按住 Ctrl 拖动换位置。
- **液态玻璃和文件架图标**。面板有液态玻璃样式；文件夹的颜色、符号和文字自己定。
- **小胶囊**。面板收起后留一颗小胶囊显示时间，放歌时带上封面和歌名，来消息时从它里面弹出来；能拖到屏幕任意位置。
- **轮盘**。按住 Alt + 左键（或自定义按键），鼠标旁边弹出一圈常用的软件、文件夹、网站和快捷操作，滑过去松手就打开。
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

