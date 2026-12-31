using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace VoiceFlow;

enum Place { Home, Ask, Modes, Files, Insights, Dictionary, Snippets, Style, Notes, Settings, Pro }

/// <summary>The main window: pages on the right, a list of them on the left.</summary>
sealed class MainWindow : Window
{
    readonly Controller c;
    readonly Grid root = new(), stage = new();
    readonly Dictionary<Place, RadioButton> nav = [];
    readonly TextBlock engine = Ui.Text("", 11.5, "Muted");
    readonly ProgressBar bar = new() { Height = 4, Maximum = 1, BorderThickness = new(0) };
    Aurora? aurora;
    public Place Where { get; private set; }
    /// <summary>Set when the app is really closing, instead of hiding in the tray.</summary>
    public bool Quitting { get; set; }
    public event Action? Hidden;

    public MainWindow(Controller c)
    {
        this.c = c;
        Title = "Voice Flow";
        Width = 1080; Height = 760; MinWidth = 860; MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        UseLayoutRounding = true;
        Icon = System.Windows.Media.Imaging.BitmapFrame.Create(new Uri("pack://application:,,,/Assets/icon.ico"));
        this.Res(BackgroundProperty, "Back").Res(FontFamilyProperty, "Body");
        WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 44, ResizeBorderThickness = new(6), GlassFrameThickness = new(0, 0, 0, 1), CornerRadius = new(0), UseAeroCaptionButtons = false });
        // A maximised window with its own title bar hangs a few pixels over the edges.
        StateChanged += (_, _) => root.Margin = new(WindowState == WindowState.Maximized ? 7 : 0);
        Content = root;
        bar.Res(ForegroundProperty, "Accent").Res(BackgroundProperty, "Track");
        c.EngineChanged += Engine;
        SourceInitialized += (_, _) => Theme.TitleBar(this);
        Build(Place.Home);
    }

    /// <summary>Makes everything again, for example after the colours changed.</summary>
    public void Build(Place place)
    {
        root.Children.Clear();
        foreach (var e in new FrameworkElement[] { engine, bar }) { (e.Parent as Panel)?.Children.Remove(e); e.Margin = new(0, e == bar ? 6 : 0, 0, 0); }
        nav.Clear();
        root.ColumnDefinitions.Clear();
        root.ColumnDefinitions.Add(new() { Width = new(224) });
        root.ColumnDefinitions.Add(new());
        aurora = new Aurora(c.Settings);
        Grid.SetColumnSpan(aurora, 2);
        root.Children.Add(aurora);

        var logo = Ui.Across(10, new Bars(5, idle: true) { Width = 24, Height = 20, Tint = Theme.Tint(c.Settings.Accent, Theme.Dark) }, Ui.Title("Voice Flow", 18));
        logo.Margin = new(12, 6, 0, 22);
        var list = Ui.Down(2, logo, Item(Place.Home, Icons.Home, "Home"), Item(Place.Ask, Icons.Ask, "Ask"), Item(Place.Dictionary, Icons.Dictionary, "Dictionary"), Item(Place.Snippets, Icons.Quote, "Snippets"),
            Item(Place.Style, Icons.Style, "Style"), Item(Place.Notes, Icons.Notes, "Notes"),
            Ui.Text("PRO", 10.5, "Muted", true).With(t => t.Margin = new(12, 16, 0, 4)), Item(Place.Modes, Icons.Wand, "Modes"), Item(Place.Files, Icons.File, "Files"), Item(Place.Insights, Icons.Chart, "Insights"));
        var foot = Ui.Down(2, Ui.Down(0, engine, bar).With(p => p.Margin = new(12, 0, 12, 12)), c.Settings.Pro ? null : Item(Place.Pro, Icons.Star, "Voice Flow Pro"), Item(Place.Settings, Icons.Settings, "Settings"));
        var side = new DockPanel { Margin = new(14, 20, 14, 14), LastChildFill = false };
        DockPanel.SetDock(list, Dock.Top);
        DockPanel.SetDock(foot, Dock.Bottom);
        side.Children.Add(foot);
        side.Children.Add(list);
        root.Children.Add(side);
        Grid.SetColumn(stage, 1);
        root.Children.Add(stage);

        var buttons = Ui.Across(2, Ui.IconButton(Icons.Minimise, "Minimise", () => WindowState = WindowState.Minimized), Ui.IconButton(Icons.Maximise, "Maximise", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized), Ui.IconButton(Icons.CloseWindow, "Close", Close));
        foreach (Button b in buttons.Children) { b.FontSize = 10; b.Width = 36; WindowChrome.SetIsHitTestVisibleInChrome(b, true); }
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        buttons.VerticalAlignment = VerticalAlignment.Top;
        buttons.Margin = new(0, 8, 8, 0);
        Grid.SetColumn(buttons, 1);
        Panel.SetZIndex(buttons, 10);         // stays clickable over the welcome screen
        root.Children.Add(buttons);
        Engine();
        Go(place);
        if (!c.Settings.Welcomed) ShowWelcome();
    }

    RadioButton Item(Place p, string icon, string name)
    {
        var glyph = Ui.Icon(icon, 15).With(t => t.Width = 20);
        var b = new RadioButton { GroupName = "nav", Content = Ui.Across(11, glyph, new TextBlock { Text = name, VerticalAlignment = VerticalAlignment.Center }) }.Res(StyleProperty, "Nav");
        System.Windows.Automation.AutomationProperties.SetName(b, name);
        b.Checked += (_, _) => { glyph.Res(TextBlock.ForegroundProperty, "Accent"); if (Where != p) Go(p); };
        b.Unchecked += (_, _) => glyph.Res(TextBlock.ForegroundProperty, "Muted");
        return nav[p] = b;
    }

    void Engine()
    {
        bar.Visibility = c.EngineState is Controller.Engine.Downloading ? Visibility.Visible : Visibility.Collapsed;
        bar.Value = c.EngineProgress;
        engine.Text = c.EngineState switch
        {
            Controller.Engine.Downloading => $"Downloading speech model, {c.EngineProgress:P0}",
            Controller.Engine.Loading => "Loading speech model",
            Controller.Engine.Failed => "Speech model problem. See Home",
            _ => c.EngineNote,
        };
    }

    public void Go(Place p)
    {
        Where = p;
        if (nav.TryGetValue(p, out var b)) b.IsChecked = true;
        else foreach (var other in nav.Values) other.IsChecked = false;
        FrameworkElement page = p switch
        {
            Place.Home => new HomePage(c, this), Place.Ask => new AskPage(c, this), Place.Dictionary => new DictionaryPage(c), Place.Snippets => new SnippetsPage(c), Place.Style => new StylePage(c), Place.Notes => new NotesPage(c),
            Place.Settings => new SettingsPage(c, this), Place.Pro => new ProPage(c, this),
            _ when !c.Settings.Pro => new ProPage(c, this),
            Place.Modes => new ModesPage(c, this), Place.Files => new FilesPage(c), _ => new InsightsPage(c),
        };
        stage.Children.Clear();
        stage.Children.Add(page);
        Ui.Appear(page, 0, 12);
    }

    void ShowWelcome()
    {
        Welcome w = null!;
        w = new Welcome(c, () =>
        {
            root.Children.Remove(w);
            Build(Place.Home);
        });
        Grid.SetColumnSpan(w, 2);
        root.Children.Add(w);
    }

    /// <summary>Opens the window from the tray, the bar or a second start.</summary>
    public void Bring(Place? p = null)
    {
        if (p is { } place && Where != place) Go(place);
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!Quitting) { e.Cancel = true; Hide(); Hidden?.Invoke(); }
        base.OnClosing(e);
    }
}

/// <summary>A page that scrolls, with a big title.</summary>
abstract class Page : ScrollViewer
{
    readonly StackPanel body = new() { Margin = new(44, 14, 44, 44), MaxWidth = 780 };
    int count;

    protected Page(string title, string subtitle)
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Content = body;
        Margin = new(0, 44, 0, 0);          // below the window buttons
        Focusable = false;
        body.Children.Add(Ui.Title(title));
        body.Children.Add(Ui.Text(subtitle, 14.5, "Muted").With(t => t.Margin = new(0, 8, 0, 8)));
    }

    protected T Add<T>(T e, double gap = 16) where T : FrameworkElement
    {
        e.Margin = new(0, gap, 0, 0);
        body.Children.Add(e);
        Ui.Appear(e, Math.Min(.4, ++count * .05));
        return e;
    }

    protected void Heading(string s) => Add(Ui.Text(s, 13, "Muted", true), 26);

    /// <summary>Runs now and whenever something saved changes, while the page is open.</summary>
    protected void Watch(Store store, Action refresh)
    {
        Loaded += (_, _) => { store.Changed -= refresh; store.Changed += refresh; };
        Unloaded += (_, _) => store.Changed -= refresh;
        refresh();
    }
}
