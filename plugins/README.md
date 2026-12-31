# Portside 插件

插件是一个文件夹，里面有一个 `plugin.json` 和一个脚本。脚本打印几行 JSON，Portside 就把它们显示出来：面板旁边的一张卡片、时间下面的一行、CPU 旁边的进度，或者应用里的一个图标。卡片里可以放滑块、开关和下拉框，插件也可以一直开着，跟设备保持连接。

> 插件是普通的程序，打开后能读写电脑上的文件、上网。只装你信得过的人写的插件。文件有任何改动，Portside 都会停下它，等你重新打开。

## 安装

在 Portside 的「设置 → 插件」里点「安装」，或者用「从压缩包安装…」装别人发来的 zip。装好以后默认是关的，打开时会先问你。

## 做一个插件

1. 在「设置 → 插件」点「打开插件文件夹」，新建一个文件夹，比如 `hello`。
2. 放进 `plugin.json`：

   ```json
   {
     "id": "hello",
     "name": "你好",
     "author": "你的名字",
     "version": "1.0",
     "description": "一句话说清它做什么。",
     "glyph": "E76E",
     "run": "main.py",
     "refresh": 60
   }
   ```

3. 放进 `main.py`：

   ```python
   import json, time
   print(json.dumps([
       {"title": "现在几点", "sub": time.strftime("%H:%M")},
       {"title": "打开 GitHub", "open": "https://github.com"},
       {"title": "复制一句话", "copy": "你好，Portside"},
   ]))
   ```

4. 回到「设置 → 插件」，点「重新读取」，打开它。

### plugin.json

| 名字 | 说明 |
| --- | --- |
| `id` | 必填。小写字母、数字、`-`、`_`，和文件夹同名 |
| `run` | 必填。要运行的文件：`.ps1`、`.py`、`.js` 或 `.exe` |
| `name` `author` `version` `description` | 显示在设置里 |
| `refresh` | 隔多少秒刷新一次，最少 5，默认 60。面板收起时不运行 |
| `glyph` | 图标编号，见 [Segoe 图标表](https://learn.microsoft.com/windows/apps/design/style/segoe-fluent-icons-font) |
| `color` | 图标的底色，比如 `#3F78B5`。不写会自动挑一个 |
| `icon` | 用自己的图片做图标，写文件名。推荐 256×256 的 PNG，圆角、背景铺满、50 KB 以内，这样没装的人在社区里也能看到。有图标会比只写 `glyph` 好看很多 |
| `place` | 放在哪里，见下面。不写就是单独一张卡片 |
| `settings` | 插件自己的设置，见下面 |
| `win7` | 在 Windows 7 上不能用就写 `false` |
| `stay` | 写 `true` 就一直开着，见「一直开着的插件」。这时 `refresh` 不起作用 |
| `needs` | 最低要哪个版本的 Portside，比如 `2.11`。用到滑块、开关或 `stay` 时请写上 |
| `ui` | 插件自己的界面，见「给插件加自己的界面」。可以不写 |

### 放在哪里

选一个最像的，写在 `plugin.json` 的 `place` 里，不写就是 `card`。用户可以在插件设置里换成别的位置，也可以按住 Ctrl 把卡片拖到面板的任意一侧、调整先后。

| `place` | 样子 | 适合 |
| --- | --- | --- |
| `card` | 面板外面单独的一张卡片：第一行是标题，写了 `button` 的行变成右边的按钮，最多 3 个。滑块、开关排在下面 | 大多数插件，比如番茄钟、外设调节 |
| `clock` | 时间日期下面的一行小字，标题加 `sub` | 天气、倒数日 |
| `meter` | CPU 和内存下面的一格，每行要写 `percent`，名字用 `short` | 磁盘、电量、流量 |
| `app` | 应用里的一个图标，点一下弹出所有行 | 工具、快捷入口 |
| `list` | 窗口列表里的一组，滑块、开关也在这里调 | 行数很多的 |

有的样子没有时间或 CPU 的位置（比如小岛），会自动放成卡片。时间下面和 CPU 旁边只有一行字的高度，放不下滑块和开关，这样的插件会自动放成卡片。

有滑块、开关的插件从 2.12 起也能放在 `list`，一行一行直接在列表里调。更早的版本会放成卡片。

### 给插件加设置

在 `plugin.json` 里写 `settings`，Portside 会在「设置 → 插件」里自动画出来，用户点插件卡片上的设置按钮就能改。不用自己做界面。

```json
"settings": [
  { "key": "city", "type": "text", "name": "城市", "note": "写城市名，比如 北京" },
  { "key": "days", "type": "number", "name": "显示几天", "min": 1, "max": 7, "unit": "天", "default": 3 },
  { "key": "unit", "type": "choice", "name": "单位", "options": [ { "value": "c", "name": "摄氏" }, { "value": "f", "name": "华氏" } ], "default": "c" },
  { "key": "rain", "type": "switch", "name": "下雨时提醒", "default": true }
]
```

| `type` | 是什么 | 脚本拿到的值 |
| --- | --- | --- |
| `switch` | 开关 | `true` / `false` |
| `number` | 滑块，要写 `min` 和 `max`，可以写 `unit` | 整数 |
| `choice` | 几个里选一个，写在 `options` 里 | 选中的 `value` |
| `text` | 一行文字 | 文字 |
| `list` | 可以一条一条添加的文字 | 文字数组 |

`key` 用字母开头，`name` 是显示的名字，`note` 是下面的小字说明，`default` 是默认值。最多 30 项。

选好的值在环境变量 `PORTSIDE_SETTINGS` 里，是一段 JSON，每一项都有。改了设置，脚本会马上重新运行一次。

```python
import json, os
s = json.loads(os.environ.get("PORTSIDE_SETTINGS") or "{}")
city = s.get("city") or "北京"
```

```powershell
$s = if ($env:PORTSIDE_SETTINGS) { $env:PORTSIDE_SETTINGS | ConvertFrom-Json }
$city = if ($s.city) { $s.city } else { '北京' }
```

2.10.0 之前的 Portside 没有这个环境变量，所以记得留默认值。文字没有加密，不要让用户在这里填密码。

「多久刷新一次」和「最多显示几行」每个插件都有，不用自己写。
### 输出的每一行

| 名字 | 说明 |
| --- | --- |
| `title` | 必填，显示的文字 |
| `sub` | 右边的小字 |
| `glyph` / `icon` | 这一行自己的图标 |
| `open` | 点一下打开网址、文件或文件夹 |
| `copy` | 点一下复制这段文字 |
| `run` | 点一下带着这些参数再运行一次脚本，新的输出马上显示。写文字或数组 |
| `button` | 写 `true`，在卡片里变成右边的按钮，图标用 `glyph` |
| `percent` | 0 到 100，显示成进度 |
| `short` | 放在 CPU 旁边时用的短名字，两三个字 |
| `warn` | 写 `true`，进度变成红色 |
| `until` `from` | 结束和开始的时间（1970 年起的秒数）。Portside 自己一秒一秒倒数、画进度，到点会马上再运行一次 |
| `color` | 标题和小字的颜色，比如 `#57CBDE`（要 2.12） |
| `title_color` `sub_color` | 只改标题，或者只改小字。和 `color` 一起写时，以这两个为准（要 2.12） |
| `key` | 标题会变的行，用它记住排序 |

颜色写成 `#RRGGBB`，不写就跟着用户的主题走，写错了会当作没写。和背景太接近、看不清的颜色，Portside 会自动调深或调浅一点。平铺的窗口列表只显示标题，看不到小字。比如好友列表：

```json
[
  { "title": "小明", "sub": "正在玩 Dota 2", "color": "#5BA32B" },
  { "title": "小红", "sub": "在线", "color": "#3E9BBF" },
  { "title": "小刚", "sub": "离线", "color": "#8A8F98" }
]
```

要让用户直接在卡片上调，见下面的「滑块、开关和下拉框」。

输出一个数组，或者 `{"rows": [...]}`，编码用 UTF-8。15 秒没有结果会被停下，最多显示 100 行。

### 滑块、开关和下拉框

一行里写上 `type` 和 `key`，它就变成能调的（要 Portside 2.11 或更新）：

```json
[
  { "title": "灵敏度", "key": "dpi", "type": "number", "min": 200, "max": 3200, "step": 50, "unit": "DPI", "value": 800 },
  { "title": "灯光", "key": "light", "type": "switch", "value": true },
  { "title": "模式", "key": "mode", "type": "choice", "value": "game",
    "options": [ { "value": "game", "name": "游戏" }, { "value": "work", "name": "办公" } ] }
]
```

| `type` | 样子 | `value` |
| --- | --- | --- |
| `number` | 滑块。`min` 默认 0，`max` 默认 100，`step` 默认 1，可以是小数，`unit` 可以不写 | 数字 |
| `switch` | 开关 | `true` / `false` |
| `choice` | 下拉框，选项写在 `options` 里 | 选中的 `value` |

`value` 是现在的值，由插件说了算。用户调过以后，请输出新的值，不然会跳回原来的位置。

普通插件（没写 `stay`）在用户松手后会带着两个参数再运行一次：`key` 和新的值，比如 `main.py dpi 1600`。开关是 `true` 或 `false`。

### 一直开着的插件

要跟设备保持连接，或者要在拖动时马上生效，在 `plugin.json` 里写 `"stay": true`。插件打开后就一直运行，直到用户关掉它或者退出 Portside。

- **输出**：有变化时打印**一行** JSON，写上所有的行，马上刷新输出（Python 用 `print(..., flush=True)`）。中间不能换行。
- **输入**：Portside 从标准输入一行一行发来 JSON：

| 收到 | 什么时候 |
| --- | --- |
| `{"type":"set","key":"dpi","value":1600,"done":false}` | 用户在调。拖动时 `done` 是 `false`，松手是 `true`，要保存就等 `true` |
| `{"type":"run","args":["again"]}` | 用户点了写着 `run` 的行或按钮 |
| `{"type":"settings","settings":{…}}` | 用户改了插件设置，内容和 `PORTSIDE_SETTINGS` 一样 |
| `{"type":"show","open":true}` | 面板出来了（`true`）或收起了（`false`）。收起时可以少做点事，省电 |

**标准输入结束，就是该退出了**：请放开设备，自己结束。2 秒后还没退出会被强行关掉。不认识的 `type` 请跳过，以后可能会加新的。

```python
import json, sys

dpi = 800
def show():
    print(json.dumps([{"title": "灵敏度", "key": "dpi", "type": "number",
                       "min": 200, "max": 3200, "step": 50, "unit": "DPI", "value": dpi}]), flush=True)

show()
for line in sys.stdin:            # 输入结束时循环也就结束了
    m = json.loads(line)
    if m["type"] == "set" and m["key"] == "dpi":
        dpi = m["value"]          # 在这里发给设备
        show()
```

插件意外退出时，Portside 会隔 2、5、15、60 秒重新打开它，还不行就停下来告诉用户。出错的内容在插件数据文件夹的 `error.txt` 里（设置 → 插件 → 打开它的数据文件夹）。

界面默认由 Portside 来画：这样所有插件看起来一致，插件出错也不会影响面板。确实需要自己的界面时，看下面。

### 给插件加自己的界面

行和滑块表达不了的东西（曲线、表格、设备列表），可以给插件做一份 WPF 界面，在 `plugin.json` 里写 `ui`：

```json
"ui": { "assembly": "bin\\HelloUi.dll", "type": "HelloUi.PluginView" }
```

| 名字 | 说明 |
| --- | --- |
| `ui.assembly` | 必填。插件文件夹里的 `.dll`，不能写到文件夹外面去；它和其他文件一起算进校验，改了要重新打开插件 |
| `ui.type` | 必填。程序集里的完整类型名，要有一个不带参数的构造函数 |

- `ui.type` 实现 `EdgeDock.IEmbeddedPluginUi`（`FrameworkElement CreateView(IPluginUiHost host)`）。也可以直接写一个 WPF 界面元素（`FrameworkElement`）类型，这时它的 `DataContext` 就是 `IPluginUiHost`。
- 入口在「设置 → 插件 → 展开这个插件的设置 → 打开界面」，插件卡片上也会多一个「打开界面」的小按钮。界面画在面板旁边打开的同一页里，不新开窗口，也不多一个任务栏图标。
- `ui` 和 `run` 都留着：旧版本 Portside 不认识 `ui`，会当它没写，照常运行 `run` 输出行；界面文件缺了、类型不对或者构造时抛异常，也会退回这些行并说明原因。所以用 `ui` 时不要为了让旧版本拒装而把 `needs` 抬到新版本。
- 编译时引用 `Portside.exe`（程序集名是 `EdgeDock`），目标框架 .NET Framework 4.8，不用装别的包。完整例子见 [samples/hello-ui](samples/hello-ui)。
- 界面和脚本跑在同一个进程里，权限也一样；宿主只把 `IPluginUiHost` 交给它，不把面板内部的控件交出去。界面里的异常由宿主记进 `error.log`，不会弄坏面板。

`IPluginUiHost` 里有什么：

| 成员 | 说明 |
| --- | --- |
| `PluginId` `PluginDirectory` `DataDirectory` | 插件 id、只读的插件文件夹、可写的数据文件夹（就是 `PORTSIDE_DATA`） |
| `IsDark` `Background` `Card` `Hover` `Foreground` `SubText` `Accent` `Stroke` | 当前主题的颜色，已经和底色合成实色 |
| `DpiScale` `FontScale` `FontFamily` | 面板当前的缩放、字号比例和字体；字号请乘 `FontScale` |
| `ThemeChanged` | 主题、字体、缩放或 DPI 变了时触发 |
| `Close()` | 关掉界面，回到这个插件的设置 |

### 要注意的

- 自己的数据存到环境变量 `PORTSIDE_DATA` 指的文件夹。写进插件文件夹会被当成文件改动，插件会停下。
- `.ps1` 里有中文时，保存成带 BOM 的 UTF-8。
- `.py` 和 `.js` 需要对方电脑上装了 Python 或 Node.js。想让所有人都能用，写 `.ps1`。

## 分享给大家

把你的插件文件夹提交到本仓库的 `plugins/`，发一个 Pull Request。合并后运行 `plugins/pack.ps1`，它会打包并更新 `index.json`，上传后所有人都能在「插件社区」里看到。

可以照着改的例子：[倒数日](countdown)、[磁盘空间](disk-space)、[番茄钟](pomodoro)、[鼠标调节](mouse)（有滑块、开关，一直开着）、[你好界面](samples/hello-ui)（内嵌界面）。

能力协商、旧宿主回退、审核与安全边界以及后续要加的扩展接口，建议见 [EXTENDING.md](EXTENDING.md)。
