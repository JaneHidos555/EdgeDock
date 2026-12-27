using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using WF = System.Windows.Forms;

namespace EdgeDock
{
    // The "about" page of the settings: version, log, what has changed, and the way out.
    public partial class PanelWindow
    {
        // Newest first. Each line is a title and what it means for the user.
        static readonly string[][] Changes =
        {
            new[] { "v1.9.8",
                "兼容新旧更新地址|为项目迁移到 Portside 做准备。程序文件名、设置和暂存位置保持不变。" },
            new[] { "v1.9.7",
                "工作区连着跳不再卡住|以前上一个没恢复完，再点别的没反应。现在后点的优先，马上转过去。",
                "托盘图标不再漏掉|有些软件（比如用管理员身份运行的）不会重新报图标，以前就一直缺着。现在系统托盘里有的都会补上，点一下打开。",
                "点了就有反应|点提醒卡片直接打开新消息；点微信、QQ 或任何托盘图标，软件没动静时会自动换别的方式打开。" },
            new[] { "v1.9.6",
                "没有消息不再乱弹提醒|窗口想到最前面却被系统拦下时，也会像来消息一样闪，以前会误弹。微信这类软件现在只认托盘图标闪动。" },
            new[] { "v1.9.5",
                "其他地区的时间可以直接删|右键那个地区的时间，就能删除或改名，不用再去设置里找。" },
            new[] { "v1.9.4",
                "工作区可以不恢复叉掉的窗口|每个工作区多了一个开关「重新打开叉掉的窗口」。关掉后，只恢复还开着的。" },
            new[] { "v1.9.3",
                "恢复工作区时窗口会到最前面|以前窗口归了位，却可能压在正在用的窗口后面，看着像没反应。",
                "识别更准|铺满屏幕垫在后面的窗口也会记下，其他软件的悬浮条不再混进来。" },
            new[] { "v1.9.2",
                "工作区自动识别眼前的窗口|只恢复保存时看得见的窗口，不用先去最小化。被挡住的收在「其他开着的窗口」里，需要再打开。" },
            new[] { "v1.9.1",
                "工作区只恢复要用的|每一项都有开关。摆在桌面上的默认恢复，保存时最小化的单独列出、默认不恢复。" },
            new[] { "v1.9.0",
                "工作区|把现在打开的应用、网页、文件夹和窗口位置存成一组，在面板底部点一下就恢复。已经开着的只归位，不会重复打开。",
                "可以自己改|往工作区里加网页和文件，去掉不要的，还能让恢复时其他窗口自动最小化。" },
            new[] { "v1.8.5",
                "提醒显示软件的名字|左边的提醒卡片和音量合成器，改用开始菜单里的名字，不再出现 WeChatAppEx 这样的程序名。",
                "每个软件单独开关|设置 → 通用 → 新消息提醒 里，可以选哪些软件能提醒。" },
            new[] { "v1.8.4",
                "直接拖进文件夹|暂存里的图片和文件，拖到左侧的文件夹图标上松手，就复制进那个文件夹；停一下会打开它，可以继续往里拖。拖到两个图标之间才是加到文件架。",
                "固定暂存后左边能出来|隐藏任务栏时，固定暂存后碰左边缘没有反应，已修好；从暂存拖着文件碰左边缘，面板也会出来。" },
            new[] { "v1.8.3",
                "单击选中，双击打开|文件夹页面里的文件改成和资源管理器一样：单击选中，双击或按回车打开，选中的有明显的框，Ctrl + C 直接复制。",
                "截图能贴进文件夹|暂存里复制的图片，或者刚截的图，在文件夹页面里粘贴就会存成图片文件。",
                "叉掉暂存就全收走|固定暂存后点叉，左边的面板马上一起收走，不再留着。" },
            new[] { "v1.8.2",
                "固定暂存不乱跳|点图钉时暂存先留在原处，等鼠标移开，左边才收起来、暂存才靠到左边；取消固定时也不会突然移动。" },
            new[] { "v1.8.1",
                "只固定暂存|点暂存上的图钉，左边的面板会收起来，只留下暂存；鼠标碰一下屏幕左边缘，面板再滑出来。关掉暂存，固定也一起取消。",
                "暂存能调宽度|拖暂存的右边缘就能变宽变窄，双击恢复；设置 → 大小 里也能调。" },
            new[] { "v1.8.0",
                "应用能换图标|几个应用图标长得一样时，右键选“换图标”：可以加底色、换符号、写字，或者用自己的图片。",
                "其他地区的时间|右键顶部的时间就能添加，纽约、伦敦、东京这些城市的时间显示在下面，夏令时自动算。",
                "新消息提醒|托盘图标或任务栏按钮闪烁时，屏幕左边会弹出一张小卡片，点一下就打开；可以关掉，也可以只关某个软件。",
                "选浏览器|每个网站都能指定用哪个浏览器打开，也可以设一个默认的。",
                "收尾更利落|面板滑出来后马上就能用，不会再顿一下；悬停预览也不用等别的软件回应。",
                "悬停预览分开关|列表和应用图标的悬停预览现在可以分别打开或关闭。" },
            new[] { "v1.7.6",
                "点图片放大看|暂存里点图片本身就放大，滚轮缩放、按住拖动，点一下或按 Esc 关掉；点图片以外的地方照旧是复制。",
                "表情能排序|在表情框里按住一个就能拖到别的位置，常用的拖到第一排，下次打开还是这个顺序。" },
            new[] { "v1.7.5",
                "暂存能贴表情|每条内容最右边多了笑脸按钮，点开就能贴 ✔、✕ 和彩色表情，再点一下取消。打了 ✔ 的会变淡，打了 ✕ 的在时间轴上标红。",
                "只看没解决的|贴过标记后，上方会出现筛选：全部、未解决，或者只看某一种表情。",
                "暂存打开不再跳|以前滑出来时先显示最早的内容，停下后才跳到最新的；现在一出来就在最新的位置。" },
            new[] { "v1.7.4",
                "拖着也能滚|按住左键框选或拖文件时，滚轮照样能上下翻，文件多的时候不用先松手。",
                "标签图标|文件夹标签换成单色图标，不再刺眼。" },
            new[] { "v1.7.3",
                "切换不再闪|换标签、换文件夹、换设置分类时，文字不会再突然变粗一下，点下去就开始过渡。" },
            new[] { "v1.7.2",
                "文件夹标签页|文件夹页面能同时开几个文件夹，点标签切换，文件可以直接拖到另一个标签里；关掉软件再打开，标签还在。" },
            new[] { "v1.7.1",
                "再点一下就收起|点窗口、网页或应用图标会显示它，再点一下就收回去，和任务栏一样；窗口会缩到左边，不再往下跑。",
                "压缩和解压|文件夹页面里右键文件就能压缩成 ZIP 或解压，支持 ZIP、RAR、7Z、TAR 等，可以取消，也可以撤销。" },
            new[] { "v1.7.0",
                "耳机连接马上显示|蓝牙页改看耳机的声音有没有接上，连上或断开后不到一秒就更新，不再一直停在“正在断开”。",
                "托盘图标补全|修好有些软件的托盘图标不显示的问题；启动时漏掉的，会自己补回来。" },
            new[] { "v1.6.9",
                "切换页面不再闪|新旧页面直接互相过渡，中间不再白一下，顶部没变的按钮也不会跟着闪；连着点几个文件夹，会从当前画面接着走。",
                "电源菜单|控制中心右上角多了电源按钮，可以锁定、睡眠、关机、重启。" },
            new[] { "v1.6.8",
                "不用再开资源管理器|在打开的文件夹里右键，可以重命名、删除、复制路径、选择打开方式、看属性；点上方的加号，可以新建文件夹和文本文档，按名称、大小、类型排序。",
                "弄错了能撤销|复制、移动、重命名、删除、新建之后，点下方的“撤销”或按 Ctrl + Z 就能退回去。删除的文件先进回收站。",
                "更多快捷键|选中文件后，F2 重命名，Delete 删除；Ctrl + Shift + N 新建文件夹。",
                "蓝牙页马上就开|修好在一些电脑上要等一分钟才显示设备的问题；蓝牙和 Wi-Fi 的开关一点就有反应，面板不再卡住。",
                "右键菜单更清楚|修好菜单停在半透明、和后面的字叠在一起的问题。" },
            new[] { "v1.6.7",
                "改名 Portside|EdgeDock 改叫 Portside，意思是船的左侧，也有靠岸的意思。设置和暂存都还在；程序文件暂时还叫 EdgeDock.exe，方便旧版本更新。",
                "点完不收起|点开窗口、应用或文件后，面板会留着，可以接着点，鼠标移开才收起。喜欢以前那样的，在“通用”里打开“点开东西后马上收起”。",
                "启动台分类|分成我的应用、游戏、Windows 自带和附带小工具，日常软件不再和系统程序混在一起；放错了的，右键可以换一类。",
                "输入路径直接跳转|文件夹上方多了一栏，粘贴路径后回车就到；也可以搜这个文件夹里的文件，包括下面几层。",
                "图标更清楚|修好截图工具、记事本等 Windows 自带程序图标发糊的问题。" },
            new[] { "v1.6.6",
                "文件夹里能拖入和粘贴|把文件拖进打开的文件夹就能放进去，停在子文件夹上会自动打开；也能复制、剪切、粘贴，和资源管理器互通。文件夹有变化时，面板里会自动刷新。",
                "暂存可以换位置|在设置的“暂存”里选一个文件夹，已经存下的图片会一起搬过去。",
                "暂存不会越攒越多|能看到占了多少空间，可以让 30 天、90 天或 1 年以前的内容自动清理；默认不清理，加了标记的会留下。",
                "呼出不再闪|修好在一些电脑上，面板滑出之前会先闪一下上次画面的问题；关闭页面时的淡出也更平顺。",
                "更省内存|面板收起几秒后就把内存还给系统。" },
            new[] { "v1.6.5",
                "呼出更顺|面板按屏幕的刷新率滑动，加载内容时也不掉帧；第一次呼出、第一次打开设置不再顿一下。",
                "收起更跟手|面板和右边的页面收得更快，中途再呼出会从当前位置折回来。",
                "声音和蓝牙直接调|控制中心里点声音，可以换播放设备、单独调每个软件的音量；点蓝牙，可以看电量，连接或断开耳机。",
                "全新的过渡动画|换成真正的弹簧运动：页面先到，里面的内容一行行跟上，换页时新旧画面自然交接，呼出时也不再闪一下。",
                "节电模式一点就开|插着电也能直接打开或关闭，不用再去 Windows 设置里点。",
                "滚轮调音量和亮度|鼠标放在声音或亮度条上，滚一下就能调；接了两块屏，复制画面时也能分别调亮度。",
                "应用图标也能预览|鼠标停在应用图标上，看到它开着的每个窗口，点一下切过去。",
                "更多窗口能预览|后台标签页和最小化的窗口，会显示上次看到的画面。画面只在内存里，退出就没了。" },
            new[] { "v1.6.4",
                "不再闪一下|拖动面板大小、调整外观后，右边打开的页面保持不动，也停在原来的位置。",
                "试看动画更连贯|选过渡动画的样式时，页面先离开再进来，中间不再空一下。" },
            new[] { "v1.6.3",
                "图标更清楚|修好 v1.6.1 起小图标发糊、细线条糊成一团的问题。",
                "一起滑出|面板和右边上次打开的页面（比如暂存）现在一起滑出来，不再分两次弹出。" },
            new[] { "v1.6.2",
                "检查更新一步到位|点“检查更新”，有新版本就直接下载、安装并重启，不用再点第二次。",
                "更新更稳|旧的程序文件被占用时，也能换上新版本。" },
            new[] { "v1.6.1",
                "高分屏更清晰|2K、4K 屏幕开了 125%、150% 等缩放时，图标按屏幕的实际像素来取，内容也对齐到整个像素，不再发糊；调整“整体缩放”后文字也一样清楚。",
                "过渡动画|面板滑出和收回带淡入淡出；页面展开、关闭、切换，以及分组折叠都有了过渡。在“通用”里可以选滑动、淡入、缩放、回弹、上浮五种样式和快慢，也可以关掉。",
                "跟随刷新率|页面动画按显示器自己的刷新率走，不用每一帧重画整页，2K、4K 和高刷新率屏幕上也更顺。",
                "修好边角|面板接近屏幕高度时，下面四个角不再露出深色的缺口，四周也没有黑线了；在缩放不同的两台显示器之间切换时，右边的页面不再被切掉一截。" },
            new[] { "v1.6.0",
                "一次选多个文件|打开文件夹后，在图标旁边的空白处按住左键拖一个框，或者按住 Ctrl、Shift 点选；选好后可以一起拖出去、复制或存入暂存。",
                "自动更新|有新版本时在后台下载，面板收起没人用的时候自动换上；也可以在“关于”页手动检查，或者关掉自动更新。",
                "开源了|代码放在 GitHub 上，“关于”页可以直接打开，欢迎点一颗 Star。" },
            new[] { "v1.5.3",
                "用户交流群|在“关于”页点开就能看到二维码。" },
            new[] { "v1.5.2",
                "应用区可以折叠|点“应用”右边的箭头收起或展开，下次打开还是你上次的样子。" },
            new[] { "v1.5.1",
                "深色更好看|深色玻璃不再发灰，边缘也干净了；强调色在深色里更鲜亮。" },
            new[] { "v1.5.0",
                "文件夹直接在面板里打开|双击文件夹会在原处进入下一级，点左上角的箭头、在顶部空白处右键，或按鼠标侧键，都能回到上一级；要用资源管理器，点右上角的文件夹图标。",
                "文字不再跳动|修复滚动停下后，文字还会模糊、跳动一两秒的问题，字也更清楚。",
                "文件夹图标不再带黑底|缩略图有问题的文件夹，改用普通文件夹图标。" },
            new[] { "v1.4.0",
                "整套界面重做|每组内容放进一张白色卡片，图标不再各带一个灰底，层次更清楚；玻璃和深色也一起调整了。",
                "菜单和弹窗|右键菜单、改名、确认、快捷键这些窗口换成和面板一致的样式。",
                "Muse 等商店应用|exe 里没带图标的程序，现在显示它真正的图标和名字。",
                "暂存的新图标|左上角换成彩色收纳盒，和文件夹图标一眼就能分开。",
                "开关和滑块|打开和关闭一眼就能分清，选中的选项更明显。" },
            new[] { "v1.3.0",
                "启动台|按 Alt + Q 或点放大镜，打几个字就能找到应用，回车打开；支持拼音和首字母，桌面上的快捷方式也找得到。" },
            new[] { "v1.2.0",
                "换屏不再变糊|接上或拔掉显示器后，面板会按新屏幕的缩放重新画，不用重开。",
                "记住上次的位置|面板收起再出来，打开的文件夹、暂存和翻到的位置都还在。",
                "修改暂存的文字|文字卡片上多了编辑按钮，改完回车保存。",
                "文件架换图标|文件夹可以换颜色、加符号或文字、用自己的图片，还能在图标下面显示名字。",
                "滚动更顺|滚轮改成平滑滚动，图片多的时候也不卡。",
                "节电模式直接切换|用电池时在控制中心点一下就行；插着电源时仍要去 Windows 设置里开。" },
            new[] { "v1.1.0",
                "设置分类|设置按通用、外观、大小、显示内容、网站和应用、关于分开，不用一直往下滑。",
                "关于页面|可以查看版本和更新日志，打开或清空错误日志，导出诊断信息。",
                "呼出更灵敏|鼠标碰一下左边缘就会出来，不用再停一会儿。",
                "复制不再卡住|别的程序占着剪贴板时，面板也能照常使用。",
                "按时收回|修复面板有时一直留着的问题；固定后左下角会显示图钉，点一下就取消。" },
            new[] { "v1.0.0",
                "侧边栏|网页、对话、笔记和窗口排成一列，点一下就切过去，可以拖动排序、自建分组。",
                "文件架|常用文件夹和文件放在左侧，点开就能用，也能拖着文件放进窗口。",
                "暂存|文字、图片和文件先放一放，支持多个对话和时间轴。",
                "控制中心|调亮度和音量，开关 Wi-Fi、蓝牙和深色模式，查看月历。",
                "任务栏和托盘|可以隐藏系统任务栏，托盘图标也能在面板里点。",
                "外观|经典、液态玻璃、磨砂玻璃三种质感，颜色、字体和大小都能调。" }
        };
        bool allChanges;

        void AboutPage(Panel p)
        {
            var c = Store.C;
            var g = Group(p); ((Border)g.Parent).Margin = new Thickness(0, 6, 0, 0);
            var top = new DockPanel { Margin = new Thickness(10, 10, 10, 11) };
            var logo = Ui.Img(48); Icons.Shell(logo, System.Reflection.Assembly.GetExecutingAssembly().Location);
            logo.Margin = new Thickness(0, 0, 13, 0); top.Children.Add(logo);
            var name = new StackPanel { Orientation = Orientation.Horizontal };
            name.Children.Add(Ui.Text("Portside", 16, Theme.Text, true));
            name.Children.Add(new Border { Background = Theme.Hover, CornerRadius = new CornerRadius(9), Padding = new Thickness(8, 1, 8, 2), Margin = new Thickness(9, 1, 0, 0), Child = Ui.Text(Program.Version, 11.5, Theme.Sub, true) });
            var about = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            about.Children.Add(name); about.Children.Add(Note("窗口、文件、暂存，都收在屏幕左边。"));
            top.Children.Add(about); g.Children.Add(top);

            g = Group(p); ((Border)g.Parent).Margin = new Thickness(0, 10, 0, 0);
            if (Fold(g, "group", "\uE716", "用户交流群", "遇到问题、想要新功能，都可以来群里聊聊"))
            {
                if (DateTime.Today <= GroupUntil) Codes(g, "group.png|微信扫码进群|" + GroupUntil.ToString("M 月 d 日") + "前有效");
                else { var late = Note("这个二维码已经过期了。请更新到新版本，或者找发给你软件的人要一个新的。"); late.Margin = new Thickness(37, 0, 12, 12); g.Children.Add(late); }
            }
            if (typeof(PanelWindow).Assembly.GetManifestResourceInfo("wechat.png") != null && Fold(g, "tip", "\uEB51", "打赏作者", "觉得好用的话，请作者喝杯咖啡")) Codes(g, "wechat.png|微信|", "alipay.png|支付宝|");

            var star = Line(g, "觉得 Portside 还不错？", Ui.Glyph("\uE8A7", 13, Theme.Sub), "去 GitHub 给它一颗 Star");
            var i = Ui.Glyph("\uE734", 16, Theme.Accent); i.Margin = new Thickness(1, 0, 12, 0); DockPanel.SetDock(i, Dock.Left); star.Children.Insert(0, i);
            star.Background = Brushes.Transparent; Ui.Click(star, () => { Util.Start(Updater.Home); Leave(); });

            UpdateLines(p);

            Heading(p, "问题排查");
            g = Group(p);
            Toggle(g, "记录错误日志", !c.NoLog, v => { c.NoLog = !v; Store.Save(); ShowSettings(); }, "程序出错时记在这台电脑上，不会上传。");
            long size = File.Exists(Util.LogFile) ? new FileInfo(Util.LogFile).Length : 0;
            var acts = new StackPanel { Orientation = Orientation.Horizontal };
            if (size > 0)
            {
                acts.Children.Add(Act("查看", () => { Util.Start(Util.LogFile); Leave(); }));
                acts.Children.Add(Act("清空", () => { try { File.Delete(Util.LogFile); } catch (IOException e) { Held(() => Ui.Say("清空失败：" + e.Message)); } ShowSettings(); }));
            }
            Line(g, "日志文件", acts, size == 0 ? "没有记录到错误" : "当前 " + (size < 1024 ? "1" : (size / 1024).ToString()) + " KB，最多约 200 KB");
            Line(g, "诊断信息", Act("导出…", ExportReport), "版本、系统和错误日志，存成一个文本文件，方便反馈问题。");
            Line(g, "配置文件夹", Act("打开", () => { Util.Start(Store.Dir); Leave(); }), "设置和暂存的内容都在这里。");

            Heading(p, "更新日志");
            g = Group(p);
            foreach (var v in allChanges ? Changes : Changes.Take(1))
            {
                if (g.Children.Count > 0) g.Children.Add(new Border { Height = 1, Background = Theme.Line, Margin = new Thickness(9, 4, 9, 4) });
                var head = Ui.Text(v[0], 13, Theme.Text, true); head.Margin = new Thickness(9, 7, 9, 3); g.Children.Add(head);
                foreach (string line in v.Skip(1))
                {
                    var part = line.Split('|');
                    var row = new DockPanel { Margin = new Thickness(10, 2, 9, 5) };
                    row.Children.Add(new TextBlock { Text = "•", FontSize = 12 * Theme.FontScale, Foreground = Theme.Sub, Width = 13 });
                    var t = Note(""); t.Margin = new Thickness(0);
                    t.Inlines.Add(new Run(part[0] + "　") { Foreground = Theme.Text, FontWeight = FontWeights.SemiBold });
                    t.Inlines.Add(new Run(part[1]));
                    row.Children.Add(t); g.Children.Add(row);
                }
            }
            var more = Act(allChanges ? "只看最新版本" : "显示全部 " + Changes.Length + " 个版本", () => { allChanges = !allChanges; ShowSettings(); });
            more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(2, 5, 0, 0); p.Children.Add(more);

            g = Group(p); ((Border)g.Parent).Margin = new Thickness(0, 12, 0, 0);
            Line(g, "退出 Portside", Act("退出", () => Application.Current.Shutdown(), Danger), "要再打开，双击 EdgeDock.exe。");
        }

        // WeChat lets a group code live for a week; a new version brings a new one.
        static readonly DateTime GroupUntil = new DateTime(2026, 12, 30);
        readonly HashSet<string> aboutOpen = new HashSet<string>();

        // A line that opens to show more below it.
        bool Fold(Panel g, string id, string glyph, string label, string note)
        {
            bool open = aboutOpen.Contains(id);
            var d = Line(g, label, Ui.Glyph(open ? "\uE70D" : "\uE76C", 10, Theme.Sub), note);
            var i = Ui.Glyph(glyph, 16, Theme.Accent); i.Margin = new Thickness(1, 0, 12, 0); DockPanel.SetDock(i, Dock.Left); d.Children.Insert(0, i);
            d.Background = Brushes.Transparent;
            Ui.Click(d, () => { if (!aboutOpen.Remove(id)) aboutOpen.Add(id); ShowSettings(); });
            return open;
        }

        // Codes to scan, always dark on white. Each is a file, a name and a remark.
        static void Codes(Panel g, params string[] codes)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 12) };
            double size = codes.Length > 1 ? 122 : 186;
            foreach (string c in codes)
            {
                var part = c.Split('|');
                var pic = new BitmapImage();
                using (var s = typeof(PanelWindow).Assembly.GetManifestResourceStream(part[0])) { pic.BeginInit(); pic.CacheOption = BitmapCacheOption.OnLoad; pic.StreamSource = s; pic.EndInit(); }
                pic.Freeze();
                var img = Ui.Img(size); img.Source = pic;
                var one = new StackPanel { Margin = new Thickness(7, 0, 7, 0) };
                one.Children.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(10), Padding = new Thickness(10), BorderBrush = Theme.Line, BorderThickness = new Thickness(1), Child = img });
                var name = Ui.Text(part[1], 12.5, Theme.Text, true); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(0, 7, 0, 0); one.Children.Add(name);
                if (part[2].Length > 0) { var n = Note(part[2]); n.HorizontalAlignment = HorizontalAlignment.Center; one.Children.Add(n); }
                row.Children.Add(one);
            }
            g.Children.Add(row);
        }

        static Brush Danger { get { return Theme.Dark ? Brushes.Salmon : Brushes.Firebrick; } }

        static TextBlock Note(string s)
        {
            return new TextBlock { Text = s, FontSize = 11.5 * Theme.FontScale, Foreground = Theme.Sub, TextWrapping = TextWrapping.Wrap, LineHeight = 17 * Theme.FontScale, Margin = new Thickness(0, 2, 0, 0) };
        }

        static Border Act(string text, Action a, Brush color = null)
        {
            var b = Ui.Hoverable(Ui.Text(text, 12.5, color ?? Theme.Accent), 8);
            b.Padding = new Thickness(8, 4, 8, 5); b.VerticalAlignment = VerticalAlignment.Center;
            Ui.Click(b, a);
            return b;
        }

        // Only what helps to find a fault: no names of files, sites, chats or windows apart from what the log itself holds.
        static string Report()
        {
            var c = Store.C; var s = new StringBuilder();
            s.AppendLine("Portside " + Program.Version).AppendLine("导出时间：" + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            using (var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion"))
                s.AppendLine("Windows：" + (k == null ? "?" : k.GetValue("DisplayVersion") + "，版本号 " + k.GetValue("CurrentBuildNumber") + "." + k.GetValue("UBR")));
            foreach (var x in WF.Screen.AllScreens) s.AppendLine("显示器：" + x.Bounds.Width + "×" + x.Bounds.Height + "，可用区域 " + x.WorkingArea.Width + "×" + x.WorkingArea.Height + (x.Primary ? "，主屏" : ""));
            s.AppendLine("触发位置：" + (c.FullEdge ? "整条左边缘" : "架子旁边") + "，唤出 " + c.ShowDelay + " ms，收起 " + c.HideDelay + " ms");
            s.AppendLine("质感：" + c.Style + "，缩放 " + c.Zoom + "%，宽 " + c.PanelWidth + "，高 " + c.PanelHeight);
            s.AppendLine("隐藏任务栏：" + (c.HideTaskbar ? "是" : "否") + "，关掉的部分：" + (c.Hidden.Count == 0 ? "无" : string.Join("、", c.Hidden)));
            s.AppendLine().AppendLine("错误日志：").AppendLine(File.Exists(Util.LogFile) ? File.ReadAllText(Util.LogFile) : "没有记录到错误");
            return s.ToString();
        }

        void ExportReport()
        {
            Held(() =>
            {
                using (var d = new WF.SaveFileDialog { Title = "导出诊断信息", Filter = "文本文件|*.txt", FileName = "Portside 诊断信息 " + DateTime.Now.ToString("yyyy-MM-dd") + ".txt" })
                {
                    Native.SetForegroundWindow(hwnd);
                    if (d.ShowDialog(new DialogOwner { Handle = hwnd }) != WF.DialogResult.OK) return;
                    try { File.WriteAllText(d.FileName, Report(), new UTF8Encoding(true)); }
                    catch (Exception e) { Ui.Say("没能保存：" + e.Message); return; }
                    Ui.Say("已保存。发给别人之前可以先打开看一眼，错误日志里可能带有文件路径。");
                }
            });
        }
    }
}
