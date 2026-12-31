using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;

namespace VoiceFlow;

/// <summary>The questions and answers so far.</summary>
sealed class Conversation : ScrollViewer
{
    readonly Assistant a;
    readonly StackPanel list = new();
    readonly List<(Assistant.Exchange Turn, StackPanel Answer, string Shown)> rows = [];

    public Conversation(Assistant a)
    {
        this.a = a;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        Content = list;
        a.Changed += Refresh;
        Unloaded += (_, _) => a.Changed -= Refresh;
        Loaded += (_, _) => { a.Changed -= Refresh; a.Changed += Refresh; Refresh(); };
        Refresh();
    }

    void Refresh()
    {
        if (rows.Count > a.Turns.Count || rows.Where((r, i) => r.Turn != a.Turns[i]).Any()) { rows.Clear(); list.Children.Clear(); }
        bool added = false;
        foreach (var t in a.Turns.Skip(rows.Count))
        {
            var bubble = new Border { CornerRadius = new(18, 18, 5, 18), Padding = new(15, 9, 15, 10), HorizontalAlignment = HorizontalAlignment.Right, MaxWidth = 480, Margin = new(60, rows.Count == 0 ? 0 : 18, 4, 0), Child = Ui.Selectable(t.Question) }.Res(Border.BackgroundProperty, "Fill");
            var answer = new StackPanel { Margin = new(2, 12, 24, 0) };
            var context = t.Context is { } x ? Ui.Text("“" + x.ReplaceLineEndings(" ").Trim() + "”", 12, "Muted").With(b => { b.TextWrapping = TextWrapping.NoWrap; b.TextTrimming = TextTrimming.CharacterEllipsis; b.HorizontalAlignment = HorizontalAlignment.Right; b.MaxWidth = 420; b.Margin = new(0, 4, 8, 0); }) : null;
            var row = Ui.Down(0, bubble, context, answer);
            list.Children.Add(row);
            Ui.Appear(row);
            rows.Add((t, answer, "?"));
            added = true;
        }
        for (int i = 0; i < rows.Count; i++)
        {
            var (t, panel, shown) = rows[i];
            bool waiting = t.Answer == "" && a.Busy && i == rows.Count - 1;
            string state = waiting ? $"wait{a.Searching}" : t.Answer + t.Sources.Count;
            if (state == shown) continue;
            rows[i] = (t, panel, state);
            panel.Children.Clear();
            if (waiting) panel.Children.Add(Ui.Across(10, new Bars(5, idle: true) { Width = 24, Height = 16, Tint = Theme.Tint(Accent.Blue, Theme.Dark) }, Ui.Text(a.Searching ? "Searching the web" : "Thinking", 13, "Muted")));
            else panel.Children.Add(Words(t.Answer, t.Failed));
            foreach (var s in t.Sources) panel.Children.Add(Ui.LinkTo($"{s.Title} ({(Uri.TryCreate(s.Url, UriKind.Absolute, out var u) ? u.Host : "")})", s.Url).With(l => l.Margin = new(0, 6, 0, 0)));
        }
        if (added || a.Busy || a.Turns.Count == 0) ScrollToEnd();
    }

    /// <summary>Shows **bold** and `code`; everything else as it is. It can be selected and copied.</summary>
    static RichTextBox Words(string s, bool soft)
    {
        var p = new Paragraph { Margin = new(0), LineHeight = 22 };
        foreach (Match m in Regex.Matches(s, @"\*\*(.+?)\*\*|`([^`\n]+)`|(?:(?!\*\*.+?\*\*|`[^`\n]+`)[\s\S])+"))
            p.Inlines.Add(m.Groups[1].Success ? new Run(m.Groups[1].Value) { FontWeight = FontWeights.SemiBold } : m.Groups[2].Success ? new Run(m.Groups[2].Value) { FontFamily = new("Cascadia Mono, Consolas") } : new Run(m.Value));
        return new RichTextBox(new FlowDocument(p) { PagePadding = new(0) }) { IsReadOnly = true, BorderThickness = new(0), Background = null, FontSize = 14, Padding = new(-5, 0, 0, 0), VerticalScrollBarVisibility = ScrollBarVisibility.Disabled }
            .Res(ForegroundProperty, soft ? "Muted" : "Ink").Res(FontFamilyProperty, "Body").Res(System.Windows.Controls.Primitives.TextBoxBase.SelectionBrushProperty, "Accent");
    }

    // The boxes inside would keep the mouse wheel to themselves.
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e) { ScrollToVerticalOffset(VerticalOffset - e.Delta * .6); e.Handled = true; }
}

/// <summary>A big rounded box to type a question in.</summary>
sealed class AskBox : Border
{
    readonly TextBox box;
    public AskBox(Assistant a, string hint, Action? sent = null, Action? speak = null)
    {
        box = Ui.Field(hint).With(b => { b.FontSize = 14.5; b.Padding = new(20, 14, speak == null ? 58 : 96, 14); });
        box.Resources["r"] = null;
        void Send() { if (a.Busy) { a.Stop(); return; } if (box.Text.Trim() is { Length: > 0 } q) { box.Text = ""; a.Ask(q); sent?.Invoke(); } }
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; if (!a.Busy) Send(); } };
        var go = new Button { Content = Ui.Icon(Icons.Up, 14, "OnAccent"), Padding = new(0), Width = 34, Height = 34, HorizontalAlignment = HorizontalAlignment.Right, Margin = new(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Ask" }.Res(StyleProperty, "Filled");
        System.Windows.Automation.AutomationProperties.SetName(go, "Ask");
        go.Click += (_, _) => Send();
        void State() => ((TextBlock)go.Content).Text = a.Busy ? Icons.Stop : Icons.Up;
        a.Changed += State;
        Unloaded += (_, _) => a.Changed -= State;
        var g = new Grid { Children = { box, go } };
        if (speak != null) g.Children.Add(Ui.IconButton(Icons.Mic, "Ask out loud", speak).With(b => { b.HorizontalAlignment = HorizontalAlignment.Right; b.Margin = new(0, 0, 50, 0); b.VerticalAlignment = VerticalAlignment.Center; }));
        Child = g;
    }
    public void TakeFocus() => box.Focus();
}
