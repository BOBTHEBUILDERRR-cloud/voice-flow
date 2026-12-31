using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;

namespace VoiceFlow;

/// <summary>Colours for light and dark, tinted by the accent the person picked.</summary>
static class Theme
{
    public static bool Dark { get; private set; }

    /// <summary>Main colour for light mode, for dark mode, and the two it blends with in the background glow.</summary>
    static readonly Dictionary<Accent, string[]> Palettes = new()
    {
        [Accent.Teal] = ["#0B7A75", "#4FD8CB", "#8CE5D6", "#A9C9FF", "#FFD9A8"],
        [Accent.Blue] = ["#2F5BEA", "#8FB0FF", "#A9C2FF", "#C9B4FF", "#A8EBFF"],
        [Accent.Purple] = ["#7A3FE0", "#C3A2FF", "#CDB2FF", "#FFB7DC", "#A9C6FF"],
        [Accent.Pink] = ["#C92D74", "#FF9CC6", "#FFB3D3", "#FFC9A3", "#CDBBFF"],
        [Accent.Orange] = ["#B9490B", "#FFB27A", "#FFC79B", "#FFA9BC", "#FFE79B"],
        [Accent.Green] = ["#2C7A3F", "#8EDB9C", "#B2EBB0", "#A6E6E3", "#F5EDA0"],
    };

    static Color C(string hex) => (Color)ColorConverter.ConvertFromString(hex);
    public static Color[] Glow(Accent a) => [.. Palettes[a].Skip(2).Select(C)];
    public static Color Tint(Accent a, bool dark) => C(Palettes[a][dark ? 1 : 0]);

    public static bool WindowsIsDark => Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public static void Apply(Settings s)
    {
        Dark = s.Appearance == Appearance.Dark || s.Appearance == Appearance.System && WindowsIsDark;
        var r = Application.Current.Resources;
        void Set(string key, string light, string dark) => r[key] = Frozen(C(Dark ? dark : light));
        Set("Back", "#FBFAF9", "#131217");
        Set("Solid", "#FFFFFF", "#24222B");
        Set("Card", "#D9FFFFFF", "#B3242229");
        Set("Input", "#E6FFFFFF", "#99191820");
        Set("Line", "#14201A2E", "#1FFFFFFF");
        Set("Fill", "#0F201A2E", "#17FFFFFF");
        Set("Track", "#33201A2E", "#40FFFFFF");
        Set("Ink", "#1C1923", "#F4F2F7");
        Set("Muted", "#67626F", "#A8A3B2");
        Set("Warn", "#A84A08", "#FFB27A");
        Set("OnAccent", "#FFFFFF", "#15131A");
        r["Accent"] = Frozen(Tint(s.Accent, Dark));
        var g = Glow(s.Accent);
        var aurora = new LinearGradientBrush([new(g[0], 0), new(g[1], .55), new(g[2], 1)], new Point(0, 0), new Point(1, 1));
        aurora.Freeze();
        r["Aurora"] = aurora;
        foreach (Window w in Application.Current.Windows) TitleBar(w);
    }

    static Brush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

    /// <summary>Matches the window's own border and shadow to the theme.</summary>
    public static void TitleBar(Window w)
    {
        if (new WindowInteropHelper(w).Handle is not 0 and var h) { int on = Dark ? 1 : 0; _ = DwmSetWindowAttribute(h, 20, ref on, 4); }
    }

    [DllImport("dwmapi.dll")]
    static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);
}
