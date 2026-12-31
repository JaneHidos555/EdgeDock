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
            new[] { "v2.15.0",
                "Wi-Fi 不用开定位|连过的 Wi-Fi 直接列出来，点一下就连。没连过的，在系统的列表里选。",
                "窗口可以不分组|右键软件的名字能删掉它那一组，也能把它拖到「其他窗口」里。设置里能把所有窗口合成一整块。",
                "更多播放器能识别|绿色版和旧版的网易云、QQ音乐、酷狗、酷我、foobar2000、AIMP、PotPlayer、VLC 等，正在播放的也能显示和控制。",
                "存图片不再报错|有些软件复制的图片存不进暂存，修好了。",
                "适配更多软件|360、QQ、搜狗等浏览器会尝试列出标签页，千牛、Slack、Teams 等的消息也更容易点开。" },
            new[] { "v2.14.0",
                "Wi-Fi 列表|控制中心里点 Wi-Fi，附近的网络直接列在这里，点一下就连，要密码的当场输入。不再跳到系统的列表。" },
            new[] { "v2.13.0",
                "文件夹不再被替换|自己加的标签页，或者已经走到别处的标签页会留着。再点左边的文件夹，会在旁边另开一个。",
                "粘贴路径的提示更准|剪贴板里是图片时会直接说明，不再说“被占用”；复制了文件，粘贴的就是它的路径。",
                "系统任务栏不再卡|鼠标移到系统任务栏上时，Portside 会让开，不再替它转发消息。和 TranslucentTB 一起用也更稳。",
                "启动台能拖进来|把快捷方式拖到启动台或某个分组上就能加进去。自己建的分组旁边多了编辑按钮。",
                "通知从中间展开|面板在上边或下边时，通知可以从小岛两边一起展开。在「弹出提醒」里选。",
                "小岛每一页都有提醒|停在「应用」页时，新消息也会弹出来。",
                "同一个软件只有一个图标|固定的和正在运行的合成一个，比如钉钉。",
                "换屏幕不再错位|接上或拔掉显示器、改分辨率以后，面板会自己重新摆好。",
                "弹窗打开时面板不收起|不管是哪个确认窗口，面板都会等你点完。",
                "喝水提醒|新插件：到点弹出提醒，点一下就记一杯。",
                "插件能放自己的界面|作者可以做整页的控制面板。感谢 KhadaBlacK 贡献代码。",
                "Win7 编组窗口|恢复窗口的方式换了，减少灰框和黑框。" },
            new[] { "v2.12.0",
                "清空回收站不再收起|确认的窗口出来后，面板会等你点完「是」或「否」。",
                "Win7 预览|不再只剩灰框黑框：显示上次看到的画面，没有就显示图标。",
                "插件放进窗口列表|有滑块、开关的插件也能放在列表里，直接在里面调。",
                "插件文字能上颜色|插件可以给每一行的标题和小字定颜色，比如在线的好友显示绿色。" },
            new[] { "v2.11.1",
                "拖文件到应用图标|停一下，那个应用的窗口就到前面来，直接放进去。以前边栏一刷新就要重新等，窗口常常不出来。",
                "松在图标上也行|文件会先复制好，到窗口里按 Ctrl+V 就能发。" },
            new[] { "v2.11.0",
                "插件有自己的卡片|装上的插件单独一张卡片，放在面板外面，不再挤在里面。",
                "Ctrl 拖动卡片|按住 Ctrl 拖动插件、待办和备忘，旁边、上面、下面都能放；面板在上下边时放左右两侧。先后也能拖。",
                "插件能调东西了|插件可以放滑块、开关和下拉框，还能一直开着跟设备保持连接。社区里新增「鼠标调节」。",
                "自选颜色更干净|选了面板背景色，里外是同一整块颜色，不再盖一层灰白；文字也更清楚。" },
            new[] { "v2.10.0",
                "切页不再抖|小岛换页时，顶上和按钮都不动，只有下边缘伸缩，内容直接出来。",
                "小岛新图标|应用、窗口、文件架、待办换成了一套彩色图标。",
                "紧凑程度|文件架、应用、托盘图标的间距都能自己调，在「位置和大小」里。",
                "系统任务栏开关|在「通用」里开关系统任务栏；面板上的任务栏按钮不想要，可以在「显示内容」里关掉。",
                "换位置不换样子|选了卡片、小岛或抽屉，拖到屏幕哪一边都是同一种。待办图标也重新画了。",
                "小岛不再空一大块|打开哪一页，面板就按那一页的内容收紧，不再都撑到最高那页的高度。",
                "自带三个插件|番茄钟、倒数日、磁盘空间直接带在程序里，点「安装」就能用，不用下载。装过旧版的会自动换成新版，开关和设置都保留。",
                "插件有了好看的图标|番茄钟是一颗番茄，倒数日是日历，磁盘空间是硬盘。没带图标的插件换成干净的浅底。",
                "插件长进功能里|不再在窗口下面另起一段：番茄钟是一张带按钮的小卡片，倒数日在时间下面，磁盘空间和 CPU 放在一起，别的插件是应用里的一个图标。每个插件的设置里都能换位置。",
                "插件页换成卡片|装好的和社区里的都是一张张卡片，图标、作者、开关、设置、安装都在上面。",
                "每个插件都有自己的设置|点卡片上开关旁边的按钮，设置就在下面展开。多久刷新、显示几行每个插件都能调，插件自己的选项也在这里。",
                "社区插件能调了|倒数日直接在设置里加日期，番茄钟改时长，磁盘空间选怎么显示、剩多少时提醒。" },
            new[] { "v2.9.9",
                "休眠后小岛不再被盖住|固定着的小岛、面板和轻量模式的小图标条，电脑休眠或锁屏回来后会自己回到最前面。",
                "文件架点一下才打开|鼠标停在文件夹上不再自动展开。「应用」「窗口」页签和小岛图标还是停上去就展开。" },
            new[] { "v2.9.8",
                "小岛不再一震一震|每一页的高度现在一样，鼠标从一个图标移到下一个，面板不会再伸缩。",
                "停上去就展开|鼠标停在文件架的文件夹上，或者「应用」「窗口」两个页签上，不用点就打开。只是路过不会打开。不喜欢可以在「设置 → 呼出和收起」里关掉。",
                "文件架拖动排序|按住图标拖动，其他图标会马上让出位置，回收站也能拖。拖到分组中间是放进去，拖到边上是排在它旁边。",
                "图标大小自己调|「设置 → 位置和大小 → 图标大小」里，文件架、应用、文件、托盘、按钮和小图标条，各有一个滑块。",
                "设置更简单|去掉了一层大类，14 页合成 11 页。样子都在「外观」，快捷键和动画都在「呼出和收起」。" },
            new[] { "v2.9.7",
                "卡片更简洁|面板在左边或右边、选「卡片」时，去掉一格一格的边框，合成一整块。想要原来的样子，在「设置 → 外观」里改回「带边框」。",
                "应用和窗口分两页|在「设置 → 窗口」里打开，面板上方点「应用」或「窗口」切换。",
                "回收站|文件架最下面多了回收站。点一下打开，右键清空，文件拖上去就删除。不想要可以在「显示内容」里关掉。",
                "歌名显示更快|换歌时歌名马上出来，封面随后补上。同时开着几个播放器时，显示正在放的那个。BiliMusic 也能用。",
                "Foxmail 点了没反应|有些软件留在后台的是一个空窗口，现在会把真正的窗口叫出来。",
                "TranslucentTB|减少和它的冲突，不再让它反复改动任务栏。" },
            new[] { "v2.9.6",
                "消息从小岛旁边弹出|面板放在上边或下边时，新消息从小岛左边滑出来，和小岛同一排，不再跑到屏幕最左边。过几秒缩成一个图标，点一下打开。" },
            new[] { "v2.9.5",
                "点了没反应的窗口|有些软件用管理员身份运行，窗口最小化后点不出来，比如 Quicker。现在能打开了。窗口跑到屏幕外面的，也会移回来。",
                "固定小岛也弹消息|小岛固定在屏幕上时，有新消息照样在屏幕边上弹出。",
                "小岛自动收回|小岛固定后，鼠标移开，展开的内容会自己收回。快慢在「设置 → 呼出和收起」里选，也可以关掉。" },
            new[] { "v2.9.4",
                "启动台打拼音按回车|输入法正在打字时，回车只把字母上屏，不会再直接打开第一个结果。再按一次才打开。文件夹的地址栏也一样。",
                "卸载的软件马上消失|开始菜单一有变化，启动台就更新。程序已经不在的快捷方式不再显示。",
                "液态玻璃更明显|编组的液态玻璃更透，边缘有折射和明暗，在白色背景上也看得出来。",
                "文件架图标|去掉了装着纸的样子，只留经典。" },
            new[] { "v2.9.3",
                "图标没有白边了|应用图标的圆角和边缘更平滑，不再有一圈发亮的点和毛刺。",
                "文件夹上的字|缩回原来的大小。",
                "网站图标清楚了|以前把很小的图拉大，边缘发虚。现在会用网站自己的大图。",
                "点叉后不用重新登录|QQ 这类软件点叉后其实还在后台。再点它的图标会直接叫回来，不会另开一个。",
                "编组的液态玻璃|连按两下 Alt 呼出的编组可以换成透明的液态玻璃，边缘会折射后面的画面。在「设置 → 应用编组 → 呼出时的样子」里选。" },
            new[] { "v2.9.2",
                "文件架换回原来的样子|字还是写在文件夹上，颜色也和原来一样。字和边缘都重新画过，不再发糊。想用装着纸的样子，在「设置 → 外观 → 文件架图标」里选。",
                "图标下面的名字|默认不显示。想要的话，右键文件夹 → 换图标，或者「设置 → 显示内容」里，打开「文件架图标显示名字」。" },
            new[] { "v2.9.1",
                "文件架重新设计|文件夹换成装着纸的样子，名字放到图标下面，更好认。原来写在图标上的字会自动移下来。",
                "换图标更直观|颜色直接用文件夹的样子来选，符号加到 40 个，按学习工作、生活、影音分好类。右键文件夹，选换图标。" },
            new[] { "v2.9.0",
                "文件架换成液态玻璃|文件夹、暂存、搜索和待办的图标都是透亮的玻璃样子，颜色和文字还是你设的那些。想用原来的，在「设置 → 外观 → 文件架图标」里选经典。",
                "呼出更快|鼠标一碰边，面板更快动起来，暂存开着时也不用多等。",
                "上一首|音乐卡片上补了上一首按钮。",
                "分组马上看得到|面板在屏幕上边或下边时，新建的窗口分组不显示的问题修好了。窗口用平铺或一排图标时，分组也会列在最上面，能把窗口拖进去。" },
            new[] { "v2.8.1",
                "预览更可靠|录屏或别的软件在屏幕上盖一层东西时，鼠标停在图标上也能出预览。面板刚出来时，鼠标不动也有反应。",
                "待办更好写|输入框紧跟在最后一条下面，点卡片空白处就能写，写到一半点别处也会存下。",
                "插件能装上了|修好程序放在很深的文件夹里时，插件装不上的问题。" },
            new[] { "v2.8.0",
                "待办和备忘录|像 Mac 小组件一样浮在面板的旁边、上面或下面，也能收进图标或时间下面的一行。点圆圈打勾，点文字直接改，写完自动保存，拖边能调大小。在「设置 → 显示内容」里打开。",
                "所有应用都能拖动排序|没有固定的应用也能拖到想要的位置，关掉再打开还在那里。" },
            new[] { "v2.7.0",
                "搜全电脑的文件|启动台里输名字、拼音或首字母，除了应用，还能找到文件、文件夹和文件里的文字。文件夹直接在面板里打开。第一次用要先记一遍文件名，一般几十秒。",
                "启动台自己建分组|点分组旁边的加号新建，把应用拖到分组名上就归进去，右键分组名可以改名、调先后。",
                "高分屏更清楚|文字边缘变柔和，不再有锯齿感；托盘图标换成更清晰的。「设置 → 外观 → 字的边缘」可以自己选。",
                "右键清理内存|在 CPU 和内存小组件上点右键，一键释放内存，也能设成占用高了自动清理。",
                "返回桌面|面板上多了一个按钮，点一下露出桌面，再点一下窗口都回来。",
                "图标拖动排序|按住固定的应用或网站图标，拖到想要的位置。",
                "修好点 Edge 出来别的应用|用浏览器装的网页应用，现在和浏览器分开显示。",
                "修好后开的软件不进托盘|先开 Portside、后开微信这类软件，打开面板几秒内就能看到它的托盘图标。" },
            new[] { "v2.6.0",
                "应用编组有自己的设置页|呼出方式、小图标条、切换键和编组管理都放在「设置 → 应用编组」。",
                "直接拖动换位置|按住面板的空白处或顶部的时间就能拖，不用按 Ctrl。拖的时候会显示要落在哪里，松手自动贴边，拖到上边、下边就换成横着的样子。",
                "左右边也有三种样子|「设置 → 外观 → 左右边的样子」里有卡片、小岛、抽屉。小岛平时只有一根细条，鼠标停上去就往旁边展开。",
                "上下边更紧凑|去掉了和应用重复的窗口栏，鼠标停在应用图标上就能选窗口。想要回来，在「设置 → 窗口」里打开。",
                "轻量模式的红点和预览|有新消息时，图标上亮红点，不再弹出；鼠标停在图标上，能看到并选择它的窗口。" },
            new[] { "v2.5.0",
                "轻量模式|不想要那么多功能，可以在「设置 → 通用 → 使用方式」选轻量：屏幕上只留一小条常用软件，点一下打开，再点收起，右键打开设置。",
                "窗口保持原样|点小图标条里的软件，窗口原来多大、在哪就还是那样，不再跟着当前窗口变全屏。",
                "点空白就收起|双击 Alt 呼出的图标，点旁边任何地方都会马上消失，点在阴影上、触控板轻点也一样。",
                "小图标条能拖动|按住窗口旁边那条小图标的顶端，拖到想放的位置，它会记住并一直跟着窗口；双击顶端放回原处。",
                "图标能换顺序|按住里面的图标上下拖，就能调整先后。" },
            new[] { "v2.4.0",
                "窗口栏不用上下翻了|小岛里改成两列平铺：每个软件一格，窗口多的合成一格，鼠标停上去就换成它的窗口。每个软件的位置固定。",
                "三种排法自己选|「设置 → 窗口」里有两列平铺、软件一排、分组列表。小岛和其他样子各记各的。",
                "设置重新分类|基本、面板、外观、内容、更多五组，每页只放一类，快捷键、消息提醒、动画都有自己的一页。",
                "程序文件也叫 Portside 了|EdgeDock.exe 第一次启动时会自己改名为 Portside.exe，设置、暂存、开机启动和快捷方式都会跟着过来。" },
            new[] { "v2.3.0",
                "小岛、卡片、抽屉都能拉伸|面板在上边或下边时，拖左右两边、外侧边或角，就能改大小；双击那条边恢复原样。",
                "小图标条自动贴上|点一个常用软件，同组的图标就贴在它的窗口旁边，点一下换过去；没打开的只打开那一个。",
                "呼出编组的按键能自定义|在「设置 → 应用编组 → 呼出编组」选「自定义」，按下想用的组合键。",
                "选软件可以搜|选择软件时输名字或拼音，电脑里装的都能找到。" },
            new[] { "v2.2.1",
                "点哪个图标就开哪个|连按两下 Alt 后，点图标只打开那一个软件，窗口留在原来的位置；想一次全开，在上面右键选「全部打开」。",
                "一个软件也能放|不用凑够两个，常用的放进去就行。" },
            new[] { "v2.2.0",
                "编组换了呼出方式|连按两下 Alt，编组就从鼠标上方扇形展开，用鼠标点一组就打开；不用再记组合键，也可以改成双击 Ctrl。",
                "窗口旁边的小图标条|打开一组后，窗口左边贴着这组的图标，点哪个就换到哪个，跟着窗口一起移动。",
                "停一下就能解散|鼠标停在一组上，旁边会出现「解散」，只拆掉编组，窗口不动。" },
            new[] { "v2.1.0",
                "应用编组|几个常一起用的软件编成一组，点一下全部打开，窗口叠在同一个位置，像标签页一样左右切换。",
                "在鼠标旁边呼出|按 Alt + W，编组就浮在鼠标旁边；点一下打开，点加号新建，也可以直接照工作区来选。",
                "快捷键切换|Ctrl + Alt + → 切到下一个，← 切到上一个。快捷键都能在「设置 → 应用编组」里改。",
                "小岛悬停就展开|鼠标停在应用、窗口、文件架上就自动展开，移到旁边的图标直接换过去；想改回点击，在「设置 → 呼出和收起」里关掉。" },
            new[] { "v2.0.2",
                "剪贴板右键看大图|图片标签左键单击是复制，右键直接放大看；固定、删除和存到对话，在鼠标移上去出现的「…」里。" },
            new[] { "v2.0.1",
                "上下边重新排过|图标不再只露半行，日期不再被切掉，窗口也放进卡片，没有内容的分组不占地方。",
                "展开后少占地方|面板按内容自动变高变矮，暂存、文件夹、设置这些页面都收小了；想大一点还是可以拉边缘。",
                "小岛更整齐|展开和收起一样宽，文件夹一行五个，CPU 和内存排成一行，两边不再空着。",
                "暂存跟着面板走|在上下边打开时矮了不少，小岛的暂存和小岛一样宽。" },
            new[] { "v2.0.0",
                "可以装插件了|设置里多了「插件」页：从社区安装、装别人发来的压缩包，或者自己写一个。插件默认是关的，文件有改动会先停下来问你。",
                "面板可以放在屏幕四边|在「设置 → 位置和大小」选左、右、上、下，或者按住 Ctrl 用左键把面板拖过去。",
                "上边和下边有三种样子|卡片、小岛、抽屉，在「设置 → 外观」里切换。",
                "复制的东西自动收进暂存|在「设置 → 暂存」里打开后，复制过的文字和图片变成一个个小标签，点一下就再复制。",
                "可以只用快捷键呼出|打开后，鼠标碰到屏幕边缘不再弹出面板。",
                "用快捷键关微信不再误弹提醒|窗口刚打开或收起时的闪动，不再当成新消息。" },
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
                "每个软件单独开关|设置 → 通用 里，可以选哪些软件能提醒。" },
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
                "暂存能调宽度|拖暂存的右边缘就能变宽变窄，双击恢复；设置 → 位置和大小 里也能调。" },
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
            Line(g, "退出 Portside", Act("退出", () => Application.Current.Shutdown(), Danger), "要再打开，双击 Portside.exe。");
        }

        // WeChat lets a group code live for a week; a new version brings a new one.
        static readonly DateTime GroupUntil = new DateTime(2027, 1, 6);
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
