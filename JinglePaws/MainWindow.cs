using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using System.Windows.Threading;
using WinForms = System.Windows.Forms;
using Drawing = System.Drawing;

namespace JinglePaws;

public static class EntryPoint
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Console tooling modes run without the WPF message loop; the pet itself is a normal WPF app.
        if (args.Length > 0 && args[0] == "--smoke-test") return TestSuite.Run(args.Length > 1 ? args[1] : "artifacts");
        var app = new App();
        return app.Run();
    }
}

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (e.Args.Length > 0 && e.Args[0] == "--render")
        {
            var output = e.Args.Length > 1 ? e.Args[1] : "render.png";
            var window = new MainWindow(false) { ShowActivated = false };
            window.Show();
            window.RenderSnapshot(output);
            window.Close();
            Shutdown();
            return;
        }
        var main = new MainWindow(true);
        MainWindow = main;
        main.Show();
    }
}

public partial class MainWindow : Window
{
    private readonly bool _interactive;
    private readonly KittenArt _cat = new();
    private readonly DispatcherTimer _frame;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly Random _random = new();
    private readonly DrumSynth _synth;
    private readonly (double X, double Y, double Rx, double Ry)[] _hotspots = KitRules.Positions;
    private readonly bool[] _held = new bool[8];
    private readonly double[] _lastHit = new double[8];
    private readonly double[] _peak = new double[8];
    private readonly Grid[] _pads = new Grid[8];
    private readonly Border[] _padBorders = new Border[8];
    private readonly Ellipse[] _padDots = new Ellipse[8];
    private readonly TextBlock[] _padKeys = new TextBlock[8];
    private readonly TextBlock _countText = new TextBlock(), _timeText = new TextBlock(), _tempoText = new TextBlock(), _soundText = new TextBlock(), _guideText = new TextBlock();
    private Button _soundButton, _autoButton, _modeButton, _guideButton, _pinButton, _helpButton;
    private readonly Border _panel, _toastBorder;
    private readonly TextBlock _toastText, _stageStatus;
    private readonly Canvas _stage;
    private readonly Grid _controls;
    private readonly ScaleTransform _stageScale = new ScaleTransform();
    private readonly TranslateTransform _panelMove = new TranslateTransform();
    private readonly Stopwatch _toastClock = new Stopwatch();
    private double _prev = 0, _kick, _squint, _autoFade, _tempo;
    private double _nextAuto = -1, _nextMetro = -1, _comboWindow;
    private int _step, _groove, _count, _combo, _beat = -1;
    private bool _auto, _guide, _pinned = true;
    private bool? _compact;
    private WinForms.NotifyIcon? _tray;
    private Drawing.Icon? _trayIcon;
    private IntPtr _hwnd;

    public MainWindow(bool interactive)
    {
        _interactive = interactive;
        Title = "JinglePaws · 铃铛爪圣诞鼓手";
        Width = 800; Height = 804; WindowStyle = WindowStyle.None; AllowsTransparency = true;
        Background = Brushes.Transparent; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = interactive;
        Topmost = true; UseLayoutRounding = true; TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Icon = BitmapFrameFromResource();
        // Drawing is clipped by the artwork alpha; the panel and key beds are deliberate hit targets.
        FontFamily = new FontFamily("Microsoft YaHei UI, Segoe UI");
        _synth = new DrumSynth(a => Dispatcher.BeginInvoke(a));
        // A "sounds" folder next to the exe may hold replacement WAV files (01-hihat.wav … 08-ride.wav).
        _synth.LoadSamples(DrumSynth.DefaultSampleFolder());
        _synth.Changed += OnSoundChanged;
        BuildLayout(out _panel, out _panelMove, out _controls, out _stage, out _soundButton, out _autoButton, out _modeButton,
            out _guideButton, out _pinButton, out _helpButton, out _toastBorder, out _toastText, out _stageStatus);
        _frame = new DispatcherTimer(DispatcherPriority.Render, Dispatcher) { Interval = TimeSpan.FromMilliseconds(16) };
        _frame.Tick += OnFrame;
        _frame.Start();
        if (_interactive)
        {
            _synth.Start();
            // First run: drop the built-in drum voices into a "sounds" folder beside the app as editable WAVs.
            InitTray();
            var area = WinForms.Screen.PrimaryScreen!.WorkingArea;
            Left = Math.Max(area.Left, area.Right - Width - 48); Top = Math.Max(area.Top, area.Bottom - Height - 12);
            SourceInitialized += (_, _) => { _hwnd = new WindowInteropHelper(this).Handle; if (_pinned) Topmost = true; };
            MouseLeftButtonDown += (_, e) => { if (e.ButtonState == MouseButtonState.Pressed) try { DragMove(); } catch { } };
            PreviewKeyDown += OnKeyDown; PreviewKeyUp += OnKeyUp;
            Deactivated += (_, _) => { for (int i = 0; i < 8; i++) _held[i] = false; };
            Closed += (_, _) => { _frame.Stop(); _synth.Dispose(); _tray?.Dispose(); _trayIcon?.Dispose(); };
        }
        Loaded += (_, _) => UpdateGuide();
    }

    private static System.Windows.Media.Imaging.BitmapImage? BitmapFrameFromResource()
    {
        try { return new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/JinglePaws;component/Assets/app.ico", UriKind.Absolute)); }
        catch { return null; }
    }

    private void BuildLayout(out Border panel, out TranslateTransform move, out Grid controls, out Canvas stage,
        out Button sound, out Button auto, out Button mode, out Button guide, out Button pin, out Button help,
        out Border toast, out TextBlock toastText, out TextBlock stageStatus)
    {
        move = _panelMove;
        var root = new Grid();
        root.Background = Brushes.Transparent;
        Content = root;
        var art = new Grid { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Width = 760, Height = 670, ClipToBounds = false, RenderTransform = _stageScale };
        stage = new Canvas { Width = 760, Height = 670, Background = Brushes.Transparent, ClipToBounds = false };
        stage.Children.Add(_cat);
        stageStatus = new TextBlock { Text = "JINGLE PAWS", FontSize = 11, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(71, 101, 86)), Opacity = .88, RenderTransform = new RotateTransform(-1.5) };
        Canvas.SetLeft(stageStatus, 84); Canvas.SetTop(stageStatus, 91);
        stage.Children.Add(stageStatus);
        // Mouse hit regions follow the instrument positions; the drum plate is the single visual layer.
        for (var i = 0; i < 8; i++)
        {
            var hit = new Ellipse { Width = _hotspots[i].Rx * 2, Height = _hotspots[i].Ry * 2, Fill = new SolidColorBrush(Color.FromArgb(1, 255, 255, 255)), ToolTip = $"{KitRules.Kits[i].Name} · {KitRules.KeyFor(i)}" };
            var captured = i;
            hit.MouseLeftButtonDown += (_, e) => { e.Handled = true; SetHeld(captured, true); Hit(captured, .86); };
            hit.MouseLeftButtonUp += (_, e) => { SetHeld(captured, false); e.Handled = true; };
            hit.MouseLeave += (_, _) => { if (Mouse.LeftButton != MouseButtonState.Pressed) { SetHeld(captured, false); } };
            Canvas.SetLeft(hit, _hotspots[i].X - _hotspots[i].Rx); Canvas.SetTop(hit, _hotspots[i].Y - _hotspots[i].Ry);
            stage.Children.Add(hit);
        }
        art.Children.Add(stage);
        root.Children.Add(art);
        // A small, friendly header. It leaves most of the desktop completely untouched.
        var brand = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(40, 22, 0, 0),
            Padding = new Thickness(11, 6, 13, 6), CornerRadius = new CornerRadius(12),
            Background = new SolidColorBrush(Color.FromArgb(242, 252, 248, 238)), BorderBrush = new SolidColorBrush(Color.FromRgb(217, 201, 173)), BorderThickness = new Thickness(1),
            Child = new TextBlock { Text = "JinglePaws", FontFamily = new FontFamily("Georgia"), FontWeight = FontWeights.Bold, FontSize = 16, Foreground = new SolidColorBrush(Color.FromRgb(23, 89, 69)) }
        };
        root.Children.Add(brand);
        var top = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 20, 32, 0) };
        help = IconButton("?", "演奏帮助 · F1", 34);
        mode = IconButton("♫ 模式", "演奏 / 自动节拍 · Space", 89); mode.Margin = new Thickness(6, 0, 0, 0);
        var guideState = new Binding(nameof(_guide)) { Source = this, Mode = BindingMode.OneWay, Converter = new GuideLabelConverter() };
        _guideText.SetBinding(TextBlock.TextProperty, guideState);
        guide = new Button { Content = _guideText, Width = 58, Height = 33, FontSize = 11, Padding = new Thickness(7, 5, 7, 5), Background = new SolidColorBrush(Color.FromArgb(231, 249, 246, 235)), Foreground = new SolidColorBrush(Color.FromRgb(67, 86, 73)), BorderBrush = new SolidColorBrush(Color.FromRgb(200, 195, 175)), BorderThickness = new Thickness(1), ToolTip = "显示 / 隐藏鼓垫键位 · K", Style = FlatButton(), IsTabStop = false }; guide.Margin = new Thickness(6, 0, 0, 0);
        pin = IconButton("置顶", "置顶 / 取消置顶", 58); pin.Margin = new Thickness(6, 0, 0, 0);
        sound = IconButton("声音", "声音开 / 关 · M", 58); sound.Margin = new Thickness(6, 0, 0, 0);
        top.Children.Add(help); top.Children.Add(mode); top.Children.Add(guide); top.Children.Add(pin); top.Children.Add(sound);
        root.Children.Add(top);
        help.Click += (_, _) => ToggleHelp(); mode.Click += (_, _) => ToggleAuto(); guide.Click += (_, _) => { _guide = !_guide; UpdateGuide(); };
        pin.Click += (_, _) => TogglePin(); sound.Click += (_, _) => ToggleSound();

        panel = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 12), Width = 720,
            Background = new SolidColorBrush(Color.FromArgb(250, 250, 247, 236)), BorderBrush = new SolidColorBrush(Color.FromRgb(209, 192, 158)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(25), Padding = new Thickness(16, 11, 16, 14),
            RenderTransform = _panelMove,
            Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 20, ShadowDepth = 5, Opacity = .18, Color = Color.FromRgb(58, 54, 36) }
        };
        var stack = new StackPanel();
        panel.Child = stack;
        var header = new Grid(); header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); header.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var titleRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        titleRow.Children.Add(new TextBlock { Text = "圣诞鼓手", FontSize = 16, FontWeight = FontWeights.Bold, Foreground = new SolidColorBrush(Color.FromRgb(31, 79, 65)), VerticalAlignment = VerticalAlignment.Center });
        var pill = new Border { Background = new SolidColorBrush(Color.FromRgb(235, 224, 201)), CornerRadius = new CornerRadius(10), Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(10, 0, 0, 0), Child = _modeButton = new Button { Content = "♪ 自由演奏", Style = FlatButton(), Foreground = new SolidColorBrush(Color.FromRgb(100, 78, 44)), FontSize = 11, IsTabStop = false } };
        _modeButton.Click += (_, _) => ToggleAuto(); titleRow.Children.Add(pill);
        Grid.SetColumn(titleRow, 0); header.Children.Add(titleRow);
        var counter = new StackPanel { Orientation = Orientation.Horizontal };
        counter.Children.Add(new TextBlock { Text = "节拍", FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(131, 119, 93)), VerticalAlignment = VerticalAlignment.Center });
        counter.Children.Add(_tempoText); counter.Children.Add(new Border { Width = 1, Height = 12, Margin = new Thickness(10, 0, 10, 0), Background = new SolidColorBrush(Color.FromRgb(215, 204, 180)) });
        counter.Children.Add(_timeText);
        _tempoText.FontFamily = new FontFamily("Cascadia Mono, Consolas"); _timeText.FontFamily = new FontFamily("Cascadia Mono, Consolas");
        _tempoText.FontSize = 12; _timeText.FontSize = 12; _timeText.Foreground = new SolidColorBrush(Color.FromRgb(115, 103, 81)); _timeText.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(counter, 1); header.Children.Add(counter); stack.Children.Add(header);
        controls = new Grid { Margin = new Thickness(0, 10, 0, 0) };
        var padTemplate = PadStyle();
        for (var i = 0; i < 8; i++)
        {
            var index = i;
            var border = new Border { Style = padTemplate, Margin = new Thickness(i == 0 || i == 4 ? 0 : 5, 0, i == 3 || i == 7 ? 0 : 5, 0), Cursor = Cursors.Hand };
            _padBorders[i] = border;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dot = new Ellipse { Width = 6, Height = 6, Margin = new Thickness(0, 0, 7, 0), Fill = new SolidColorBrush(Color.FromRgb(211, 167, 82)), VerticalAlignment = VerticalAlignment.Center };
            _padDots[i] = dot; grid.Children.Add(dot);
            var name = new TextBlock { Text = KitRules.Kits[i].Name, FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(63, 67, 56)), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(name, 1); grid.Children.Add(name);
            var key = new TextBlock { Text = KitRules.KeyFor(i), FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontWeight = FontWeights.Bold, FontSize = 12, Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Foreground = new SolidColorBrush(Color.FromRgb(30, 101, 79)) };
            _padKeys[i] = key; Grid.SetColumn(key, 2); grid.Children.Add(key);
            border.Child = grid; _pads[i] = grid;
            border.MouseLeftButtonDown += (_, e) => { border.CaptureMouse(); SetHeld(index, true); Hit(index, .86); e.Handled = true; };
            border.MouseLeftButtonUp += (_, e) => { border.ReleaseMouseCapture(); SetHeld(index, false); e.Handled = true; };
            border.LostMouseCapture += (_, _) => SetHeld(index, false);
            controls.Children.Add(border);
        }
        stack.Children.Add(controls);
        var footer = new Grid { Margin = new Thickness(0, 9, 0, 0) };
        footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var hint = new TextBlock { Text = "按住鼓垫连打，试试一起敲响两种鼓。", Foreground = new SolidColorBrush(Color.FromRgb(128, 115, 91)), FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
        footer.Children.Add(hint);
        auto = new Button { Content = "✦ 自动演奏", Style = FlatButton(), FontSize = 11, Foreground = new SolidColorBrush(Color.FromRgb(31, 102, 78)), Background = new SolidColorBrush(Color.FromRgb(229, 240, 224)), Padding = new Thickness(9, 4, 9, 4), IsTabStop = false };
        Grid.SetColumn(auto, 1); auto.Click += (_, _) => ToggleAuto(); footer.Children.Add(auto); stack.Children.Add(footer);
        root.Children.Add(panel);

        toast = new Border { Background = new SolidColorBrush(Color.FromArgb(245, 29, 67, 55)), CornerRadius = new CornerRadius(14), Padding = new Thickness(12, 7, 12, 7), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 67, 0, 0), IsHitTestVisible = false, Opacity = 0 };
        toastText = new TextBlock { FontSize = 12, Foreground = new SolidColorBrush(Color.FromRgb(255, 245, 219)), Text = "" };
        toast.Child = toastText; root.Children.Add(toast);
        SizeChanged += (_, _) => ArrangeControls();
        Loaded += (_, _) => ArrangeControls();
        ArrangeControls();
    }

    private static Style PadStyle()
    {
        var style = new Style(typeof(Border));
        style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
        style.Setters.Add(new Setter(Border.BorderBrushProperty, new SolidColorBrush(Color.FromRgb(217, 207, 183))));
        style.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1)));
        style.Setters.Add(new Setter(Border.PaddingProperty, new Thickness(10, 6, 10, 6)));
        style.Setters.Add(new Setter(Border.CornerRadiusProperty, new CornerRadius(11)));
        style.Setters.Add(new Setter(Border.BackgroundProperty, new SolidColorBrush(Color.FromRgb(237, 236, 217))));
        style.Setters.Add(new Setter(UIElement.RenderTransformOriginProperty, new Point(.5, .5)));
        style.Setters.Add(new Setter(UIElement.RenderTransformProperty, new ScaleTransform(1, 1)));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(UIElement.OpacityProperty, .8));
        style.Triggers.Add(hover);
        return style;
    }

    private static Style FlatButton()
    {
        var style = new Style(typeof(Button));
        style.Setters.Add(new Setter(Control.CursorProperty, Cursors.Hand));
        style.Setters.Add(new Setter(Control.FocusableProperty, false));
        style.Setters.Add(new Setter(Control.BackgroundProperty, Brushes.Transparent));
        var template = new FrameworkElementFactory(typeof(Border));
        template.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(BackgroundProperty));
        template.SetValue(Border.PaddingProperty, new TemplateBindingExtension(PaddingProperty));
        template.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
        var content = new FrameworkElementFactory(typeof(ContentPresenter));
        content.SetValue(System.Windows.Controls.ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
        content.SetValue(System.Windows.Controls.ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
        template.AppendChild(content);
        style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Button)) { VisualTree = template }));
        var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
        hover.Setters.Add(new Setter(Control.OpacityProperty, .73)); style.Triggers.Add(hover);
        return style;
    }

    private Button IconButton(string text, string tip, double width)
    {
        var b = new Button { Content = text, Width = width, Height = 33, FontSize = 11, Padding = new Thickness(7, 5, 7, 5), Background = new SolidColorBrush(Color.FromArgb(231, 249, 246, 235)), Foreground = new SolidColorBrush(Color.FromRgb(67, 86, 73)), BorderBrush = new SolidColorBrush(Color.FromRgb(200, 195, 175)), BorderThickness = new Thickness(1), ToolTip = tip, Style = FlatButton(), IsTabStop = false };
        return b;
    }

    private void ArrangeControls()
    {
        if (_controls is null || ActualWidth <= 0) return;
        var compact = ActualWidth < 620;
        if (_compact != compact)
        {
            _compact = compact; _controls.Children.Clear(); _controls.RowDefinitions.Clear(); _controls.ColumnDefinitions.Clear();
            var cols = compact ? 2 : 4;
            for (var c = 0; c < cols; c++) _controls.ColumnDefinitions.Add(new ColumnDefinition());
            for (var r = 0; r < (compact ? 4 : 2); r++) _controls.RowDefinitions.Add(new RowDefinition { Height = new GridLength(36) });
            for (var i = 0; i < 8; i++)
            {
                Grid.SetColumn(_padBorders[i], i % cols); Grid.SetRow(_padBorders[i], i / cols);
                _controls.Children.Add(_padBorders[i]);
            }
        }
        _panel.Width = Math.Clamp(ActualWidth - 54, 344, 720);
        _panelMove.X = 0; _panelMove.Y = 0;
        var artHeight = Math.Clamp(ActualHeight - _panel.ActualHeight - 15, 292, 670);
        _stageScale.ScaleX = _stageScale.ScaleY = Math.Min(artHeight / 670.0, (ActualWidth - 32) / 760.0);
        _stageScale.CenterY = 0;
        _cat.Width = 760; _cat.Height = 670;
        _stage.HorizontalAlignment = HorizontalAlignment.Center;
    }

    private void InitTray()
    {
        try
        {
            _tray = new WinForms.NotifyIcon { Text = "JinglePaws · 圣诞鼓手", Icon = Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!), Visible = true };
            _trayIcon = _tray.Icon;
            var menu = new WinForms.ContextMenuStrip();
            menu.Items.Add("显示小猫", null, (_, _) => RestoreFromTray());
            menu.Items.Add("自动演奏", null, (_, _) => Dispatcher.Invoke(ToggleAuto));
            menu.Items.Add("退出", null, (_, _) => Close());
            _tray.ContextMenuStrip = menu;
            _tray.MouseDoubleClick += (_, _) => Dispatcher.Invoke(RestoreFromTray);
        }
        catch { _tray = null; }
    }
    private void RestoreFromTray() { ShowInTaskbar = true; Show(); WindowState = WindowState.Normal; Activate(); Topmost = _pinned; }

    private void OnSoundChanged()
    {
        _soundText.Text = _synth.IsMuted ? "静音" : "声音";
        _soundButton.Content = _soundText.Text;
        _stageStatus.Text = _synth.IsAvailable ? "JINGLE PAWS  /  MERRY DRUMMING" : _synth.Status;
        _stageStatus.Foreground = new SolidColorBrush(_synth.IsAvailable ? Color.FromRgb(71, 101, 86) : Color.FromRgb(141, 65, 55));
    }
    private void ToggleSound()
    {
        if (!_synth.IsAvailable) _synth.Start();
        else _synth.ToggleMute();
        OnSoundChanged(); ShowToast(_synth.IsAvailable ? (_synth.IsMuted ? "静音啦，按 M 重新开声" : "鼓组已开声 ♪") : "音频设备未连接，请检查扬声器后按 M 重试");
    }
    private void TogglePin()
    {
        _pinned = !_pinned; Topmost = _pinned;
        _pinButton.Content = _pinned ? "置顶" : "浮窗"; _pinButton.Background = new SolidColorBrush(_pinned ? Color.FromArgb(231, 249, 246, 235) : Color.FromArgb(231, 240, 224, 190));
        ShowToast(_pinned ? "小猫置顶啦" : "已取消置顶");
    }
    private void UpdateGuide()
    {
        _guideText.Text = _guide ? "键位" : "无字";
        _stageStatus.Text = _synth.IsAvailable ? (_guide ? "JINGLE PAWS  /  MERRY DRUMMING" : "按鼓垫上的字母，或直接点鼓件") : _synth.Status;
        for (var i = 0; i < 8; i++)
        {
            _padKeys[i].Visibility = _guide ? Visibility.Visible : Visibility.Collapsed;
            _padDots[i].Visibility = _guide ? Visibility.Visible : Visibility.Collapsed;
        }
    }
    private void ToggleAuto()
    {
        _auto = !_auto; _held[0] = false; _step = 0; _autoFade = 0; _nextMetro = -1;
        _nextAuto = _clock.Elapsed.TotalSeconds + (_auto ? 0.16 : 0);
        _modeButton.Content = _auto ? "♪ 自动演奏" : "♪ 自由演奏"; _autoButton.Content = _auto ? "❚❚ 暂停一下" : "✦ 自动演奏";
        ShowToast(_auto ? $"正在演奏 · {KitRules.Grooves[_groove]}" : "轮到你啦，按 A 先来一记踩镲");
    }
    private void ToggleHelp()
    {
        var text = "JinglePaws · 铃铛爪鼓组\n\n" + "左手  A 踩镲 · S 军鼓 · D 底鼓 · F 嗵鼓 1\n" +
                   "右手  H 吊镲 · J 嗵鼓 2 · K 落地嗵 · L 叮叮镲\n\n" +
                   "按住鼓件、鼠标点击都可发声。Shift + 按键可重击。\n" +
                   "空格：自动 / 自由演奏    M：静音    K：键位    P：切换鼓谱\n" +
                   "方向键：移动窗口    Esc：返回自由演奏    F1：帮助\n\n" +
                   "拖动小猫可移动，取消「置顶」可让其他窗口盖住它。\n" +
                   (_synth.IsAvailable ? (_synth.SampleVoices > 0
                       ? $"已启用 {_synth.SampleVoices} 个自定义音频（sounds 文件夹），其余为合成鼓声，音频完全离线。"
                       : "八个合成鼓件已就绪，音频完全离线。") : _synth.Status);
        WinForms.MessageBox.Show(text, "JinglePaws · 演奏帮助", WinForms.MessageBoxButtons.OK, WinForms.MessageBoxIcon.Information);
    }

    private void SetHeld(int drum, bool down)
    {
        if (down && !_held[drum]) { _lastHit[drum] = _clock.Elapsed.TotalSeconds; _peak[drum] = 1; }
        _held[drum] = down;
    }
    private void Hit(int drum, double velocity)
    {
        var now = _clock.Elapsed.TotalSeconds;
        _peak[drum] = Math.Max(_peak[drum], 1); _lastHit[drum] = now;
        if (drum == 2) _kick = Math.Max(_kick, 0.55 + velocity * 0.45);
        if (drum <= 1 || drum == 4) _squint = Math.Max(_squint, drum == 1 ? .92 : .65);
        _combo = now - _comboWindow <= .65 ? _combo + 1 : 1; _comboWindow = now;
        _count++;
        _synth.Trigger(drum, velocity);
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.IsRepeat) return;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Control) || e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Alt)) return;
        if (key == Key.Escape) { if (_auto) ToggleAuto(); return; }
        if (key == Key.F1) { ToggleHelp(); e.Handled = true; return; }
        if (key == Key.M) { ToggleSound(); e.Handled = true; return; }
        if (key == Key.K) { _guide = !_guide; UpdateGuide(); e.Handled = true; return; }
        if (key == Key.Space) { ToggleAuto(); e.Handled = true; return; }
        if (key == Key.P) { _groove = (_groove + 1) % 3; _step = 0; ShowToast($"鼓谱 · {KitRules.Grooves[_groove]}"); e.Handled = true; return; }
        if (key == Key.O) { TogglePin(); e.Handled = true; return; }
        var move = key switch { Key.Left => new Vector(-28, 0), Key.Right => new Vector(28, 0), Key.Up => new Vector(0, -28), Key.Down => new Vector(0, 28), _ => new Vector() };
        if (move != new Vector())
        {
            var area = WinForms.Screen.FromHandle(_hwnd).WorkingArea; Left = Math.Clamp(Left + move.X, area.Left, Math.Max(area.Left, area.Right - Width)); Top = Math.Clamp(Top + move.Y, area.Top, Math.Max(area.Top, area.Bottom - Height));
            e.Handled = true; return;
        }
        var drum = KitRules.Index(key.ToString());
        if (drum < 0) return;
        e.Handled = true; if (_auto) { _auto = false; _modeButton.Content = "♪ 自由演奏"; _autoButton.Content = "✦ 自动演奏"; }
        SetHeld(drum, true); Hit(drum, KitRules.Velocity(key.ToString(), e.KeyboardDevice.Modifiers.HasFlag(ModifierKeys.Shift)));
    }
    private void OnKeyUp(object sender, KeyEventArgs e)
    {
        var drum = KitRules.Index(e.Key.ToString()); if (drum >= 0) SetHeld(drum, false);
    }
    private void ShowToast(string text) { _toastText.Text = text; _toastClock.Restart(); }

    private void OnFrame(object? sender, EventArgs e)
    {
        var now = _clock.Elapsed.TotalSeconds; var dt = Math.Min(.05, Math.Max(0, now - _prev)); _prev = now;
        _kick *= Math.Exp(-dt * 7); _squint *= Math.Exp(-dt * 6);
        if (_auto)
        {
            _tempo = Math.Min(96, _tempo + dt * 110); _autoFade = Math.Min(1, _autoFade + dt * 4);
            if (_nextAuto < 0 || now >= _nextAuto)
            {
                if (_nextAuto < 0 || now - _nextAuto > .3) _nextAuto = now;
                for (var d = 0; d < 8; d++)
                    if (KitRules.ShouldAutoPlay(_step, d, _groove))
                    {
                        var velocity = (d == 2 || d == 1 || d == 4) ? .95 : .69;
                        if (d == 1) _peak[d] = Math.Max(_peak[d], 1);
                        if (d == 2) _kick = Math.Max(_kick, .93);
                        if (d == 4) _squint = Math.Max(_squint, .82);
                        _lastHit[d] = now; _count++;
                        _synth.Trigger(d, velocity);
                    }
                _step = (_step + 1) % 16; _nextAuto += KitRules.StepSeconds;
            }
            if (now >= _nextMetro) { _nextMetro = now + KitRules.StepSeconds * 4; _beat = (_beat + 1) % 4; }
        }
        else { _tempo = Math.Max(0, _tempo - dt * 150); _autoFade = Math.Max(0, _autoFade - dt * 3); _beat = -1; _nextMetro = -1; }
        for (var d = 0; d < 8; d++)
        {
            var held = _held[d] || (_auto && KitRules.ShouldAutoPlay(_step, d, _groove) && now - _nextAuto < .105);
            var since = now - _lastHit[d];
            var hit = held ? 1.0 : Math.Max(0, 1 - since / .105);
            _cat.Impacts[d] = hit * _peak[d];
            if (!held && since > .125) _peak[d] = 0;
            _padBorders[d].Background = new SolidColorBrush(Color.FromRgb((byte)(237 - 14 * hit), (byte)(236 - 10 * hit), (byte)(217 - 22 * hit)));
            _padKeys[d].Foreground = new SolidColorBrush(Color.FromRgb(30, 101, 79));
            _padDots[d].Fill = new SolidColorBrush(Color.FromRgb((byte)(211 - 20 * hit), (byte)(167 - 15 * hit), (byte)(82 + 22 * hit)));
            _padBorders[d].RenderTransform = new ScaleTransform(1 - hit * .035, 1 - hit * .055);
        }
        _cat.Squint = _squint; _cat.Beat = _beat; _cat.AutoPlay = _auto; _cat.Groove = _groove;
        _panelMove.X = _tempo * .045 * Math.Sin(now * 63); _panelMove.Y = -_tempo * .09 * Math.Abs(Math.Sin(now * 31.5));
        _countText.Text = _count.ToString("N0");
        _timeText.Text = KitRules.FormatTime(now);
        _tempoText.Text = _auto ? "自动演奏" : "自由演奏";
        _tempoText.Foreground = new SolidColorBrush(_auto ? Color.FromRgb(28, 113, 80) : Color.FromRgb(122, 102, 69));
        _toastBorder.Opacity = _toastClock.IsRunning && _toastClock.Elapsed.TotalSeconds < 2.15 ? Math.Min(1, _toastClock.Elapsed.TotalSeconds * 4) : 0;
        if (_toastBorder.Opacity > 0) _toastBorder.RenderTransform = new TranslateTransform(0, -_toastBorder.Opacity * 4);
        _cat.InvalidateVisual();
    }

    internal void RenderSnapshot(string path)
    {
        UpdateLayout();
        for (var i = 0; i < 8; i++) _cat.Impacts[i] = 0;
        _cat.Squint = 0; _cat.Beat = 1; _cat.AutoPlay = false; _prev = _clock.Elapsed.TotalSeconds;
        OnFrame(this, EventArgs.Empty);
        SaveWindow(path);
    }
    internal void SaveWindow(string path)
    {
        UpdateLayout();
        var dpi = 144.0; var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(ActualWidth * dpi / 96), (int)Math.Ceiling(ActualHeight * dpi / 96), dpi, dpi, PixelFormats.Pbgra32);
        rtb.Render(this);
        var encoder = new System.Windows.Media.Imaging.PngBitmapEncoder(); encoder.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
        var full = System.IO.Path.GetFullPath(path); System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(full)!);
        using var output = System.IO.File.Create(full); encoder.Save(output);
    }
}

public sealed class GuideLabelConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => value is true ? "键位" : "无字";
    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture) => Binding.DoNothing;
}
