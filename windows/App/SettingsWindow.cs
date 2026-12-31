using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace VoiceFlow;

/// <summary>Chooses the hotkey: a modifier from the list, then any key you press. Pause the listener while it's open.</summary>
sealed class SettingsWindow : Window
{
    readonly ComboBox modifier = new() { MinWidth = 120, DisplayMemberPath = "Name", SelectedValuePath = "Value" };
    readonly Button action = new() { MinWidth = 120, Padding = new(10, 4, 10, 4), Margin = new(8, 0, 8, 0) };
    readonly Button clear = new() { Content = "None", Padding = new(10, 4, 10, 4) };
    readonly TextBlock note = new() { TextWrapping = TextWrapping.Wrap, Margin = new(0, 12, 0, 12), MinHeight = 34 };
    readonly Button save = new() { Content = "Save", IsDefault = true, Padding = new(16, 4, 16, 4), Margin = new(8, 0, 0, 0) };
    int key;
    bool choosing;

    public Hotkey Result => new((Modifier)modifier.SelectedValue, key);

    public SettingsWindow(Hotkey current)
    {
        Title = "Voice Flow Settings";
        Width = 420;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        key = current.Key;
        modifier.ItemsSource = Enum.GetValues<Modifier>().Select(m => new Choice(Hotkey.Label(m), m)).ToList();
        modifier.SelectedValue = current.Modifier;
        modifier.SelectionChanged += (_, _) => Refresh();
        action.Click += (_, _) => { choosing = true; Refresh(); };
        clear.Click += (_, _) => { choosing = false; key = 0; Refresh(); };
        save.Click += (_, _) => DialogResult = true;
        PreviewKeyDown += Choose;
        Deactivated += (_, _) => { choosing = false; Refresh(); };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Padding = new(16, 4, 16, 4) };
        Content = new StackPanel
        {
            Margin = new(16),
            Children =
            {
                new TextBlock { Text = "Dictation keys", FontSize = 16, Margin = new(0, 0, 0, 10) },
                new StackPanel { Orientation = Orientation.Horizontal, Children = { modifier, action, clear } },
                note,
                new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, save } },
            },
        };
        Refresh();
    }

    sealed record Choice(string Name, Modifier Value);

    void Choose(object sender, KeyEventArgs e)
    {
        if (!choosing) return;
        e.Handled = true;
        // Alt combinations and input methods hide the real key behind these.
        var pressed = e.Key switch { Key.System => e.SystemKey, Key.ImeProcessed => e.ImeProcessedKey, Key.DeadCharProcessed => e.DeadCharProcessedKey, _ => e.Key };
        int code = KeyInterop.VirtualKeyFromKey(pressed);
        if (code == 0 || Hotkey.IsModifierKey(code)) return;        // waiting for the action key itself
        choosing = false;
        if (code != Hotkey.Esc) key = code;
        Refresh();
    }

    void Refresh()
    {
        action.Content = choosing ? "Press a key…" : key == 0 ? "Choose a key" : Keyboard.Name(key);
        var problem = Result.Problem;
        save.IsEnabled = !choosing && problem == null;
        note.Text = choosing ? "Press the action key you want, or Esc to keep the old one."
            : problem ?? $"Hold {Keyboard.Describe(Result)} to talk and let go to paste. Double-tap it to go hands-free.";
    }
}
