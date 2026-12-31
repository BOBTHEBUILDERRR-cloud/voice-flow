using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace VoiceFlow;

/// <summary>A window that floats over every app without ever taking the keyboard.</summary>
abstract class Floating : Window
{
    protected Floating()
    {
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        ResizeMode = ResizeMode.NoResize;
        UseLayoutRounding = true;
        this.Res(FontFamilyProperty, "Body");
        SourceInitialized += (_, _) =>
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x80 | (TakesKeys ? 0 : 0x08000000));      // tool window, and never active
        };
    }
    protected virtual bool TakesKeys => false;

    /// <summary>Centres it at the edge of the screen the mouse is on. gap is from that edge.</summary>
    protected void Place(bool top, double gap)
    {
        var h = new WindowInteropHelper(this).Handle;
        if (h == 0 || !GetCursorPos(out var p)) return;
        var screen = MonitorFromPoint(p, 2);
        var info = new Info { Size = Marshal.SizeOf<Info>() };
        if (!GetMonitorInfo(screen, ref info)) return;
        double scale = GetDpiForMonitor(screen, 0, out uint dpi, out _) == 0 ? dpi / 96.0 : 1;
        int w = (int)(Width * scale), tall = (int)(Height * scale);
        int x = (info.Work.Left + info.Work.Right - w) / 2, y = top ? info.Work.Top + (int)(gap * scale) : info.Work.Bottom - tall - (int)(gap * scale);
        SetWindowPos(h, -1, x, y, 0, 0, 0x0001 | 0x0010);        // keep the size, don't activate
    }

    [StructLayout(LayoutKind.Sequential)] struct Point2 { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Box { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)] struct Info { public int Size; public Box Monitor, Work; public int Flags; }
    [DllImport("user32.dll")] static extern bool GetCursorPos(out Point2 p);
    [DllImport("user32.dll")] static extern nint MonitorFromPoint(Point2 p, int flags);
    [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")] static extern bool GetMonitorInfo(nint monitor, ref Info info);
    [DllImport("shcore.dll")] static extern int GetDpiForMonitor(nint monitor, int type, out uint x, out uint y);
    [DllImport("user32.dll")] static extern bool SetWindowPos(nint window, nint after, int x, int y, int w, int h, int flags);
    [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(nint window, int index);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] static extern int SetWindowLong(nint window, int index, int value);
}

/// <summary>The little bar that shows what Voice Flow is doing.</summary>
sealed class Pill : Floating
{
    static readonly Color Teal = Color.FromRgb(61, 209, 194), Amber = Color.FromRgb(255, 181, 84), Blue = Color.FromRgb(140, 194, 255);

    readonly Controller c;
    readonly Action openChat;
    readonly Bars bars = new() { Width = 132, Height = 24 };
    readonly DropShadowEffect glow = new() { ShadowDepth = 0, BlurRadius = 18, Opacity = .35, Color = Colors.Black };
    readonly Border shell;
    readonly Grid host = new() { ClipToBounds = true };
    string shown = "";
    bool over;

    public Pill(Controller c, Action openChat)
    {
        this.c = c;
        this.openChat = openChat;
        Title = "Voice Flow bar";
        Width = 470;
        Height = 170;
        shell = new Border
        {
            Child = host, CornerRadius = new(20), BorderThickness = new(1), Background = new SolidColorBrush(Color.FromArgb(240, 19, 18, 24)), BorderBrush = new SolidColorBrush(Color.FromArgb(46, 255, 255, 255)),
            HorizontalAlignment = HorizontalAlignment.Center, Width = 46, Height = 10, Effect = glow,
        };
        Content = shell;
        shell.MouseEnter += (_, _) => { over = true; Refresh(); };
        shell.MouseLeave += (_, _) => { over = false; Refresh(); };
        shell.MouseLeftButtonUp += (_, _) => { if (shown is "rest" or "hint") c.StartHandsFree(); };
        c.Changed += Refresh;
        c.Assistant.Changed += Refresh;
        c.Store.Changed += Refresh;
        c.Level += level =>
        {
            bars.Push(level);
            if (Ui.Motion) glow.Animate(DropShadowEffect.OpacityProperty, .3 + Math.Min(.7, level * 2), .1);
        };
        var follow = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
        follow.Tick += (_, _) => PlaceNow();
        SourceInitialized += (_, _) => { PlaceNow(); follow.Start(); };
        Closed += (_, _) => follow.Stop();
        Refresh();
    }

    bool Top_ => c.Settings.BarPlace == BarPlace.Top;
    void PlaceNow() => Place(Top_, 0);

    static TextBlock White(string s, double size = 12.5) => new() { Text = s, FontSize = size, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };

    static Border Round(string glyph, string name, Color fill, Brush ink, Action click)
    {
        var b = new Border { Width = 26, Height = 26, CornerRadius = new(13), Background = new SolidColorBrush(fill), Cursor = System.Windows.Input.Cursors.Hand, ToolTip = name, Child = Ui.Icon(glyph, 11).With(t => t.Foreground = ink) };
        b.MouseLeftButtonUp += (_, e) => { e.Handled = true; click(); };
        return b;
    }

    static FrameworkElement Dots(Color tint)
    {
        var row = Ui.Across(5);
        for (int i = 0; i < 3; i++)
        {
            var dot = new System.Windows.Shapes.Ellipse { Width = 6, Height = 6, Fill = new SolidColorBrush(tint), Margin = new(i == 0 ? 0 : 5, 0, 0, 0) };
            if (Ui.Motion) dot.BeginAnimation(OpacityProperty, new DoubleAnimation(.25, 1, TimeSpan.FromSeconds(.45)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(i * .15) });
            row.Children.Add(dot);
        }
        return row;
    }

    public void Refresh()
    {
        var a = c.Assistant;
        var tint = c.Mode switch { Mode.Edit => Amber, Mode.Ask => Blue, _ => c.Settings.Accent == Accent.Teal ? Teal : Theme.Tint(c.Settings.Accent, true) };
        bool preview = c.Settings.LivePreview && c.Live != "";
        string state = c.Now switch
        {
            Controller.Phase.Listening => $"listen{c.Mode}{c.Locked}{preview}",
            Controller.Phase.Thinking => "think",
            Controller.Phase.Message => "message" + c.Message,
            Controller.Phase.Done => "done",
            _ => a.Aloud || a.Speaker.Speaking ? $"talk{a.Speaker.Speaking}{a.Searching}" : !c.Settings.ShowIdlePill ? "off" : over ? "hint" : "rest",
        };
        shell.VerticalAlignment = Top_ ? VerticalAlignment.Top : VerticalAlignment.Bottom;
        shell.Margin = new(0, 14, 0, 14);
        if (state == shown && live != null) live.Text = Tail(c.Live);
        if (state == shown) return;
        if (state.StartsWith("listen") && !shown.StartsWith("listen")) { bars.Clear(); over = false; }
        shown = state;
        live = null;
        var none = Color.FromArgb(44, 255, 255, 255);
        FrameworkElement? inside = null;
        if (state.StartsWith("listen"))
        {
            (bars.Parent as Panel)?.Children.Remove(bars);
            bars.Look = c.Settings.Pro ? c.Settings.BarLook : BarLook.Classic;
            bars.Tint = tint;
            bars.Blend = Theme.Glow(c.Settings.Accent);
            var row = Ui.Across(11,
                c.Locked ? Round(Icons.Close, "Cancel", none, Brushes.White, c.CancelByClick) : null,
                c.Mode != Mode.Dictate ? White(c.Mode == Mode.Ask ? "Ask" : "Edit", 12).With(t => t.Foreground = new SolidColorBrush(tint))
                    : c.Store.ActiveMode is { } m ? White(m.Emoji + " " + m.Name, 12) : null,
                bars,
                c.Locked ? Round(Icons.Check, "Finish", tint, Brushes.Black, c.FinishByClick) : null);
            row.HorizontalAlignment = HorizontalAlignment.Center;
            row.Margin = new(c.Locked ? 9 : 18, 7, c.Locked ? 9 : 18, 7);
            if (preview)
            {
                live = White(Tail(c.Live), 13).With(t => { t.FontWeight = FontWeights.Normal; t.Width = 350; t.Margin = new(18, 11, 18, 0); });
                inside = Ui.Down(0, live, row);
            }
            else inside = row;
        }
        else if (state == "think") inside = Ui.Across(11, Dots(tint), White(c.Mode == Mode.Dictate ? "Tidying up" : "Working on it")).With(p => p.Margin = new(18, 10, 18, 10));
        else if (state == "done") inside = Round(Icons.Check, "Done", tint, Brushes.Black, () => { }).With(b => b.Margin = new(7));
        else if (state.StartsWith("message")) inside = White(c.Message).With(t => { t.MaxWidth = 340; t.Margin = new(18, 11, 18, 11); });
        else if (state.StartsWith("talk"))
            inside = Ui.Across(11, Round(Icons.Stop, "Stop", none, Brushes.White, a.Stop),
                a.Speaker.Speaking ? new Bars(9, idle: true) { Width = 44, Height = 20, Tint = Blue } : Dots(Blue),
                White(a.Speaker.Speaking ? "Talking" : a.Searching ? "Searching the web" : "Thinking"), Round(Icons.Ask, "Show the chat", none, Brushes.White, openChat)).With(p => p.Margin = new(8, 6, 8, 6));
        else if (state == "hint") inside = Ui.Across(8, Ui.Icon(Icons.Mic, 13).With(t => t.Foreground = Brushes.White), White($"Click, or hold {c.Keys}", 12)).With(p => p.Margin = new(15, 7, 15, 7));

        glow.Color = state.StartsWith("listen") || state == "done" || state.StartsWith("talk") ? tint : Colors.Black;
        glow.Animate(DropShadowEffect.OpacityProperty, state == "rest" ? .25 : .5, .2);
        shell.Cursor = state is "rest" or "hint" ? System.Windows.Input.Cursors.Hand : null;
        shell.Animate(OpacityProperty, state == "off" ? 0 : 1, .15);
        shell.IsHitTestVisible = state != "off";
        host.Children.Clear();
        double w = 46, h = 10;
        if (inside != null)
        {
            inside.HorizontalAlignment = HorizontalAlignment.Center;
            inside.VerticalAlignment = VerticalAlignment.Center;
            inside.Measure(new(420, 140));
            (w, h) = (inside.DesiredSize.Width + 2, inside.DesiredSize.Height + 2);
            host.Children.Add(inside);
            if (Ui.Motion) inside.Animate(OpacityProperty, 1, .2, .04, from: 0);
        }
        shell.CornerRadius = new(Math.Min(20, h / 2));
        shell.Animate(WidthProperty, w, .32, ease: Ui.Spring);
        shell.Animate(HeightProperty, h, .32, ease: Ui.Spring);
    }

    TextBlock? live;
    static string Tail(string s) => s.Length <= 92 ? s : "…" + s[(s.IndexOf(' ', s.Length - 92) is var i and > 0 ? i + 1 : s.Length - 92)..];
}

/// <summary>The card that floats over other apps with an answer.</summary>
sealed class AnswerWindow : Floating
{
    readonly Controller c;
    protected override bool TakesKeys => true;

    public AnswerWindow(Controller c)
    {
        this.c = c;
        Title = "Voice Flow answer";
        Width = 500;
        Height = 440;
        var a = c.Assistant;
        var speak = Ui.IconButton(Icons.Sound, "Read aloud", a.ToggleSpeaking);
        a.Changed += () => speak.Content = a.Speaker.Speaking ? Icons.Stop : Icons.Sound;
        var top = Ui.Split(Ui.Across(9, new Bars(5, idle: true) { Width = 20, Height = 15, Tint = Theme.Tint(c.Settings.Accent, Theme.Dark) }, Ui.Text("Ask", 13, bold: true)),
            speak, Ui.CopyButton(() => a.Turns.LastOrDefault()?.Answer ?? ""),
            Ui.IconButton(Icons.Paste, "Paste the answer where you were typing", () => { if (!a.Busy && a.Turns.LastOrDefault() is { Failed: false, Answer: not "" } t) { Hide(); c.PasteAgain(t.Answer); } }),
            Ui.IconButton(Icons.Close, "Close", Leave));
        var grid = new Grid { RowDefinitions = { new() { Height = GridLength.Auto }, new(), new() { Height = GridLength.Auto } } };
        var talk = new Conversation(a) { Margin = new(0, 10, 0, 12) };
        var ask = new AskBox(a, "Ask a follow-up");
        Grid.SetRow(talk, 1);
        Grid.SetRow(ask, 2);
        grid.Children.Add(top); grid.Children.Add(talk); grid.Children.Add(ask);
        Content = new Border { Margin = new(22), CornerRadius = new(24), BorderThickness = new(1), Padding = new(18), Child = grid, Effect = new DropShadowEffect { BlurRadius = 22, ShadowDepth = 4, Opacity = .25 } }
            .Res(Border.BackgroundProperty, "Solid").Res(Border.BorderBrushProperty, "Line");
        top.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
        PreviewKeyDown += (_, e) => { if (e.Key == System.Windows.Input.Key.Escape) Leave(); };
        Closing += (_, e) => { if (Application.Current.MainWindow is { IsLoaded: true }) { e.Cancel = true; Leave(); } };
    }

    void Leave() { c.Assistant.Stop(); Hide(); }

    public void Pop()
    {
        if (IsVisible) return;
        Show();
        Place(c.Settings.BarPlace == BarPlace.Top, 70);
        Ui.Appear((FrameworkElement)Content, 0, 24);
    }
}
