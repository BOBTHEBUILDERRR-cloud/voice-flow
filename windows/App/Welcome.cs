using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace VoiceFlow;

/// <summary>The first thing someone sees: a few friendly steps to set things up.</summary>
sealed class Welcome : Grid
{
    readonly Controller c;
    readonly Action done;
    readonly Grid stage = new();
    readonly StackPanel dots = new() { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new(0, 0, 0, 34), VerticalAlignment = VerticalAlignment.Bottom };
    string name = "";
    const int Steps = 5;

    public Welcome(Controller c, Action done, int start = 0)
    {
        (this.c, this.done) = (c, done);
        this.Res(BackgroundProperty, "Back");
        Children.Add(new Aurora(c.Settings, 1.25));
        Children.Add(stage);
        Children.Add(dots);
        Show(start);
    }

    void Show(int step)
    {
        dots.Children.Clear();
        for (int i = 0; i < Steps; i++)
        {
            var d = new Border { Width = 7, Height = 7, CornerRadius = new(4), Margin = new(4, 0, 4, 0) }.Res(Border.BackgroundProperty, i == step ? "Accent" : "Track");
            if (i == step) d.Animate(WidthProperty, 26, .4, ease: Ui.Spring);
            dots.Children.Add(d);
        }
        void Next() => Show(step + 1);
        FrameworkElement[] parts = step switch
        {
            0 => Hello(Next),
            1 => Keys(Next),
            2 => Looks(Next),
            3 => Brain(Next),
            _ => Ready(),
        };
        var page = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Width = 560, Margin = new(0, 0, 0, 40) };
        for (int i = 0; i < parts.Length; i++)
        {
            if (i > 0) parts[i].Margin = new(parts[i].Margin.Left, parts[i].Margin.Top + 18, 0, 0);
            page.Children.Add(parts[i]);
            Ui.Appear(parts[i], .08 + i * .09, 26);
        }
        stage.Children.Clear();
        stage.Children.Add(new ScrollViewer { Content = page, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
    }

    static TextBlock Big(string s, double size = 46) => Ui.Title(s, size).With(t => { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; });
    static TextBlock Small(string s) => Ui.Text(s, 16, "Muted").With(t => { t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.MaxWidth = 470; });
    static Button Go(string s, Action a) => Ui.Button(s, a, "Glow").With(b => { b.FontSize = 15; b.Padding = new(30, 12, 30, 13); b.HorizontalAlignment = HorizontalAlignment.Center; b.Margin = new(0, 8, 0, 0); });

    FrameworkElement[] Hello(Action next)
    {
        var box = Ui.Field("What should I call you?", name).With(b => { b.FontSize = 17; b.Padding = new(22, 14, 22, 14); b.Width = 330; b.HorizontalAlignment = HorizontalAlignment.Center; b.MaxLength = 40; });
        void Save() { name = box.Text.Trim(); next(); }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Save(); };
        box.Loaded += (_, _) => box.Focus();
        return [new Bars(34, idle: true) { Width = 260, Height = 92, Look = BarLook.Aurora, Blend = Theme.Dark ? Theme.Glow(c.Settings.Accent) : [Theme.Tint(c.Settings.Accent, false), Theme.Tint(Accent.Purple, true), Theme.Tint(Accent.Orange, true)], HorizontalAlignment = HorizontalAlignment.Center },
            Big("Talk. It types."), Small("Voice Flow turns what you say into clean text, in any app on your PC."), box, Go("Let's go", Save)];
    }

    FrameworkElement[] Keys(Action next) =>
        [Big(name == "" ? "Pick your shortcut" : $"Hi {name}. Pick your shortcut", 38), Small("Hold it, talk, and let go. That's the whole thing."),
            Ui.Card(new HotkeyPicker(c), 24), Go("Sounds good", next)];

    FrameworkElement[] Looks(Action next)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        void Try(Settings s) { c.Store.Update(s); Theme.Apply(s); Children[0] = new Aurora(s, 1.25); Show(2); }
        foreach (var a in Enum.GetValues<Accent>())
        {
            var g = Theme.Glow(a);
            bool on = a == c.Settings.Accent;
            var b = new Border { Width = 70, Height = 92, CornerRadius = new(20), Margin = new(6), Cursor = Cursors.Hand, ToolTip = a.ToString(), BorderThickness = new(3), Background = new LinearGradientBrush([new(g[0], 0), new(g[1], .5), new(g[2], 1)], new Point(0, 0), new Point(1, 1)) };
            if (on) b.Res(Border.BorderBrushProperty, "Ink"); else b.BorderBrush = Brushes.Transparent;
            b.MouseLeftButtonUp += (_, _) => Try(c.Settings with { Accent = a });
            row.Children.Add(b);
        }
        return [Big("Make it yours", 38), Small("Pick a mood. You can change it any time."), row,
            Ui.Choices("Appearance", [("Same as Windows", Appearance.System), ("Light", Appearance.Light), ("Dark", Appearance.Dark)], c.Settings.Appearance, v => Try(c.Settings with { Appearance = v })).With(b => b.HorizontalAlignment = HorizontalAlignment.Center), Go("Love it", next)];
    }

    FrameworkElement[] Brain(Action next)
    {
        if (c.Settings.Provider == AIProvider.None) c.Store.Update(c.Settings with { Provider = AIProvider.Groq });
        var go = Go(c.AI == null ? "Skip for now" : "Next", next);
        return [Big("Give it a brain", 38), Small("Ask questions out loud, change text by talking, and get smarter clean-up."),
            Ui.Card(new AiSetup(c, () => go.Content = c.AI == null ? "Skip for now" : "Next"), 24), go];
    }

    FrameworkElement[] Ready()
    {
        var state = Small("");
        void Say() => state.Text = c.EngineState switch
        {
            Controller.Engine.Downloading => $"The speech model is still downloading ({c.EngineProgress:P0}). You can look around while it finishes.",
            Controller.Engine.Failed => c.EngineNote,
            Controller.Engine.Loading => "Loading the speech model. Nearly there.",
            _ => $"Click into any text box, hold {c.Keys} and say hello.",
        };
        Say();
        c.EngineChanged += Say;
        state.Unloaded += (_, _) => c.EngineChanged -= Say;
        return [new TextBlock { Text = "🎉", FontSize = 58, HorizontalAlignment = HorizontalAlignment.Center }, Big(name == "" ? "You're all set" : $"You're all set, {name}"), state,
            Go("Start talking", () => { c.Store.Update(c.Settings with { Welcomed = true, Name = name }); done(); })];
    }
}
