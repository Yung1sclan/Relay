using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using static System.Windows.HorizontalAlignment;
partial class Desk : Window
{
    static string AppsRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
    static string SuiteApp(string name)
    {
        var portable = Path.Combine(AppContext.BaseDirectory, name.Replace(' ', '-') + ".exe");
        if (File.Exists(portable)) return portable;
        var sibling = Path.Combine(AppsRoot, name, name + ".exe");
        if (File.Exists(sibling)) return sibling;
        return Path.GetFullPath(Path.Combine(AppsRoot, "..", "..", name.Replace(' ', '-'), "Apps", name, name + ".exe"));
    }
    static Brush Paint(string hex) => (Brush)new BrushConverter().ConvertFromString("#" + hex);
    static Brush bg = Paint("191a1b"), panel = Paint("222425"), edge = Paint("383b3d"), soft = Paint("a9adae"), lime = Paint("bcfa72"), white = Paint("f5f6f6"), red = Paint("ff9989");
    static FontFamily TypefaceFor(string name) => new(new Uri("pack://application:,,,/"), "./#" + name);
    static FontFamily heading = TypefaceFor("Inter");
    static TextBlock Label(string text, double size = 15, Brush color = null, bool bold = false)
    {
        var t = new TextBlock { Text = text, Foreground = color ?? white, FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        if (bold) t.FontFamily = heading;
        return t;
    }
    static StackPanel Row(params UIElement[] items)
    {
        var r = Column(items); r.Orientation = Orientation.Horizontal; return r;
    }
    static StackPanel Column(params UIElement[] items)
    {
        var r = new StackPanel(); foreach (var i in items) r.Children.Add(i); return r;
    }
    static Grid Pair(UIElement left, UIElement right)
    {
        var g = new Grid(); g.ColumnDefinitions.Add(new()); g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
        Grid.SetColumn(right, 1); g.Children.Add(left); g.Children.Add(right); return g;
    }
    static Border Box(UIElement child, int padding = 14, Brush color = null) => new() { Child = child, Padding = new Thickness(padding), Background = panel, BorderBrush = color ?? edge, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 0, 10) };
    static Button Btn(string text, Action click, bool primary = false)
    {
        var b = new Button { Content = text, Cursor = Cursors.Hand, Padding = new Thickness(13, 8, 13, 8), Margin = new Thickness(5, 0, 0, 0), Background = primary ? lime : Paint("303335"), Foreground = primary ? bg : white, VerticalAlignment = VerticalAlignment.Center };
        var shell = new FrameworkElementFactory(typeof(Border)); shell.SetValue(Border.CornerRadiusProperty, new CornerRadius(9)); shell.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty)); shell.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var c = new FrameworkElementFactory(typeof(ContentPresenter)); c.SetValue(FrameworkElement.HorizontalAlignmentProperty, Center); shell.AppendChild(c);
        b.Template = new ControlTemplate(typeof(Button)) { VisualTree = shell };
        b.MouseEnter += (_, _) => b.Background = primary ? Paint("d4ffa4") : Paint("484c4e");
        b.MouseLeave += (_, _) => b.Background = primary ? lime : Paint("303335");
        b.IsEnabledChanged += (_, _) => b.Opacity = b.IsEnabled ? 1 : .45;
        b.Click += (_, _) => click(); return b;
    }
    static void Open(string path) => Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
    static async Task<string> Run(string tool, string[] args, int seconds = 0)
    {
        var info = new ProcessStartInfo(tool) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardError = true, RedirectStandardOutput = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        using var p = Process.Start(info);
        var output = p.StandardOutput.ReadToEndAsync(); var err = p.StandardError.ReadToEndAsync();
        var wait = p.WaitForExitAsync();
        if (seconds > 0 && await Task.WhenAny(wait, Task.Delay(seconds * 1000)) != wait) { p.Kill(true); throw new TimeoutException(); }
        await wait;
        if (p.ExitCode != 0) throw new Exception((await err).Trim().Split('\n').Last());
        return (await output).Trim();
    }
    DockPanel body = new() { Margin = new Thickness(24, 0, 24, 18) };
    TextBlock status = Label("", 14, soft);
    bool testing;
    void AddTop(FrameworkElement item, int gap = 16)
    {
        item.Margin = new Thickness(0, 0, 0, gap); DockPanel.SetDock(item, Dock.Top); body.Children.Add(item);
    }
    void Bottom(FrameworkElement item)
    {
        item.Margin = new Thickness(0, 10, 0, 0); DockPanel.SetDock(item, Dock.Bottom); body.Children.Add(item);
    }
    void Scroll(UIElement items) => body.Children.Add(new ScrollViewer { Content = items, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
    Desk(string[] args)
    {
        Title = System.Reflection.Assembly.GetExecutingAssembly().GetName().Name;
        testing = args.FirstOrDefault() == "--test";
        if (testing) {
            var tests = Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "Tests", Title + "-" + Guid.NewGuid().ToString("N")));
            Directory.SetCurrentDirectory(tests.FullName);
        }
        bool shelf = Title == "DropZone";
        Width = shelf ? 425 : 710; Height = shelf ? 485 : 585;
        if (Title == "Capture") { Width = 940; Height = 700; }
        if (Title == "Flow") { Width = 790; Height = 670; }
        if (Title == "SaveVault") { Width = 800; Height = 650; }
        if (Title == "Relay") { Width = 760; Height = 710; }
        if (Title == "Mixdown") { Width = 820; Height = 660; }
        MinWidth = shelf ? 380 : 650; MinHeight = shelf ? 310 : 480;
        if (Title == "Capture") { MinWidth = 820; MinHeight = 560; }
        if (Title == "Flow" || Title == "Mixdown" || Title == "SaveVault") { MinWidth = 700; MinHeight = 530; }
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowStyle = WindowStyle.None;
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new() { CaptionHeight = 0, GlassFrameThickness = new Thickness(0), ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });
        Background = bg; Foreground = white; FontFamily = TypefaceFor("HK Grotesk"); FontSize = 15;
        Icon = BitmapFrame.Create(new Uri("pack://application:,,,/" + Title + ".ico"));
        Content = body;
        var logo = new Image { Source = BitmapFrame.Create(new Uri("pack://application:,,,/" + Title + ".ico")).Decoder.Frames.Last(), Width = 34, Height = 34, Margin = new Thickness(0, 0, 10, 0) };
        var controls = Row(Btn("−", () => WindowState = WindowState.Minimized), Btn("×", Close));
        ((Button)controls.Children[0]).ToolTip = "Minimise";
        ((Button)controls.Children[1]).ToolTip = "Close";
        var header = new Border { Child = Pair(Row(logo, Label(Title, 23, white, true)), controls), Height = 74, BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = edge, Background = bg };
        header.MouseLeftButtonDown += (_, e) => { if (e.ClickCount == 2) WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal; else if (e.LeftButton == MouseButtonState.Pressed) DragMove(); };
        AddTop(header, 20);
        Relay();
        if (testing) { ShowInTaskbar = false; Left = -10000; WindowStartupLocation = WindowStartupLocation.Manual; Topmost = false; }
        if (testing) Loaded += async (_, _) =>
        {
            try { await Test(); Application.Current.Shutdown(0); }
            catch (Exception ex) { File.WriteAllText(Title + ".error", ex.ToString()); Application.Current.Shutdown(1); }
        };
    }
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr hwnd, int command);
    [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
    [STAThread]
    static int Main(string[] args)
    {
        var name = System.Reflection.Assembly.GetExecutingAssembly().GetName().Name;
        using var instance = new System.Threading.Mutex(true, @"Local\Interrupted." + name, out var first);
        if (!first && args.FirstOrDefault() != "--test" && name != "DropZone" && name != "Universal Converter")
        {
            var other = Process.GetProcessesByName(name).FirstOrDefault(p => p.Id != Environment.ProcessId && p.MainWindowTitle == name);
            if (other != null) {
                ShowWindowAsync(other.MainWindowHandle, 9);
                SetForegroundWindow(other.MainWindowHandle);
            }
            return 0;
        }
        var app = new Application();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Theme.xaml") });
        app.DispatcherUnhandledException += (_, e) => { MessageBox.Show(e.Exception.Message, "Unable to complete action"); e.Handled = true; };
        return app.Run(new Desk(args));
    }
}

