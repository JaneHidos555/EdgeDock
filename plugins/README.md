# Portside 插件

插件是一个文件夹，里面有一个 `plugin.json` 和一个脚本。脚本打印几行 JSON，Portside 就把它们显示成面板里的一组。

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
| `icon` | 用自己的图片做图标，写文件名 |
| `win7` | 在 Windows 7 上不能用就写 `false` |

### 输出的每一行

| 名字 | 说明 |
| --- | --- |
| `title` | 必填，显示的文字 |
| `sub` | 右边的小字 |
| `glyph` / `icon` | 这一行自己的图标 |
| `open` | 点一下打开网址、文件或文件夹 |
| `copy` | 点一下复制这段文字 |
| `run` | 点一下带着这些参数再运行一次脚本，新的输出马上显示。写文字或数组 |
| `key` | 标题会变的行，用它记住排序 |

输出一个数组，或者 `{"rows": [...]}`，编码用 UTF-8。15 秒没有结果会被停下，最多显示 100 行。

### 要注意的

- 自己的数据存到环境变量 `PORTSIDE_DATA` 指的文件夹。写进插件文件夹会被当成文件改动，插件会停下。
- `.ps1` 里有中文时，保存成带 BOM 的 UTF-8。
- `.py` 和 `.js` 需要对方电脑上装了 Python 或 Node.js。想让所有人都能用，写 `.ps1`。

## 分享给大家

把你的插件文件夹提交到本仓库的 `plugins/`，发一个 Pull Request。合并后运行 `plugins/pack.ps1`，它会打包并更新 `index.json`，上传后所有人都能在「插件社区」里看到。

可以照着改的例子：[倒数日](countdown)、[磁盘空间](disk-space)、[番茄钟](pomodoro)。