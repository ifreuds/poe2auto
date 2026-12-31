// The look of the new windows: colours, text, buttons, sliders and icons, as in the kitchen sink.
// Everything is built in code, so there is no XAML step in build.bat.
//
// C# 5 only: build.bat uses the compiler that ships with Windows.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace AutoCraft
{
    public static class Ui
    {
        public static readonly Brush Bg = Hex("#0b0a0b"), Panel = Hex("#151314"), Raised = Hex("#211d1e"), Hover = Hex("#2b2627"), Picked = Hex("#403839"), Track = Hex("#393233"),
            Ink = Hex("#f4f1f1"), Dim = Hex("#a8a1a2"), Ember = Hex("#ff7a61"), Main = Hex("#c63a25"), MainHover = Hex("#d9472f"), MainDown = Hex("#a02c1a"),
            Amber = Hex("#efb955"), Fill = Hex("#e2553d"), Quiet = Hex("#6f6465"), None = Brushes.Transparent;

        public static readonly FontFamily Font = LoadFont();

        public static Brush Hex(string s) { var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); b.Freeze(); return b; }

        static FontFamily LoadFont()
        {
            string dir = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "fonts") + System.IO.Path.DirectorySeparatorChar;
            return Directory.Exists(dir) ? new FontFamily(new Uri(dir), "./#Geist, Segoe UI") : new FontFamily("Segoe UI");
        }

        // ---------- text and layout ----------

        public static TextBlock Text(string s, double size = 16, Brush color = null, bool bold = false)
        {
            return new TextBlock { Text = s, FontSize = size, Foreground = color ?? Ink, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        }

        public static TextBlock Hint(string s) { return Text(s, 14, Dim); }

        public static T At<T>(this T e, double left = 0, double top = 0, double right = 0, double bottom = 0) where T : FrameworkElement { e.Margin = new Thickness(left, top, right, bottom); return e; }

        public static T Top<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Top; return e; }

        public static T Bottom_<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Bottom; return e; }
        public static T Middle<T>(this T e) where T : FrameworkElement { e.VerticalAlignment = VerticalAlignment.Center; return e; }
        public static T Center<T>(this T e) where T : FrameworkElement
        {
            e.HorizontalAlignment = HorizontalAlignment.Center;
            var t = e as TextBlock;
            if (t != null) t.TextAlignment = TextAlignment.Center;
            return e;
        }

        public static StackPanel Col(params UIElement[] items) { return Fill_(new StackPanel(), items); }
        public static StackPanel Row(params UIElement[] items) { return Fill_(new StackPanel { Orientation = Orientation.Horizontal }, items); }
        public static WrapPanel Wrap(params UIElement[] items) { return Fill_(new WrapPanel(), items); }

        static T Fill_<T>(T p, UIElement[] items) where T : Panel
        {
            foreach (UIElement i in items) if (i != null) p.Children.Add(i);
            return p;
        }

        // Left and right part on one line, the left one takes the free space.
        public static DockPanel Split(UIElement left, UIElement right)
        {
            var d = new DockPanel();
            if (right != null) { DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); }
            d.Children.Add(left);
            return d;
        }

        // Columns with fixed widths; 0 = takes the free space.
        public static Grid Columns(double[] widths, params UIElement[] items)
        {
            var g = new Grid();
            for (int i = 0; i < items.Length; i++)
            {
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] > 0 ? new GridLength(widths[i]) : new GridLength(1, GridUnitType.Star) });
                if (items[i] == null) continue;
                Grid.SetColumn(items[i], i);
                g.Children.Add(items[i]);
            }
            return g;
        }

        public static Border Box(UIElement child, double pad = 32, Brush back = null, double radius = 20)
        {
            return new Border { Background = back ?? Panel, CornerRadius = new CornerRadius(radius), Padding = new Thickness(pad), Child = child };
        }

        public static ScrollViewer Scroll(UIElement child)
        {
            return new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        }

        public static FrameworkElement Field(string label, UIElement what)
        {
            return Columns(new double[] { 116, 0 }, Text(label, 16, Dim), what).At(0, 0, 0, 20);
        }

        // ---------- line icons ----------

        public const string Back = "M14.5,6 L8.5,12 L14.5,18", Next = "M9.5,6 L15.5,12 L9.5,18", Check = "M5,12.5 L10,17.5 L19,7", Plus = "M12,5.5 V18.5 M5.5,12 H18.5", Cross = "M7,7 L17,17 M17,7 L7,17",
            Up = "M12,18.5 V6 M6.5,11 L12,5.5 L17.5,11", Down = "M12,5.5 V18 M6.5,13 L12,18.5 L17.5,13", Grip = "M9,6 V6.01 M15,6 V6.01 M9,12 V12.01 M15,12 V12.01 M9,18 V18.01 M15,18 V18.01", Copy = "M9,9 H19 V19 H9 Z M15,9 V5 H5 V15 H9", Bin = "M5,7 H19 M10,7 V4.5 H14 V7 M7,7 L8,19.5 H16 L17,7",
            Sliders = "M4,8 H11 M17,8 H20 M4,16 H7 M13,16 H20 M14,5.4 A2.6,2.6 0 1 1 13.99,5.4 M10,13.4 A2.6,2.6 0 1 1 9.99,13.4";

        static readonly Dictionary<string, Geometry> Shapes = new Dictionary<string, Geometry>();

        // Read only once, a page can have hundreds of them.
        public static Geometry Drawn(string path)
        {
            Geometry g;
            if (Shapes.TryGetValue(path, out g)) return g;
            g = Geometry.Parse(path); g.Freeze();
            return Shapes[path] = g;
        }

        public static FrameworkElement Line(string path, double size = 20, Brush color = null)
        {
            var p = new System.Windows.Shapes.Path { Data = Drawn(path), Stroke = color ?? Ink, StrokeThickness = 1.8, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round };
            var c = new Canvas { Width = 24, Height = 24 };
            c.Children.Add(p);
            return new Viewbox { Width = size, Height = size, Child = c, VerticalAlignment = VerticalAlignment.Center };
        }

        public static FrameworkElement Dot(Brush color) { return new Ellipse { Width = 10, Height = 10, Fill = color, VerticalAlignment = VerticalAlignment.Center }; }

        // ---------- buttons ----------

        static readonly Dictionary<string, ControlTemplate> Templates = new Dictionary<string, ControlTemplate>();

        static ControlTemplate Template(double radius, Brush hover, Brush down)
        {
            string key = radius + "/" + hover + "/" + down;
            ControlTemplate t;
            if (Templates.TryGetValue(key, out t)) return t;
            t = new ControlTemplate(typeof(Button));
            var back = new FrameworkElementFactory(typeof(Border), "back");
            back.SetValue(Border.CornerRadiusProperty, new CornerRadius(radius));
            back.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            back.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
            back.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            back.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.HorizontalAlignmentProperty, new TemplateBindingExtension(Control.HorizontalContentAlignmentProperty));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, new TemplateBindingExtension(Control.VerticalContentAlignmentProperty));
            back.AppendChild(content);
            t.VisualTree = back;
            t.Triggers.Add(On(UIElement.IsMouseOverProperty, true, Border.BackgroundProperty, hover));
            t.Triggers.Add(On(ButtonBase.IsPressedProperty, true, Border.BackgroundProperty, down));
            t.Triggers.Add(On(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, Ember));
            t.Triggers.Add(On(UIElement.IsEnabledProperty, false, UIElement.OpacityProperty, 0.4));
            t.Seal();
            return Templates[key] = t;
        }

        static Trigger On(DependencyProperty when, object value, DependencyProperty set, object to)
        {
            var t = new Trigger { Property = when, Value = value };
            t.Setters.Add(new Setter(set, to, "back"));
            return t;
        }

        public static Button Raw(object content, Action click, Brush back, Brush hover, Brush down, double radius, double height, double pad)
        {
            var b = new Button
            {
                Content = content, Background = back, Foreground = Ink, Template = Template(radius, hover, down), MinHeight = height, Padding = new Thickness(pad, 0, pad, 0), Cursor = Cursors.Hand,
                FocusVisualStyle = null, HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center, FontSize = 16, HorizontalAlignment = HorizontalAlignment.Left
            };
            b.Click += delegate { click(); };
            return b;
        }

        static TextBlock Label(string s, Brush color, bool strong) { TextBlock t = Text(s, 16, color, strong); t.TextWrapping = TextWrapping.NoWrap; if (!strong) t.FontWeight = FontWeights.Medium; return t; }

        public static Button Primary(string s, Action click) { return Raw(Label(s, Brushes.White, true), click, Main, MainHover, MainDown, 12, 48, 26); }
        public static Button Second(string s, Action click) { return Raw(Label(s, Ink, false), click, Raised, Hover, Picked, 12, 44, 18); }
        public static Button Ghost(string s, Action click) { return Raw(Label(s, Dim, false), click, None, Raised, Hover, 12, 44, 12); }
        public static Button Add(string s, Action click) { return Raw(Row(Line(Plus, 18, Ember).At(0, 0, 8), Label(s, Ember, false)), click, None, Raised, Hover, 12, 44, 10); }

        public static Button Icon(string path, string name, Action click, Brush color = null)
        {
            Button b = Raw(Line(path, 22, color ?? Dim), click, None, Hover, Picked, 12, 44, 0);
            b.Width = 44;
            b.ToolTip = name;
            AutomationProperties.SetName(b, name);
            return b;
        }

        public static Button Chip(string s, Action remove)
        {
            Button b = Raw(Row(Limit(Label(s, Ink, false), 420), Line(Cross, 15, Dim).At(8)), remove, Raised, Hover, Picked, 12, 40, 12);
            AutomationProperties.SetName(b, "Remove " + s);
            return b.At(0, 0, 8, 8);
        }

        public static TextBlock Limit(TextBlock t, double width) { t.MaxWidth = width; t.HorizontalAlignment = HorizontalAlignment.Left; t.TextWrapping = TextWrapping.NoWrap; t.TextTrimming = TextTrimming.CharacterEllipsis; t.ToolTip = t.Text; return t; }

        // A row in a list on the left.
        public static Button ListRow(UIElement content, bool picked, Action click, double height = 56)
        {
            Button b = Raw(content, click, picked ? Raised : None, picked ? Raised : Panel, Hover, 14, height, 12);
            b.HorizontalAlignment = HorizontalAlignment.Stretch;
            b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            return b;
        }

        public static FrameworkElement Seg<T>(T now, Action<T> pick, params object[] valuesAndNames)
        {
            var p = new WrapPanel();
            for (int i = 0; i < valuesAndNames.Length; i += 2)
            {
                var v = (T)valuesAndNames[i];
                bool on = Equals(v, now);
                string name = (string)valuesAndNames[i + 1];
                Button b = Raw(Label(name, on ? Brushes.White : Dim, false), () => { if (!on) pick(v); }, on ? Picked : None, on ? Picked : Hover, Picked, 9, 38, 14).At(1, 0, 1);
                AutomationProperties.SetName(b, name + (on ? ", selected" : ""));
                p.Children.Add(b);
            }
            return new Border { Background = Raised, CornerRadius = new CornerRadius(12), Padding = new Thickness(3), Child = p, HorizontalAlignment = HorizontalAlignment.Left };
        }

        // The same choices, all as wide as the longest one.
        public static FrameworkElement Even(FrameworkElement seg)
        {
            var box = (Border)seg;
            var old = (WrapPanel)box.Child;
            var g = new UniformGrid { Rows = 1 };
            foreach (Button b in old.Children.Cast<Button>().ToList()) { old.Children.Remove(b); b.HorizontalAlignment = HorizontalAlignment.Stretch; g.Children.Add(b); }
            box.Child = g;
            return seg;
        }

        public static Button Switch(string name, bool on, Action<bool> set)
        {
            var knob = new Ellipse { Width = 20, Height = 20, Fill = on ? Brushes.White : Dim, HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(3) };
            var track = new Border { Width = 46, Height = 26, CornerRadius = new CornerRadius(13), Background = on ? Main : Track, Child = knob };
            Button b = Raw(track, () => set(!on), None, Hover, Hover, 16, 36, 4);
            AutomationProperties.SetName(b, name + (on ? ", on" : ", off"));
            return b;
        }

        // ---------- fields ----------

        const string All = "all";
        // For search boxes: the next click starts a new search.
        public static TextBox Renews(this TextBox b) { b.Tag = All; return b; }

        static ControlTemplate InputTemplate(bool line, Brush fill)
        {
            string key = "input/" + line + "/" + fill;
            ControlTemplate t;
            if (Templates.TryGetValue(key, out t)) return t;
            t = new ControlTemplate(typeof(TextBox));
            var back = new FrameworkElementFactory(typeof(Border), "back");
            back.SetValue(Border.CornerRadiusProperty, new CornerRadius(12));
            back.SetValue(Border.BackgroundProperty, line ? None : fill);
            back.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            back.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            back.SetValue(Border.PaddingProperty, new Thickness(line ? 6 : 12, 0, 12, 0));
            var host = new FrameworkElementFactory(typeof(ScrollViewer), "PART_ContentHost");
            host.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            back.AppendChild(host);
            t.VisualTree = back;
            t.Triggers.Add(On(UIElement.IsMouseOverProperty, true, Border.BackgroundProperty, Hover));
            t.Triggers.Add(On(UIElement.IsKeyboardFocusedProperty, true, Border.BorderBrushProperty, Ember));
            t.Seal();
            return Templates[key] = t;
        }

        public static TextBox Input(string value, Action<string> changed, double size = 16, bool line = false, Brush fill = null)
        {
            var b = new TextBox { Text = value, Template = InputTemplate(line, fill ?? Raised), Foreground = Ink, CaretBrush = Ink, SelectionBrush = Main, FontSize = size, FontWeight = line ? FontWeights.SemiBold : FontWeights.Normal, Height = 44, FocusVisualStyle = null };
            b.TextChanged += delegate { changed(b.Text); };
            // a number is nearly always replaced, so the first click or Tab selects all of it
            Func<bool> whole = () => Equals(b.Tag, All) || b.Text.Length > 0 && b.Text.All(c => char.IsDigit(c) || c == '.' || c == ',');
            b.PreviewMouseLeftButtonDown += (o, e) =>
            {
                if (b.IsKeyboardFocusWithin || !whole()) return;
                b.Focus(); b.SelectAll();
                e.Handled = true;
            };
            b.GotKeyboardFocus += delegate { if (whole()) b.SelectAll(); };
            // Enter = done
            b.KeyDown += (o, e) => { if (e.Key == Key.Enter && !e.Handled && whole()) Keyboard.ClearFocus(); };
            return b;
        }

        // Shared by every window: font, dark scroll bars and tooltips.
        public static ResourceDictionary Shared()
        {
            const string ns = "xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'";
            return (ResourceDictionary)XamlReader.Parse("<ResourceDictionary " + ns + @">
<Style TargetType='ScrollBar'><Setter Property='Width' Value='10'/><Setter Property='MinWidth' Value='10'/><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'>
<Track x:Name='PART_Track' IsDirectionReversed='True'><Track.Thumb><Thumb><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Margin='3,0,1,0' CornerRadius='3' Background='#393233'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb></Track>
</ControlTemplate></Setter.Value></Setter></Style>
<Style TargetType='ToolTip'><Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ToolTip'><Border Background='#2b2627' CornerRadius='8' Padding='10,6'><TextBlock Text='{TemplateBinding Content}' Foreground='#f4f1f1' FontSize='14' TextWrapping='Wrap' MaxWidth='380'/></Border></ControlTemplate></Setter.Value></Setter></Style>
</ResourceDictionary>");
        }
    }

    // A slider in the style of the kitchen sink. Arrow keys and the mouse wheel work too.
    public class Bar : FrameworkElement
    {
        readonly int min, max, step;
        readonly Action<int> changed;
        int value;

        public Bar(string name, int min, int max, int step, int value, Action<int> changed)
        {
            this.min = min; this.max = Math.Max(min + 1, max); this.step = step; this.changed = changed;
            this.value = Math.Max(min, Math.Min(this.max, value));
            Height = 30; Focusable = true; Cursor = Cursors.Hand; FocusVisualStyle = null;
            AutomationProperties.SetName(this, name);
        }

        protected override void OnRender(DrawingContext d)
        {
            double r = 11, w = Math.Max(1, ActualWidth - 2 * r), y = ActualHeight / 2, x = r + w * (value - min) / (max - min);
            d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            d.DrawRoundedRectangle(Ui.Track, null, new Rect(0, y - 3, ActualWidth, 6), 3, 3);
            if (value > min) d.DrawRoundedRectangle(Ui.Fill, null, new Rect(0, y - 3, x, 6), 3, 3);
            d.DrawEllipse(Brushes.White, IsKeyboardFocused ? new Pen(Ui.Ember, 3) : null, new Point(x, y), r, r);
        }

        void Set(int v)
        {
            v = Math.Max(min, Math.Min(max, min + (int)Math.Round((v - min) / (double)step) * step));
            if (v == value) return;
            value = v;
            InvalidateVisual();
            changed(v);
        }

        void Follow(MouseEventArgs e) { Set((int)Math.Round(min + (e.GetPosition(this).X - 11) / Math.Max(1, ActualWidth - 22) * (max - min))); }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Follow(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Follow(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { ReleaseMouseCapture(); }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            int by = e.Key == Key.Right || e.Key == Key.Up ? step : e.Key == Key.Left || e.Key == Key.Down ? -step : 0;
            if (by == 0) return;
            Set(value + by);
            e.Handled = true;
        }
    }

    // Game icons. They belong to Grinding Gear Games, so they are not part of this project:
    // the app downloads them once and keeps them in the folder "icons".
    public static class Icons
    {
        static readonly string Folder = Path_("icons");
        static readonly Dictionary<string, List<string>> Links = Read();
        static readonly Dictionary<string, BitmapSource> Ready = new Dictionary<string, BitmapSource>();
        static readonly Dictionary<string, List<WeakReference>> Waiting = new Dictionary<string, List<WeakReference>>();

        static string Path_(string name) { return System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name); }

        static Dictionary<string, List<string>> Read()
        {
            try { return new JavaScriptSerializer().Deserialize<Dictionary<string, List<string>>>(File.ReadAllText(Path_("icons.json"), Encoding.UTF8)); }
            catch { return new Dictionary<string, List<string>>(); }
        }

        static string FileOf(string name) { return System.IO.Path.Combine(Folder, new string(name.Where(c => char.IsLetterOrDigit(c) || c == ' ').ToArray()) + ".png"); }

        public static string Waystone(int tier) { return "Waystone (Tier " + (tier > 0 ? tier : 15) + ")"; }

        static BitmapSource Load(string name)
        {
            BitmapSource b;
            if (Ready.TryGetValue(name, out b)) return b;
            try
            {
                if (!File.Exists(FileOf(name))) return null;
                b = BitmapFrame.Create(new MemoryStream(File.ReadAllBytes(FileOf(name))), BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                b.Freeze();
                return Ready[name] = b;
            }
            catch { return null; }
        }

        // A picture that is part of AutoCraft.exe, see /resource in build.bat.
        public static Image Own(string name, double width)
        {
            var i = new Image { Width = width, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            Stream s = typeof(Icons).Assembly.GetManifestResourceStream(name);
            if (s != null) using (s) i.Source = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            return i;
        }

        public static BitmapSource Picture(string name) { return Load(name); }

        // Every new pixel is the average of all the old ones it covers. WPF's own scaling leaves most of them out.
        static BitmapSource Smaller(BitmapSource big, int size)
        {
            var from = new FormatConvertedBitmap(big, PixelFormats.Pbgra32, null, 0);
            int w = from.PixelWidth, h = from.PixelHeight;
            byte[] old = new byte[w * h * 4], now = new byte[size * size * 4];
            from.CopyPixels(old, w * 4, 0);
            double sx = (double)w / size, sy = (double)h / size;
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    var sum = new double[4];
                    double all = 0;
                    for (int v = (int)(y * sy); v < Math.Min(h, (y + 1) * sy); v++)
                        for (int u = (int)(x * sx); u < Math.Min(w, (x + 1) * sx); u++)
                        {
                            double part = (Math.Min(v + 1, (y + 1) * sy) - Math.Max(v, y * sy)) * (Math.Min(u + 1, (x + 1) * sx) - Math.Max(u, x * sx));
                            all += part;
                            for (int c = 0; c < 4; c++) sum[c] += part * old[(v * w + u) * 4 + c];
                        }
                    for (int c = 0; c < 4; c++) now[(y * size + x) * 4 + c] = (byte)Math.Round(sum[c] / all);
                }
            return BitmapSource.Create(size, size, 96, 96, PixelFormats.Pbgra32, null, now, size * 4);
        }

        // An icon in every size that Windows asks for. Windows would make the small ones itself, but rough ones.
        public static BitmapFrame InSizes(BitmapSource big)
        {
            var all = new List<KeyValuePair<int, byte[]>>();
            foreach (int s in new[] { 16, 20, 24, 32, 40, 48, 64 })
            {
                var png = new PngBitmapEncoder();
                png.Frames.Add(BitmapFrame.Create(Smaller(big, s)));
                using (var m = new MemoryStream()) { png.Save(m); all.Add(new KeyValuePair<int, byte[]>(s, m.ToArray())); }
            }
            var file = new MemoryStream();
            var w = new BinaryWriter(file);
            w.Write((short)0); w.Write((short)1); w.Write((short)all.Count);
            int at = 6 + 16 * all.Count;
            foreach (KeyValuePair<int, byte[]> x in all)
            {
                w.Write((byte)x.Key); w.Write((byte)x.Key); w.Write((short)0); w.Write((short)1); w.Write((short)32); w.Write(x.Value.Length); w.Write(at);
                at += x.Value.Length;
            }
            foreach (KeyValuePair<int, byte[]> x in all) w.Write(x.Value);
            w.Flush(); file.Position = 0;
            return BitmapFrame.Create(file, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }

        // An empty space of the same size stands in until the picture is there.
        public static Image Get(string name, double height, bool shadow = false)
        {
            var i = new Image { Height = height, Width = height, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Center, Source = Load(name) };
            RenderOptions.SetBitmapScalingMode(i, BitmapScalingMode.HighQuality);
            if (shadow) i.Effect = new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = 0.7 };
            if (i.Source == null && Links.ContainsKey(name)) Wait(name, i);
            return i;
        }

        static void Wait(string name, Image i)
        {
            List<WeakReference> l;
            if (!Waiting.TryGetValue(name, out l)) Waiting[name] = l = new List<WeakReference>();
            l.Add(new WeakReference(i));
        }

        // ---------- pictures of item bases ----------

        // There are about 600, so each one is only downloaded when a page shows it. art = its place in the game files, as in gear-data.json.
        static readonly Queue<string> Wanted = new Queue<string>();
        static readonly Dictionary<string, DateTime> Asked = new Dictionary<string, DateTime>();
        static int loaders;

        static string[] ArtUrl(string art) { return new[] { "https://repoe-fork.github.io/poe2/" + Uri.EscapeUriString(art) + ".png" }; }

        public static Image Art(string art, double height, bool shadow = false)
        {
            Image i = Get(art, height, shadow);
            if (i.Source != null || string.IsNullOrEmpty(art)) return i;
            Wait(art, i);
            DateTime last;
            if (Asked.TryGetValue(art, out last) && (DateTime.Now - last).TotalMinutes < 1) return i; // on its way, or it just failed
            Asked[art] = DateTime.Now;
            System.Windows.Threading.Dispatcher ui = i.Dispatcher;
            lock (Wanted)
            {
                Wanted.Enqueue(art);
                if (loaders >= 4) return i;
                loaders++;
            }
            var t = new Thread(() =>
            {
                while (true)
                {
                    string now;
                    lock (Wanted)
                    {
                        if (Wanted.Count == 0) { loaders--; return; }
                        now = Wanted.Dequeue();
                    }
                    if (Fetch(now, ArtUrl(now))) ui.BeginInvoke((Action)(() => Show(now)));
                }
            }) { IsBackground = true };
            t.Start();
            return i;
        }

        // ---------- weapons, turned and zoomed in on the part that tells what they are ----------

        class Cut { public double Turn, Share, X, Y; public bool Whole, Trim; } // degrees; height as a share of the turned picture; place of the cut, 0 = left or top, 1 = right or bottom

        static Cut Zoom(double turn, double share) { return new Cut { Turn = turn, Share = share, X = 1 }; }
        static Cut All(double turn) { return new Cut { Turn = turn, Share = 1, X = 0.5, Y = 0.5, Whole = true }; }

        static readonly Dictionary<string, Cut> Cuts = new Dictionary<string, Cut> // by GearKind.Type
        {
            { "One-hand mace", Zoom(22, 0.78) }, { "One-hand sword", All(30) }, { "One-hand axe", Zoom(18, 0.8) }, { "Spear", Zoom(38, 0.62) }, { "Dagger", All(38) }, { "Flail", new Cut { Share = 0.8, X = 1, Y = 1 } }, { "Sceptre", Zoom(22, 0.8) }, { "Wand", All(34) },
            { "Two-hand mace", Zoom(24, 0.76) }, { "Two-hand sword", All(30) }, { "Two-hand axe", Zoom(26, 0.76) }, { "Quarterstaff", Zoom(38, 0.66) }, { "Bow", new Cut { Turn = 28, Share = 0.97, X = 0.5, Y = 0.5 } }, { "Crossbow", Zoom(22, 0.86) }, { "Staff", Zoom(38, 0.64) }
        };

        public static bool Zooms(string type) { return Cuts.ContainsKey(type); }

        // The picture of a base, 4 wide and 3 high for weapons, for places where it stands for its type. Others only lose their empty edge, so that they sit in the middle.
        public static Image Gear(string art, string type, double height)
        {
            Image i = Art(art, height);
            Cut c;
            bool cut = Cuts.TryGetValue(type, out c);
            i.Tag = c = cut ? c : Trimmed;
            if (cut) i.Width = height * 4 / 3;
            if (i.Source != null) i.Source = Part(art, (BitmapSource)i.Source, c);
            return i;
        }

        static readonly Cut Trimmed = new Cut { Trim = true };
        static readonly Dictionary<string, BitmapSource> Parts = new Dictionary<string, BitmapSource>();

        static BitmapSource Part(string name, BitmapSource b, Cut c)
        {
            const int Wide = 280, High = 210;
            BitmapSource done;
            string key = name + "/" + (c.Trim ? "trim" : c.Turn + "/" + c.Share);
            if (Parts.TryGetValue(key, out done)) return done;
            if (c.Trim)
            {
                Int32Rect seen = Seen(new FormatConvertedBitmap(b, PixelFormats.Bgra32, null, 0));
                if (seen.Width < 1) return b;
                done = new CroppedBitmap(b, seen);
                done.Freeze();
                return Parts[key] = done;
            }
            // turned, twice as large so that it stays sharp
            double w = b.PixelWidth * 2, h = b.PixelHeight * 2;
            var m = Matrix.Identity;
            m.Rotate(c.Turn);
            Rect box = Rect.Transform(new Rect(0, 0, w, h), m);
            m.Translate(-box.X, -box.Y);
            BitmapSource turned = Paint((int)Math.Ceiling(box.Width), (int)Math.Ceiling(box.Height), b, new Rect(0, 0, w, h), m);
            // what is really there, without the empty edge
            int tw = turned.PixelWidth, th = turned.PixelHeight;
            Int32Rect there = Seen(turned);
            if (there.Width < 1) return b;
            int left = there.X, top = there.Y;
            double iw = there.Width, ih = there.Height, cutH = ih * c.Share * 1.1;
            if (c.Whole) cutH = Math.Max(cutH, iw * 1.1 * 0.75);
            double cutW = cutH * 4 / 3, edge = cutH * 0.05, canvasW = Math.Max(cutW, iw + 2 * edge), canvasH = c.Whole ? Math.Max(cutH, ih + 2 * edge) : ih + 2 * edge;
            double atX = (canvasW > cutW ? edge : (canvasW - iw) / 2) - (canvasW - cutW) * c.X, atY = (canvasH - ih) / 2 - (canvasH - cutH) * c.Y, scale = High / cutH;
            BitmapSource cut = Paint(Wide, High, turned, new Rect((atX - left) * scale, (atY - top) * scale, tw * scale, th * scale), Matrix.Identity);
            // the game's weapons are dark
            var px = new byte[Wide * High * 4];
            cut.CopyPixels(px, Wide * 4, 0);
            for (int i = 0; i < px.Length; i += 4) for (int j = 0; j < 3; j++) px[i + j] = (byte)Math.Min(px[i + 3], px[i + j] * 1.35);
            done = BitmapSource.Create(Wide, High, 96, 96, PixelFormats.Pbgra32, null, px, Wide * 4);
            done.Freeze();
            return Parts[key] = done;
        }

        // The part of a picture that is not empty.
        static Int32Rect Seen(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight, left = w, top = h, right = 0, bottom = 0;
            var px = new byte[w * h * 4];
            b.CopyPixels(px, w * 4, 0);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    if (px[(y * w + x) * 4 + 3] > 40) { left = Math.Min(left, x); right = Math.Max(right, x + 1); top = Math.Min(top, y); bottom = Math.Max(bottom, y + 1); }
            return right <= left ? new Int32Rect() : new Int32Rect(left, top, right - left, bottom - top);
        }

        static BitmapSource Paint(int w, int h, BitmapSource b, Rect at, Matrix turn)
        {
            var g = new DrawingGroup();
            RenderOptions.SetBitmapScalingMode(g, BitmapScalingMode.HighQuality);
            using (DrawingContext d = g.Open()) { d.PushTransform(new MatrixTransform(turn)); d.DrawImage(b, at); d.Pop(); }
            var v = new DrawingVisual();
            using (DrawingContext d = v.RenderOpen()) d.DrawDrawing(g);
            var r = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            r.Render(v);
            return r;
        }

        // For the pictures of the pages: waits until these are there. Returns how many are missing.
        public static int ArtNow(IEnumerable<string> arts)
        {
            int missing = 0;
            System.Threading.Tasks.Parallel.ForEach(arts.Distinct().ToList(), new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 8 }, a => { if (!File.Exists(FileOf(a)) && !Fetch(a, ArtUrl(a))) Interlocked.Increment(ref missing); });
            return missing;
        }

        public static event Action<string> Came; // a picture was downloaded

        static void Show(string name)
        {
            List<WeakReference> l;
            BitmapSource b = Load(name);
            if (b != null && Came != null) Came(name);
            if (b == null || !Waiting.TryGetValue(name, out l)) return;
            foreach (WeakReference r in l) { var i = r.Target as Image; if (i != null) i.Source = i.Tag is Cut ? Part(name, b, (Cut)i.Tag) : b; }
            Waiting.Remove(name);
        }

        // Gets the missing ones. "there" is called for each picture, on this thread. Returns how many are still missing.
        public static int Download(Action<string> there)
        {
            int missing = 0;
            foreach (KeyValuePair<string, List<string>> k in Links)
            {
                if (File.Exists(FileOf(k.Key))) continue;
                if (Fetch(k.Key, k.Value)) there(k.Key); else missing++;
            }
            return missing;
        }

        // Downloads one picture from the first address that has it.
        static bool Fetch(string name, IEnumerable<string> urls)
        {
            foreach (string url in urls)
                try
                {
                    Directory.CreateDirectory(Folder);
                    ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                    if (ServicePointManager.DefaultConnectionLimit < 8) ServicePointManager.DefaultConnectionLimit = 8;
                    using (var web = new WebClient())
                    {
                        web.Headers[HttpRequestHeader.UserAgent] = "AutoCraft";
                        byte[] data = web.DownloadData(url);
                        if (data.Length < 8 || data[0] != 0x89 || data[1] != 'P') continue;
                        File.WriteAllBytes(FileOf(name) + ".part", data);
                        File.Move(FileOf(name) + ".part", FileOf(name));
                    }
                    return true;
                }
                catch { try { File.Delete(FileOf(name) + ".part"); } catch { } }
            return false;
        }

        public static void DownloadInBackground(System.Windows.Threading.Dispatcher ui)
        {
            var t = new Thread(() => Download(n => ui.BeginInvoke((Action)(() => Show(n))))) { IsBackground = true };
            t.Start();
        }
    }
}
