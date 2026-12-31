using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace VoiceFlow;

/// <summary>Icon characters from Windows' own icon font.</summary>
static class Icons
{
    public const string Home = "\uE80F", Ask = "\uE8BD", Dictionary = "\uE82D", Snippets = "\uE8C8", Style = "\uE8D2", Notes = "\uE70B", Settings = "\uE713",
        Copy = "\uE8C8", Delete = "\uE74D", Edit = "\uE70F", Search = "\uE721", Mic = "\uE720", Close = "\uE711", Check = "\uE73E", Stop = "\uE71A", Sound = "\uE767",
        Add = "\uE710", Paste = "\uE77F", Quote = "\uE90A", Download = "\uE896", Warning = "\uE7BA", People = "\uE716", Work = "\uE821", Mail = "\uE715", Apps = "\uE71D",
        Link = "\uE71B", Keyboard = "\uE765", Star = "\uE735", Chart = "\uE9D9", File = "\uE8E5", Wand = "\uE771", Back = "\uE72B", Minimise = "\uE921", Maximise = "\uE922", Restore = "\uE923", CloseWindow = "\uE8BB", Up = "\uE74A";
}

/// <summary>Small helpers that build the interface.</summary>
static class Ui
{
    public static bool Motion => SystemParameters.ClientAreaAnimation && !Shots.Active;

    public static T Res<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement { e.SetResourceReference(p, key); return e; }
    public static T With<T>(this T e, Action<T> change) { change(e); return e; }

    public static TextBlock Text(string s, double size = 13.5, string ink = "Ink", bool bold = false) =>
        new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal, LineHeight = size * 1.45, LineStackingStrategy = LineStackingStrategy.BlockLineHeight }.Res(TextBlock.ForegroundProperty, ink);

    public static TextBlock Title(string s, double size = 34) =>
        new TextBlock { Text = s, FontSize = size, TextWrapping = TextWrapping.Wrap, LineHeight = size * 1.12, LineStackingStrategy = LineStackingStrategy.BlockLineHeight }
            .Res(TextBlock.ForegroundProperty, "Ink").Res(TextBlock.FontFamilyProperty, "Display");

    /// <summary>A symbol in the accent colour. Windows apps like this one can't draw emoji in full colour.</summary>
    public static TextBlock Emoji(string s, double size) =>
        new TextBlock { Text = s, FontSize = size, FontFamily = new("Segoe UI Emoji"), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center }.Res(TextBlock.ForegroundProperty, "Accent");

    /// <summary>The same, on a soft tile.</summary>
    public static Border Badge(string s, double size = 20) =>
        new Border { Width = size * 2, Height = size * 2, CornerRadius = new(size * .65), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Child = Emoji(s, size) }.Res(Border.BackgroundProperty, "Fill");

    public static TextBlock Icon(string glyph, double size = 16, string ink = "Muted") =>
        new TextBlock { Text = glyph, FontSize = size, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center }.Res(TextBlock.ForegroundProperty, ink).Res(TextBlock.FontFamilyProperty, "Icons");

    /// <summary>Text that can be selected and copied.</summary>
    public static TextBox Selectable(string s, double size = 13.5, string ink = "Ink") =>
        new TextBox { Text = s, FontSize = size }.Res(FrameworkElement.StyleProperty, "Plain").Res(Control.ForegroundProperty, ink);

    static T Fill<T>(T panel, bool across, double gap, IEnumerable<UIElement?> children) where T : Panel
    {
        foreach (var c in children)
        {
            if (c == null) continue;
            if (panel.Children.Count > 0 && c is FrameworkElement f) f.Margin = new(f.Margin.Left + (across ? gap : 0), f.Margin.Top + (across ? 0 : gap), f.Margin.Right, f.Margin.Bottom);
            panel.Children.Add(c);
        }
        return panel;
    }
    public static StackPanel Down(double gap, params IEnumerable<UIElement?> children) => Fill(new StackPanel(), false, gap, children);
    public static StackPanel Across(double gap, params IEnumerable<UIElement?> children) => Fill(new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }, true, gap, children);

    /// <summary>The first child fills the space and the rest sit at the right.</summary>
    public static Grid Split(UIElement main, params UIElement?[] right)
    {
        var g = new Grid { ColumnDefinitions = { new() } };
        g.Children.Add(main);
        foreach (var r in right)
        {
            if (r == null) continue;
            g.ColumnDefinitions.Add(new() { Width = GridLength.Auto });
            if (r is FrameworkElement f) { f.VerticalAlignment = VerticalAlignment.Center; f.Margin = new(f.Margin.Left + 8, 0, 0, 0); }
            Grid.SetColumn(r, g.ColumnDefinitions.Count - 1);
            g.Children.Add(r);
        }
        return g;
    }

    /// <summary>Equal columns that share the width.</summary>
    public static Grid Columns(double gap, params UIElement[] cells)
    {
        var g = new Grid();
        for (int i = 0; i < cells.Length; i++)
        {
            g.ColumnDefinitions.Add(new());
            if (cells[i] is FrameworkElement f) f.Margin = new(i == 0 ? 0 : gap / 2, 0, i == cells.Length - 1 ? 0 : gap / 2, 0);
            Grid.SetColumn(cells[i], i);
            g.Children.Add(cells[i]);
        }
        return g;
    }

    public static Border Card(UIElement child, double pad = 20) =>
        new Border { Child = child, Padding = new(pad), CornerRadius = new(20), BorderThickness = new(1) }.Res(Border.BackgroundProperty, "Card").Res(Border.BorderBrushProperty, "Line");

    public static Border Line() => new Border { Height = 1 }.Res(Border.BackgroundProperty, "Line");

    public static Button Button(string text, Action click, string style = "Soft")
    {
        var b = new Button { Content = text }.Res(FrameworkElement.StyleProperty, style);
        b.Click += (_, _) => click();
        return b;
    }

    public static Button IconButton(string glyph, string name, Action click)
    {
        var b = new Button { Content = glyph, ToolTip = name }.Res(FrameworkElement.StyleProperty, "IconButton");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Click += (_, _) => click();
        return b;
    }

    /// <summary>Copies, then shows a tick for a moment.</summary>
    public static Button CopyButton(Func<string> text)
    {
        Button b = null!;
        b = IconButton(Icons.Copy, "Copy", async () =>
        {
            if (!Inserter.Copy(text())) return;
            b.Content = Icons.Check;
            await Task.Delay(1200);
            b.Content = Icons.Copy;
        });
        return b;
    }

    public static CheckBox Toggle(string name, bool on, Action<bool> change)
    {
        var t = new CheckBox { IsChecked = on }.Res(FrameworkElement.StyleProperty, "Toggle");
        System.Windows.Automation.AutomationProperties.SetName(t, name);
        t.Click += (_, _) => change(t.IsChecked == true);
        return t;
    }

    public sealed record Item<T>(string Label, T Value) { public override string ToString() => Label; }

    public static ComboBox Menu<T>(string name, IEnumerable<(string, T)> items, T current, Action<T> change)
    {
        var all = items.Select(i => new Item<T>(i.Item1, i.Item2)).ToList();
        var m = new ComboBox { ItemsSource = all, SelectedItem = all.FirstOrDefault(i => Equals(i.Value, current)) ?? all.FirstOrDefault() };
        System.Windows.Automation.AutomationProperties.SetName(m, name);
        m.SelectionChanged += (_, _) => { if (m.SelectedItem is Item<T> i) change(i.Value); };
        // Scrolling the page shouldn't change a setting on the way past.
        m.PreviewMouseWheel += (_, e) =>
        {
            if (m.IsDropDownOpen) return;
            e.Handled = true;
            (m.Parent as UIElement)?.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
        };
        return m;
    }

    public static Border Choices<T>(string name, IEnumerable<(string, T)> items, T current, Action<T> change)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var group = Guid.NewGuid().ToString();
        foreach (var (label, value) in items)
        {
            var b = new RadioButton { Content = label, GroupName = group, IsChecked = Equals(value, current) }.Res(FrameworkElement.StyleProperty, "Choice");
            System.Windows.Automation.AutomationProperties.SetName(b, $"{name}: {label}");
            b.Click += (_, _) => change(value);
            row.Children.Add(b);
        }
        return new Border { Child = row, CornerRadius = new(16), Padding = new(3), HorizontalAlignment = HorizontalAlignment.Left }.Res(Border.BackgroundProperty, "Fill");
    }

    public static TextBox Field(string hint, string text = "") => new() { Tag = hint, Text = text };

    /// <summary>A setting: what it is on the left, how to change it on the right.</summary>
    public static Grid Row(string title, string? note, params UIElement?[] control) =>
        Split(Down(1, Text(title, 13.5, bold: true), note == null ? null : Text(note, 12.5, "Muted")).With(p => p.VerticalAlignment = VerticalAlignment.Center), control);

    public static Border KeyCap(string s) =>
        new Border { Child = Text(s, 12, bold: true).With(t => t.TextWrapping = TextWrapping.NoWrap), CornerRadius = new(8), Padding = new(9, 3, 9, 3), BorderThickness = new(1, 1, 1, 2) }.Res(Border.BackgroundProperty, "Input").Res(Border.BorderBrushProperty, "Track");

    public static FrameworkElement Empty(string emoji, string title, string text) =>
        Card(Down(6, Emoji(emoji, 34), Title(title, 19).With(t => t.HorizontalAlignment = HorizontalAlignment.Center),
            Text(text, 13, "Muted").With(t => { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 420; })), 34);

    public static TextBlock LinkTo(string label, string url)
    {
        var link = new Hyperlink(new Run(label)) { TextDecorations = null };
        link.SetResourceReference(TextElement.ForegroundProperty, "Accent");
        link.Click += (_, _) => Open(url);
        return new TextBlock(link) { FontSize = 12.5, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = url };
    }

    public static void Open(string url)
    {
        // Links can come from an AI's answer, so only ever open web pages.
        if (Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme is "https" or "http") System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u!.AbsoluteUri) { UseShellExecute = true });
    }

    // Motion

    static readonly IEasingFunction Out = new CubicEase { EasingMode = EasingMode.EaseOut };
    public static readonly IEasingFunction Spring = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = .35 };

    public static void Animate(this DependencyObject o, DependencyProperty p, double to, double seconds = .3, double delay = 0, IEasingFunction? ease = null, double? from = null)
    {
        if (o is not IAnimatable a) return;
        if (!Motion) { a.BeginAnimation(p, null); o.SetValue(p, to); return; }
        a.BeginAnimation(p, new DoubleAnimation { From = from, To = to, Duration = TimeSpan.FromSeconds(seconds), BeginTime = TimeSpan.FromSeconds(delay), EasingFunction = ease ?? Out });
    }

    /// <summary>Slides up and fades in.</summary>
    public static void Appear(FrameworkElement e, double delay = 0, double distance = 16)
    {
        if (!Motion) return;
        var move = new TranslateTransform(0, distance);
        e.RenderTransform = move;
        e.Opacity = 0;
        e.Animate(UIElement.OpacityProperty, 1, .45, delay);
        move.Animate(TranslateTransform.YProperty, 0, .55, delay);
    }

    /// <summary>Counts up to the number.</summary>
    public static void CountUp(TextBlock t, double to, Func<double, string> show)
    {
        t.Text = show(to);
        if (!Motion || to <= 0) return;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        void Tick(object? s, EventArgs e)
        {
            double x = Math.Min(1, clock.Elapsed.TotalSeconds / .9);
            t.Text = show(to * (1 - Math.Pow(1 - x, 4)));
            if (x >= 1) CompositionTarget.Rendering -= Tick;
        }
        CompositionTarget.Rendering += Tick;
    }
}

/// <summary>Soft drifting colours behind a page.</summary>
sealed class Aurora : Grid
{
    readonly Settings settings;
    public Aurora(Settings s, double strength = 1)
    {
        settings = s;
        IsHitTestVisible = false;
        ClipToBounds = true;
        var colours = Theme.Glow(settings.Accent);
        (double X, double Y, double Size)[] places = [(-.12, -.42, 1.0), (.45, -.55, 1.05), (.75, -.2, .8)];
        for (int i = 0; i < 3; i++)
        {
            var c = colours[i];
            var place = places[i];
            var blob = new System.Windows.Shapes.Ellipse
            {
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Opacity = (Theme.Dark ? .26 : .6) * strength,
                Fill = new RadialGradientBrush([new(c, 0), new(Color.FromArgb(120, c.R, c.G, c.B), .45), new(Color.FromArgb(0, c.R, c.G, c.B), 1)]),
            };
            var move = new TranslateTransform();
            blob.RenderTransform = move;
            Children.Add(blob);
            SizeChanged += (_, e) =>
            {
                double size = Math.Max(500, e.NewSize.Width) * place.Size;
                blob.Width = size; blob.Height = size * .8;
                blob.Margin = new(e.NewSize.Width * place.X, size * place.Y * .8, -size, -size);
            };
            if (!Ui.Motion) continue;
            foreach (var (p, far, seconds) in new[] { (TranslateTransform.XProperty, 70.0, 11.0 + i * 3), (TranslateTransform.YProperty, 38.0, 8.0 + i * 2) })
            {
                var a = new DoubleAnimation(-far, far, TimeSpan.FromSeconds(seconds)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut } };
                Timeline.SetDesiredFrameRate(a, 24);        // slow movement doesn't need more
                move.BeginAnimation(p, a);
            }
        }
    }
}

/// <summary>The dancing bars that show it's listening.</summary>
sealed class Bars : FrameworkElement
{
    readonly double[] shown, target;
    readonly bool idle;
    double clock;
    public BarLook Look { get; set; }
    public Color Tint { get; set; } = Color.FromRgb(61, 209, 194);
    public Color[] Blend { get; set; } = [];

    /// <summary>idle makes it move gently by itself, for decoration.</summary>
    public Bars(int count = 24, bool idle = false)
    {
        shown = new double[count];
        target = new double[count];
        this.idle = idle;
        if (idle) for (int i = 0; i < count; i++) shown[i] = target[i] = .25 + .6 * Math.Abs(Math.Sin(i * .7) * Math.Cos(i * .23));
        Loaded += (_, _) => { if (Ui.Motion) CompositionTarget.Rendering += Tick; };
        Unloaded += (_, _) => CompositionTarget.Rendering -= Tick;
    }

    public void Push(double level)
    {
        Array.Copy(target, 1, target, 0, target.Length - 1);
        target[^1] = Math.Min(1, Math.Sqrt(level) * 1.25);      // quiet speech should still show
        if (!Ui.Motion) { target.CopyTo(shown, 0); InvalidateVisual(); }
    }
    public void Clear() { Array.Clear(target); Array.Clear(shown); InvalidateVisual(); }

    void Tick(object? s, EventArgs e)
    {
        if (!IsVisible) return;
        clock += 1 / 60.0;
        for (int i = 0; i < shown.Length; i++)
        {
            if (idle) target[i] = .12 + .85 * Math.Pow(Math.Sin(clock * 1.7 + i * .42) * .5 + .5, 2) * (.55 + .45 * Math.Sin(clock * .8 + i * .19));
            shown[i] += (target[i] - shown[i]) * .28;
        }
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext d)
    {
        double step = ActualWidth / shown.Length, w = Math.Max(1.5, step * (Look == BarLook.Mono ? .34 : .52));
        for (int i = 0; i < shown.Length; i++)
        {
            double h = Math.Max(w, shown[i] * ActualHeight), x = i * step + (step - w) / 2, y = (ActualHeight - h) / 2;
            double at = i / (double)Math.Max(1, shown.Length - 1);
            var c = Look switch { BarLook.Mono => Colors.White, BarLook.Aurora when Blend.Length > 2 => at < .5 ? Mix(Blend[0], Blend[1], at * 2) : Mix(Blend[1], Blend[2], at * 2 - 1), _ => Tint };
            if (Look == BarLook.Neon) d.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, c.R, c.G, c.B)), null, new(x - w * .6, y - w * .6, w * 2.2, h + w * 1.2), w, w);
            d.DrawRoundedRectangle(new SolidColorBrush(c), null, new(x, y, w, h), w / 2, w / 2);
        }
    }

    static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
}
