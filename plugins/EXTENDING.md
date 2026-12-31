# 说明：本文是插件内嵌界面扩展点的设计说明与社区适配建议；标「建议 / 后续 / 二期」的内容不在本次 PR 实现范围内。

# Portside 插件社区适配与扩展点后续路线

> 配套 PR：为宿主增加「插件内嵌界面」最小扩展点，对应 Issue [#6](https://github.com/JaneHidos555/EdgeDock/issues/6)（插件在面板内嵌自定义 UI，用于外设控制中心与模块化工作区）。
> 上游基线：仓库 `JaneHidos555/EdgeDock`，main 对应 v2.12.0（`src/Program.cs:12` `AssemblyVersion("2.12.0.0")`），目标框架 .NET Framework 4.8 / WPF，Windows 10/11 x64（另带 Win7 SP1 版）。
> 本文档是 PR 的设计说明与给社区的后续建议。原则：不改动上游既有行为；旧插件在新宿主、新插件在旧宿主上均应能优雅降级。

## 0. 现状基线（v2.12.0 已核实）

| 事项 | 上游现状 | 依据 |
| --- | --- | --- |
| 插件形态 | 文件夹 + `plugin.json` + 脚本/程序（`.ps1`/`.py`/`.js`/`.exe`），脚本打印 JSON 行由宿主渲染 | `plugins/README.md` L1–3；`src/Plugins.cs` L216–236 |
| 界面归属 | 「界面由 Portside 来画，插件不能放自己的窗口控件：这样所有插件看起来一致，插件出错也不会影响面板」 | `plugins/README.md` L204 |
| 已解析字段 | id/name/author/version/description/run/needs/stay/refresh/glyph/icon/color/place/settings | `src/Plugins.cs` L72–77；`src/PluginSet.cs` L18–49 |
| 版本门槛 | `needs` 与宿主版本比较，宿主版本更低时直接标 Fault、不加载 | `src/Plugins.cs` L73；版本比较 `src/PluginCards.cs` L138–141 |
| 整包校验 | `Sum(dir)` 对目录内全部文件（含文件名）算 SHA256；任一文件改动即 `Changed`，需重新授权 | `src/Plugins.cs` L85–94、L25–26；提示文案 `src/PluginCards.cs` L116 |
| 路径限制 | `Inside()`：拒绝非法路径字符与盘符冒号，`GetFullPath` 前缀校验，且目标文件必须存在 | `src/Plugins.cs` L57–62 |
| 安装体积 | 单个 zip ≤ 20 MB；解压后全部文件合计 ≤ 60 MB（3×20 MB） | `src/Plugins.cs` L42、L269、L281 |
| 社区索引 | `index.json` 条目含 id/name/author/version/description/file/sha256/glyph/color/picture/win7；下载后按 sha256 复核 | `src/Plugins.cs` L320–340；`plugins/pack.ps1` L15–18 |
| 授权弹窗 | 打开插件前弹确认，提示「插件是别人写的程序…」；常驻插件附加后台运行说明 | `src/Plugins.cs` L356–359 |
| 数据目录 | 插件自有数据写到 `PORTSIDE_DATA`（`plugin-data/<id>`）；写插件目录会被判定文件改动而停用 | `src/Plugins.cs` L35、L233；`plugins/README.md` L208 |
| 常驻插件 | `stay:true` 进程常驻，stdin 收 `set/run/settings/show`；未知 type 跳过；退出后按 2/5/15/60 秒退避重启；错误写入 `error.txt` | `src/PluginLive.cs` L117、L146、L148–153、L87；`plugins/README.md` L184 |
| 放置位置 | `dock/card/clock/meter/app/list` | `src/PluginPlaces.cs` L16 |

## 一、能力与版本协商（needs / capabilities）

### 1.1 现有机制

- 上游只有 `needs` 一个版本门槛字段：`src/Plugins.cs` L73 读取后用 `PanelWindow.Later(needs, 宿主版本)` 判断；`Later`（`src/PluginCards.cs` L138–141）走 `Version.TryParse`，宿主版本低于声明值即抛 `Plain("需要 Portside X 或更新的版本")`，插件标 Fault。
- `needs` 表达的是「宿主最低版本」，不表达「插件用到了哪一类能力」；社区列表（`Offers/Listed`，`src/Plugins.cs` L295–333）目前也不展示能力标记，用户在旧宿主上只能安装后才看到「需要新版本」的报错。

### 1.2 建议的 plugin.json 可选字段

在不破坏旧插件的前提下，新增字段全部为**可选**，宿主只读取认识的键：

```json
{
  "id": "hello-ui",
  "name": "你好界面",
  "author": "你的名字",
  "version": "1.0",
  "description": "在 Portside 原面板内显示自己的 WPF 界面。",
  "glyph": "E76E",
  "run": "main.ps1",
  "refresh": 60,
  "needs": "2.13",
  "ui": {
    "assembly": "bin\\HelloUi.dll",
    "type": "HelloUi.PluginView"
  },
  "capabilities": ["embedded-ui"]
}
```

- `ui`：内嵌界面声明，对象，可省略。
  - `ui.assembly`：插件目录内 `.dll` 的相对路径，走 `Inside()` 约束，必须存在、必须是 `.dll`。
  - `ui.type`：程序集中的完整类型名，须有无参构造函数，实现 `EdgeDock.IEmbeddedPluginUi`。
- `capabilities`：字符串数组，声明插件依赖的能力标记（首版仅 `embedded-ui`），供宿主与社区索引做能力检测与展示；未知标记一律忽略。
- `needs`：沿用现有版本门槛。用到内嵌界面的插件应写 `"needs": "2.13"`（本 PR 落地后的首个版本基线）。

### 1.3 推荐写法与校验约定

- 版本号沿用上游两位写法（`2.11`、`2.12` 既有惯例，见 `plugins/mouse/plugin.json` L13）；宿主侧 `Version.TryParse` 能正常解析。
- 宿主校验规则建议：
  1. 解析 `ui` 时若字段类型不对、`assembly` 越界或不存在、`type` 为空，标 Fault 并给出明确文案；**不要**静默忽略后再在加载阶段崩溃。
  2. `capabilities` 中宿主不认识的标记保留在条目上但不影响加载；以后新增能力只需扩标记，不改老插件。
  3. `plugin.json` 里出现的其他未知键，维持上游现状：不读取、不报错（见 2.1）。
- 社区 `index.json` 建议记录能力标记：`pack.ps1` 在打包时把 `ui: true`、`capabilities` 写入条目（现有 `pack.ps1` L15–18 的字段清单按同样方式追加），列表卡片可展示「需要新宿主」徽标；旧宿主读到这些新字段同样忽略，不会报错。

### 1.4 为什么即使写了 `ui` 也要保留 `run` 回退

- `run` 在 v2.12.0 是必填项：`src/Plugins.cs` L72 读取，L74 用 `Inside(dir, p.Run)` 校验，找不到即抛「找不到 run 写的文件」。新宿主若放宽这一约束，旧插件链路也要继续能用；稳妥做法是带 `ui` 的插件仍提供 `run` 脚本作为回退行列表。
- 旧宿主不认识 `ui`，只能执行 `run`；宿主侧内嵌界面加载失败时，也回退到 `run` 输出的行列表（见第二节）。一条插件链路同时服务两条渲染路径。

## 二、旧宿主优雅回退

### 2.1 旧宿主（<2.13）遇到新插件的行为预测

已核实 `Load`（`src/Plugins.cs` L64–82）只对已知键调用 `Str(...)` / `TryGetValue`，没有枚举 `d.Keys()` 做白名单校验，因此：

- `ui`、`capabilities` 等未知字段会被直接忽略，**不会因未知键报错**。
- 但 `run` 仍被校验：缺 `run` 或 `run` 文件不存在，旧宿主照常标 Fault「找不到 run 写的文件」。
- 若 `needs` 写了 `2.13`，旧宿主在 L73 版本门槛处即拦截，文案「需要 Portside 2.13 或更新的版本」。

结论：新插件要在旧宿主上有可用降级，必须同时满足 `run` 脚本存在；是否在旧宿主上拦截，由 `needs` 决定。

### 2.2 插件侧降级做法

- 保留 `run` 脚本：输出一行入口提示（如「此界面需要 Portside 2.13 及以上版本」）或可用的精简行列表；有常驻能力需求的可继续用 `stay:true` + stdin 协议。
- 同一份插件目录同时包含：`plugin.json`、`run` 回退脚本、`bin/` 下的界面 DLL。旧宿主只看见脚本链路，新宿主优先内嵌界面、失败退回脚本链路。
- 提示文案放在行 `title`/`sub` 里即可，沿用现有行渲染；不要在回退脚本里弹窗或自建窗口。

### 2.3 宿主侧失败回退

内嵌界面属于新增加载路径，建议所有失败点都回退到行列表，不拖垮面板（延续上游「插件出错不影响面板」的原则，`plugins/README.md` L204）：

| 失败点 | 建议行为 |
| --- | --- |
| DLL 文件缺失 / 路径越界 / 非 `.dll` | 安装或加载阶段标 Fault，文案指明 `ui.assembly` 问题；不进入加载 |
| 类型找不到 / 不实现 `IEmbeddedPluginUi` / 无参构造不可用 | 记错误日志，回退到 `run` 行列表，卡片上显示一行可点开的故障提示 |
| 构造函数 / `CreateView` 抛异常 | 同上；异常写进插件数据目录 `error.txt`（沿用 `PluginLive.cs` L87 的记录位置与格式） |
| 界面实例后续事件抛异常 | 宿主分发事件时 try/catch，隔离单个插件，不影响其他插件与主面板 |
| 视图关闭、插件停用、卸载、重读 | 释放界面实例；如有 `IDisposable` 实现则调用；清理引用后再走 `Plugins.Scan()` 既有链路 |

### 2.4 常驻插件与设置页的兼容注意点

- `stay:true` 常驻进程的生命周期由现有 `Keep/Open/Drop/End`（`src/PluginLive.cs` L122–136）管理；内嵌界面只是新增一个展示层，不应另起常驻进程。界面关闭后，常驻脚本是否继续运行沿用现有 `stay` 语义。
- 设置项仍走现有 `settings` schema（`switch/number/choice/text/list`，最多 30 项，`src/PluginSet.cs` L18–49），经 `PORTSIDE_SETTINGS` 下发；界面 DLL 内需要读取的设置由宿主经契约接口传入，不绕过现有存储。
- 插件数据继续写 `PORTSIDE_DATA`（`plugin-data/<id>`），界面 DLL 不得写插件安装目录——写入会触发整包哈希变化，导致插件被判定 `Changed` 而停用（`src/Plugins.cs` L25–26；`plugins/README.md` L208）。
- 标准输入协议未来若新增消息类型，遵循既有约定：不认识的 type 跳过（`plugins/README.md` L184）。

## 三、插件目录、审核与安全边界

### 3.1 现有安全基线（上游已实现）

- 插件是普通程序，打开后能读写本机文件、上网；安装前由授权弹窗明示（`src/Plugins.cs` L348、L356–359）。
- 整包哈希 `Sum(dir)`：目录内所有文件（含文件名）纳入 SHA256，文件变更即需重新授权（`src/Plugins.cs` L85–94、L25–26）。
- 安装 zip 限 20 MB、解压合计限 60 MB（`src/Plugins.cs` L269、L281）；社区下载包再按 `index.json` 的 `sha256` 复核（`src/Plugins.cs` L335–340）。
- 脚本路径、图标路径、行内图标路径均经 `Inside()` 限制在插件目录内（`src/Plugins.cs` L57–62）。

### 3.2 引入 `ui.assembly` 后的安全边界建议

1. **路径约束**：`ui.assembly` 必须走同一套 `Inside()` 校验，禁止 `..` 跳出、禁止绝对路径、禁止盘符冒号；目标必须是存在的 `.dll` 文件。
2. **纳入整包哈希**：DLL 位于插件目录内，自动被 `Sum(dir)` 覆盖；替换 DLL 即算文件变更，需重新授权。不需要为 DLL 单独维护一套哈希。
3. **加载方式**：建议 `Assembly.Load(File.ReadAllBytes(...))` 字节数组加载，避免锁定 DLL 文件，便于插件目录被覆盖升级、删除与重读；不要直接 `Assembly.LoadFrom`（会锁住文件句柄）。
4. **授权提示升级**：现有弹窗文案（`Stranger`）说明插件是别人写的程序；带 `ui` 的插件加载可执行界面代码，建议在确认弹窗中追加一句明确提示，如「此插件包含可执行界面代码，将在面板内加载其界面」，与常驻插件的附加说明同层级处理（`src/Plugins.cs` L358）。
5. **不开放的能力**：首版不允许插件创建顶层窗口、任务栏项、独立进程或改写宿主主面板；界面只能放在宿主提供的内容区容器内。
6. **数据隔离**：界面 DLL 的可写数据目录仍限定在 `plugin-data/<id>`；宿主契约只暴露只读安装目录与可写数据目录，不向插件开放宿主进程的其他路径。

### 3.3 后续可演进的安全措施（非首版必须）

- **签名校验**：未来可在 `index.json` 记录插件作者公钥/签名，宿主校验 DLL 签名；首版先沿用现有 sha256 整包复核。
- **沙箱隔离**：长期可考虑把界面程序集放到受限 AppDomain 或独立进程承载；当前 WPF 控件嵌入要求同进程同线程，首版不做。
- **社区审核字段**：`index.json` 条目可逐步增加 `ui: true`、`capabilities`、`sha256`（已有）、`minHost` 等标记，供列表筛选与审核留痕。

### 3.4 社区提交与审核流程建议

现有流程（`plugins/README.md` L212–214；`plugins/pack.ps1`）：插件文件夹提交到 `plugins/` 并发 PR → 合并后运行 `pack.ps1` 打包并更新 `index.json`。建议配套审核清单：

- [ ] `plugin.json` 的 `id` 与文件夹名一致（`pack.ps1` L8 已强制）；id 符合小写字母/数字/`-`/`_` 规则（`src/Plugins.cs` L71）。
- [ ] `run` 脚本存在且可在无内嵌界面能力的宿主上输出降级行列表。
- [ ] 带 `ui` 时：`ui.assembly` 为目录内 `.dll`、`ui.type` 为完整类型名、`needs` 写明 2.13；`bin/` 内无多余调试符号与临时文件。
- [ ] 图标符合规范（256×256 PNG、圆角、≤50 KB，`plugins/README.md` L52）；`description` 一句话说清用途。
- [ ] 安装体积在 20 MB / 60 MB 限额内；无写插件目录的逻辑；自有数据落到 `PORTSIDE_DATA`。
- [ ] 社区条目 `sha256` 由 `pack.ps1` 重新生成；未手改 `index.json`。
- [ ] 常驻插件在脚本退出、stdin 结束时能自行清理设备连接（沿用现有 `PluginLive` 生命周期约定）。

## 四、后续更强功能预留的扩展接口（roadmap）

### 4.1 兼容原则（先于具体接口）

- **只增不改**：后续版本只新增字段、事件与接口方法，不修改既有字段含义；旧宿主忽略未知键，旧插件不被新宿主判定异常。
- **能力检测**：宿主与插件双向用 `capabilities` / 接口实现检测能力，不硬编码版本号假设。
- **未知忽略**：`plugin.json` 未知键、stdin 未知 type、契约上未实现的成员，一律跳过或回退，不报错。

### 4.2 现在就能落地的最小扩展点（本 PR 范围）

- `ui.assembly` / `ui.type` 声明；宿主在设置展开区旁的内容区内嵌 WPF `FrameworkElement`，带返回按钮。
- 契约接口 `EdgeDock.IEmbeddedPluginUi`（创建视图）与 `EdgeDock.IPluginUiHost`（宿主侧能力：插件标识、只读安装目录、可写数据目录、主题色、DPI/字号缩放、主题变化事件、关闭视图）。
- 失败回退行列表；DLL 字节数组加载；纳入整包哈希。

### 4.3 后续可演进的接口建议

| 方向 | 建议命名（草案） | 说明 | 阶段 |
| --- | --- | --- | --- |
| 界面尺寸 | `ui.width` / `ui.minWidth` / `ui.height` | 插件声明首选宽度与最小宽度；宿主在面板宽度不足时回退滚动或压缩。首版可先由视图自管尺寸。 | 二期 |
| 多页面/子视图 | `ui.pages` 或视图内自管导航 | 设备分组、详情页、二级菜单等；首版视图内部自行组织，宿主只提供单页容器。 | 二期 |
| 宿主→插件事件 | `ThemeChanged` / `Show` / `Hide` / `Resize` | 主题切换、面板呼出/收起、容器尺寸变化通知；`ThemeChanged` 首版先留，其余按需加。 | 二期 |
| 插件↔宿主能力声明 | `capabilities`（双向） | 宿主向插件公布可用事件与接口版本；插件声明依赖项；配合 `needs` 做协商。 | 二期 |
| 插件间通信 | 宿主中转的消息总线（事件名 + payload） | 未来插件之间联动（如一个插件选设备、另一个显示状态）；首版不开放。 | 三期 |
| 模块停靠/浮动 | 视图请求宿主把区块弹出为置顶浮窗、再回停 | 对应模块化工作区诉求；需要宿主窗口模型支持，首版不开放，独立浮窗仍由插件自行以独立程序承担。 | 三期 |
| 更多行内控件 | `text` 输入、`key` 按键捕获、`graph` 曲线编辑 | 丰富脚本链路表达力；与内嵌界面两条路径并行演进。 | 二期 |

### 4.4 命名与版本约定

- 契约程序集标识沿用宿主程序集（命名空间 `EdgeDock`，见 `src/Program.cs` L9 注释）；插件 DLL 编译时引用宿主 `Portside.exe`，运行时绑定到已启动宿主。
- 契约接口建议预留版本探测成员（如接口版本号属性），后续新增方法走新接口或默认实现，避免老插件编译后被新宿主强行调用不存在的成员。
- 所有新增字段先在 `plugins/README.md` 登记，标注最低宿主版本（沿用 `needs` 说明惯例，`plugins/README.md` L57）。

## 附 A：PR 描述建议文本（约 300–500 字）

```
## 插件内嵌界面扩展点（最小实现）

对应 Issue #6：为外设控制中心与模块化工作区场景，给宿主增加插件内嵌自定义 UI 的最小扩展点，保留现有「行列表」插件链路完全不变。

### 改了什么
- plugin.json 新增可选 `ui` 字段：`{ "assembly": "bin\\Xxx.dll", "type": "Ns.Type" }`；`ui.assembly` 走现有 `Inside()` 目录约束，必须为目录内存在的 .dll，并自动纳入 `Sum(dir)` 整包哈希校验。
- 宿主在插件设置展开区增加「打开界面」入口，在原面板旁的同一侧内容区内嵌插件提供的 WPF FrameworkElement，带返回按钮；不新开顶层窗口、不产生第二任务栏项、不启动额外进程。
- 新增契约接口 `EdgeDock.IEmbeddedPluginUi` / `EdgeDock.IPluginUiHost`，目标框架 .NET Framework 4.8 / WPF；宿主向视图提供插件标识、只读安装目录、可写数据目录、主题与缩放信息及关闭能力。
- 加载失败（DLL 缺失/越界、类型不对、构造抛异常）一律回退到 `run` 脚本输出的行列表，错误由宿主记进 `error.log`（`Util.Log`），不影响主面板与其他插件。

### 兼容性
- 旧插件无 `ui` 字段，行为与 v2.12.0 完全一致；旧宿主忽略未知 JSON 字段，不报错。
- 带 `ui` 的插件仍提供 `run` 脚本作为旧宿主与失败场景的回退；使用本能力的插件 `needs` 写 2.13。

### 怎么测试
1. 附带 hello-ui 示例插件：安装并打开，点入口在原面板内容区看到内嵌视图，返回按钮回到插件设置。
2. 回退：临时改名/移走 DLL，确认回退行列表并显示故障提示；在 2.12.0 宿主上安装，确认只走 `run` 降级行、不报错。
3. 隔离：界面事件抛异常时不影响其他插件与面板；停用/卸载/重读后视图实例被释放。
4. 哈希与授权：改动插件目录内任一文件，按现有流程要求重新授权。

后续社区适配、安全边界与 roadmap 建议见 plugins/EXTENDING.md。
```

## 附 B：Issue #6 跟进评论草稿

```
已提交 PR：在 v2.12.0 基础上加了插件内嵌界面的最小扩展点——plugin.json 可选 ui.assembly/ui.type，宿主在面板内同页内嵌插件 WPF 视图，带返回按钮；加载失败自动回退到现有行列表，旧插件与旧宿主不受影响。配套的能力协商、安全边界和后续模块化接口建议整理在 PR 文档里，欢迎评审指正。
```
