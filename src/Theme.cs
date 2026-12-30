using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Microsoft.Win32;

namespace EdgeDock
{
    // Everything the appearance page can change. A preset is a copy of these fields.
    public class Look
    {
        public int Theme;                        // 0 follow Windows, 1 light, 2 dark
        public int Style;                        // 0 classic, 1 liquid glass, 2 frosted glass
        public int Opacity = 100, GlassOpacity = 70;
        public string Back = "", Fore = "", Accent = "", Font = ""; // empty: default
        public int FontScale = 100, Zoom = 100, Radius = 22, PanelWidth = 340, PanelHeight = 780;

        public void CopyTo(Look to) { foreach (var f in typeof(Look).GetFields()) f.SetValue(to, f.GetValue(this)); }
        public string Signature() { return string.Join("|", typeof(Look).GetFields().Select(f => f.GetValue(this))); }
    }
    public class Preset { public string Name; public Look Look; }

    public static class Theme
    {
        public static bool Dark, Glass;
        public static Brush Panel, Rail, Card, Hover, Active, Text, Sub, Line, Tip, Track, Accent, Stroke, Well, Raised, Sheet; // Sheet: the large ground inside the panel
        public static Color Back, Fore, AccentColor;
        public static readonly Brush Green = Solid(Color.FromRgb(0x34, 0xC7, 0x59), 1);
#if WIN7
        // Windows 7 has no font of symbols; ours is drawn for the purpose and unpacked next to the settings.
        public static readonly FontFamily Icons = OwnIcons();
        static FontFamily OwnIcons()
        {
            string dir = System.IO.Path.Combine(Store.Dir, "font"), file = System.IO.Path.Combine(dir, "icons.ttf");
            using (var s = typeof(Theme).Assembly.GetManifestResourceStream("icons.ttf"))
            {
                var b = new byte[s.Length]; s.Read(b, 0, b.Length);
                System.IO.Directory.CreateDirectory(dir);
                if (!System.IO.File.Exists(file) || new System.IO.FileInfo(file).Length != b.Length) System.IO.File.WriteAllBytes(file, b);
            }
            return new FontFamily(new Uri(dir + "\\"), "./#EdgeDock Icons");
        }
#else
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
#endif
        public static FontFamily Font;
        public static double FontScale = 1;
        const string DefaultFont = "Segoe UI Variable Text, Segoe UI, Microsoft YaHei UI, Microsoft YaHei";
        static string last;

        // Brighter with its colour kept: mixed with white alone it would turn grey.
        static Color Lift(Color c)
        {
            for (int n = 0; n < 60 && c.R * 0.3 + c.G * 0.59 + c.B * 0.11 < 140; n++)
            {
                double top = Math.Max(c.R, Math.Max(c.G, c.B));
                if (top < 235 && top > 0) { double f = Math.Min(1.06, 235 / top); c = Color.FromRgb((byte)Math.Ceiling(Math.Min(255, c.R * f)), (byte)Math.Ceiling(Math.Min(255, c.G * f)), (byte)Math.Ceiling(Math.Min(255, c.B * f))); }
                else c = Mix(c, Colors.White, 0.06);
            }
            return c;
        }
        static double Light(Color c) { return c.R * 0.3 + c.G * 0.59 + c.B * 0.11; }
        static Color Mix(Color a, Color b, double t) { return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t)); }

        // Looks for the parts Windows would otherwise draw its own way: menus, and the boxes and buttons of dialogs.
        static System.Windows.ResourceDictionary Styles;
        public static System.Windows.ResourceDictionary Looks
        {
            get { return Styles ?? (Styles = (System.Windows.ResourceDictionary)System.Windows.Markup.XamlReader.Parse(Xaml)); }
        }
        const string Xaml = @"<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' xmlns:e='clr-namespace:EdgeDock;assembly=EdgeDock'>
<Style TargetType='ContextMenu'>
 <Setter Property='HasDropShadow' Value='False'/><Setter Property='Foreground' Value='{x:Static e:Theme.Text}'/><Setter Property='FontSize' Value='13'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ContextMenu'>
  <Border Background='{x:Static e:Theme.Tip}' BorderBrush='{x:Static e:Theme.Track}' BorderThickness='1' CornerRadius='11' Padding='4'><StackPanel IsItemsHost='True'/></Border>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='MenuItem'>
 <Setter Property='Foreground' Value='{x:Static e:Theme.Text}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
  <Border x:Name='back' Background='Transparent' CornerRadius='7' Padding='11,6,11,7' MinWidth='132'>
   <DockPanel>
    <TextBlock x:Name='arrow' DockPanel.Dock='Right' Text='&#xE76C;' FontFamily='{x:Static e:Theme.Icons}' FontSize='9' Foreground='{x:Static e:Theme.Sub}' VerticalAlignment='Center' Margin='16,1,0,0' Visibility='Collapsed'/>
    <TextBlock x:Name='tick' DockPanel.Dock='Right' Text='&#xE73E;' FontFamily='{x:Static e:Theme.Icons}' FontSize='11' Foreground='{x:Static e:Theme.Accent}' VerticalAlignment='Center' Margin='16,1,0,0' Visibility='Collapsed'/>
    <ContentPresenter ContentSource='Header' RecognizesAccessKey='False' VerticalAlignment='Center'/>
    <Popup x:Name='PART_Popup' AllowsTransparency='True' Placement='Right' HorizontalOffset='4' VerticalOffset='-5' Focusable='False' IsOpen='{Binding IsSubmenuOpen, RelativeSource={RelativeSource TemplatedParent}}'>
     <Border Background='{x:Static e:Theme.Tip}' BorderBrush='{x:Static e:Theme.Track}' BorderThickness='1' CornerRadius='11' Padding='4'><StackPanel IsItemsHost='True'/></Border>
    </Popup>
   </DockPanel>
  </Border>
  <ControlTemplate.Triggers>
   <Trigger Property='HasItems' Value='True'><Setter TargetName='arrow' Property='Visibility' Value='Visible'/></Trigger>
   <Trigger Property='IsChecked' Value='True'><Setter TargetName='tick' Property='Visibility' Value='Visible'/></Trigger>
   <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='back' Property='Background' Value='{x:Static e:Theme.Hover}'/></Trigger>
   <Trigger Property='IsEnabled' Value='False'><Setter TargetName='back' Property='Opacity' Value='0.45'/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='Button'>
 <Setter Property='Foreground' Value='{x:Static e:Theme.Text}'/><Setter Property='FontSize' Value='13'/><Setter Property='FocusVisualStyle' Value='{x:Null}'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
  <Border x:Name='back' Background='{x:Static e:Theme.Well}' CornerRadius='9' Padding='16,0'>
   <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center' Margin='0,0,0,1'/>
  </Border>
  <ControlTemplate.Triggers>
   <Trigger Property='IsDefault' Value='True'><Setter TargetName='back' Property='Background' Value='{x:Static e:Theme.Accent}'/><Setter Property='Foreground' Value='White'/></Trigger>
   <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='back' Property='Opacity' Value='0.86'/></Trigger>
   <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='back' Property='Opacity' Value='0.86'/></Trigger>
  </ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
<Style TargetType='TextBox'>
 <Setter Property='Foreground' Value='{x:Static e:Theme.Text}'/><Setter Property='CaretBrush' Value='{x:Static e:Theme.Text}'/><Setter Property='FontSize' Value='13.5'/>
 <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
  <Border x:Name='back' Background='{x:Static e:Theme.Well}' BorderBrush='{x:Static e:Theme.Stroke}' BorderThickness='1' CornerRadius='9' Padding='8,7,8,8'><ScrollViewer x:Name='PART_ContentHost'/></Border>
  <ControlTemplate.Triggers><Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='back' Property='BorderBrush' Value='{x:Static e:Theme.Accent}'/></Trigger></ControlTemplate.Triggers>
 </ControlTemplate></Setter.Value></Setter>
</Style>
</ResourceDictionary>";

        static Brush Solid(Color c, double alpha) { c.A = (byte)Math.Round(255 * alpha); var b = new SolidColorBrush(c); b.Freeze(); return b; }
        public static bool TryColor(string s, out Color c)
        {
            c = Colors.Black;
            if (string.IsNullOrEmpty(s)) return false;
            try { c = (Color)ColorConverter.ConvertFromString(s); c.A = 255; return true; } catch (FormatException) { return false; }
        }
        // A colour somebody else chose, for writing: moved as far from the background as it takes to be read.
        public static Brush Ink(string own, Brush other)
        {
            Color c; if (own == null || !TryColor(own, out c)) return other;
            for (int n = 0; n < 24 && Math.Abs(Light(c) - Light(Back)) < 80; n++) c = Mix(c, Dark ? Colors.White : Colors.Black, 0.08);
            return Solid(c, 1);
        }
        static Color Pick(string own, uint standard)
        {
            Color c;
            return TryColor(own, out c) ? c : Color.FromRgb((byte)(standard >> 16), (byte)(standard >> 8), (byte)standard);
        }

        // Returns true when something changed since the last call.
        public static bool Refresh()
        {
            var k = Store.C;
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            bool dark = k.Theme == 0 ? v is int && (int)v == 0 : k.Theme == 2;
            Color own;
            // A background of one's own decides whether everything on it is drawn for dark or for light.
            if (TryColor(k.Back, out own)) dark = own.R * 0.3 + own.G * 0.59 + own.B * 0.11 < 128;
            string now = dark + k.Signature();
            if (now == last) return false;
            last = now; Dark = dark; Glass = k.Style > 0;
            FontScale = k.FontScale / 100.0;
            Font = new FontFamily(string.IsNullOrEmpty(k.Font) ? DefaultFont : k.Font + ", " + DefaultFont);
            Back = Pick(k.Back, dark ? 0x1E1E21u : 0xF4F2EDu);
            Fore = Pick(k.Fore, dark ? 0xF4F4F2u : 0x141413u);
            AccentColor = Pick(k.Accent, dark ? 0x5B9DF5u : 0x1F6FC0u);
            Color ink = dark ? Colors.White : Colors.Black;
            Panel = Solid(Back, k.Opacity / 100.0);
            // A dark colour of one's own would vanish on a dark panel: lighten it there, the setting itself stays.
            Color accent = AccentColor;
            if (dark) accent = Lift(accent);
            // On a colour of one's own it has to stand out from that.
            if (TryColor(k.Back, out own)) for (int n = 0; n < 24 && Math.Abs(Light(accent) - Light(Back)) < 78; n++) accent = Mix(accent, dark ? Colors.White : Colors.Black, 0.08);
            Text = Solid(Fore, 1); Accent = Solid(accent, 1);
            Sub = Solid(Fore, Glass ? dark ? 0.66 : 0.78 : 0.60);
            // White cards with a hairline on a tinted ground: the edge gives the order, not a grey fill.
            Rail = Solid(ink, dark ? 0.03 : 0.025);
            Card = Solid(Colors.White, dark ? 0.055 : 0.82);
            Stroke = Solid(ink, dark ? 0.075 : 0.065);
            Hover = Solid(ink, dark ? 0.09 : 0.05);
            Active = Solid(accent, dark ? 0.32 : 0.13);
            Well = Solid(ink, dark ? 0.09 : 0.055);
            Raised = Solid(Colors.White, dark ? 0.20 : 1);
            Track = Solid(ink, dark ? 0.24 : 0.15);
            Line = Solid(ink, dark ? 0.08 : 0.06);
            Tip = Solid(dark ? Color.FromRgb(0x2D, 0x2E, 0x33) : Colors.White, 1);
            if (Glass)
            {
                Rail = Solid(Colors.White, dark ? 0.025 : 0.18);
                Card = Solid(Colors.White, dark ? 0.065 : 0.52);
                Stroke = Solid(Colors.White, dark ? 0.085 : 0.62);
                Active = dark ? Solid(accent, 0.30) : Solid(Mix(Colors.White, accent, 0.24), 0.88);
                Hover = Solid(ink, dark ? 0.10 : 0.07);
            }
            // With a colour of one's own the panel is one piece of that colour. White laid over it would only make it grey.
            Sheet = Card;
            if (TryColor(k.Back, out own))
            {
                Sub = Solid(Fore, 0.80); Sheet = Brushes.Transparent; Rail = Brushes.Transparent; Card = Solid(Colors.White, dark ? 0.07 : 0.24); Stroke = Solid(dark ? Colors.White : Mix(Back, Colors.Black, 0.35), dark ? 0.09 : 0.14);
                if (!dark) { Raised = Solid(Mix(Colors.White, Back, 0.10), 1); Tip = Solid(Mix(Colors.White, Back, 0.07), 1); }
            }
            Styles = null;
            return true;
        }
    }
}
