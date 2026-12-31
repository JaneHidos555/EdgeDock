# hello-ui：插件内嵌界面示例

这个插件演示 `plugin.json` 的 `ui` 字段：在 Portside 面板里（设置 → 插件 → 这个插件的设置 → 打开界面）显示插件自己的 WPF 界面。

```
hello-ui/
  plugin.json   声明 ui.assembly / ui.type，并保留 run 指向 main.ps1 作为旧宿主和失败时的回退
  Ui.cs         实现 EdgeDock.IEmbeddedPluginUi，界面只用 IPluginUiHost 给的主题色、字体、DPI 和数据目录
  build.ps1     引用宿主 Portside.exe 编译 bin\HelloUi.dll
  main.ps1      回退：旧宿主或不支持内嵌界面的环境里显示的行
  bin\HelloUi.dll  编译产物（不随仓库提交，用到时自己编译一次）
```

## 编译

需要 64 位 Windows 和 .NET Framework 4.8 自带的 `csc.exe`。`-HostExe` 指向你要安装的 `Portside.exe`（包含 `ui` 扩展点的版本）：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -HostExe "C:\path\to\Portside.exe"
```

## 安装

把整个 `hello-ui` 文件夹（连同编译好的 `bin\HelloUi.dll`）压成 zip，在 Portside 的「设置 → 插件 → 从压缩包安装…」安装，打开插件后展开它的设置，点「打开界面」。

没有 `ui` 支持的旧版 Portside 会忽略 `ui` 字段，运行 `main.ps1` 显示两行备用提示。
