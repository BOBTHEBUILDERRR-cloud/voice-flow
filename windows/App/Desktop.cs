using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Windows.Automation;
using Microsoft.Win32;

namespace VoiceFlow;

/// <summary>The app someone is typing in.</summary>
sealed record FrontApp(string Name, string Process, AppCategory Category)
{
    public static FrontApp Now()
    {
        var w = GetForegroundWindow();
        var text = new StringBuilder(300);
        GetWindowText(w, text, text.Capacity);
        var title = text.ToString();
        GetWindowThreadProcessId(w, out uint id);
        string process = "", name = "";
        try
        {
            using var p = System.Diagnostics.Process.GetProcessById((int)id);
            name = process = p.ProcessName;
            if (process == "ApplicationFrameHost") name = title;        // Store apps all share this one
            else if (p.MainModule?.FileVersionInfo.FileDescription is { Length: > 1 and < 40 } d) name = d.Trim();
        }
        catch (Exception) { }           // closed already, or running as administrator
        return new(name == "" ? "Unknown app" : name, process, AppCategories.Detect(process, title));
    }

    /// <summary>In these, Ctrl+C stops the running program instead of copying.</summary>
    public bool IsTerminal => Process.ToLowerInvariant() is "windowsterminal" or "cmd" or "powershell" or "pwsh" or "conhost" or "wezterm-gui" or "alacritty" or "mintty" or "putty";

    /// <summary>The selected text, without touching the clipboard. Not every app offers it.</summary>
    public static async Task<string?> VisibleSelection()
    {
        var look = Task.Run(() =>
        {
            try
            {
                if (AutomationElement.FocusedElement?.TryGetCurrentPattern(TextPattern.Pattern, out var p) != true) return null;
                var s = string.Join("\n", ((TextPattern)p).GetSelection().Select(r => r.GetText(20000)));
                return string.IsNullOrWhiteSpace(s) ? null : s;
            }
            catch (Exception) { return null; }
        });
        // An app that's busy can take forever to answer.
        return await Task.WhenAny(look, Task.Delay(700)) == look ? await look : null;
    }

    [DllImport("user32.dll")] static extern nint GetForegroundWindow();
    [DllImport("user32.dll", EntryPoint = "GetWindowTextW", CharSet = CharSet.Unicode)] static extern int GetWindowText(nint window, StringBuilder text, int size);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint window, out uint process);
}

/// <summary>API keys, encrypted by Windows so only this person's account can read them.</summary>
sealed class ApiKey(string folder, string name)
{
    string Path => System.IO.Path.Combine(folder, name + ".key");
    string? value;
    bool read;

    public string? Value
    {
        get
        {
            if (read) return value;
            read = true;
            try { if (File.Exists(Path)) value = Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(Path), null, DataProtectionScope.CurrentUser)); }
            catch (Exception e) when (e is CryptographicException or IOException or UnauthorizedAccessException) { }
            return value;
        }
    }

    public void Save(string key)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path, ProtectedData.Protect(Encoding.UTF8.GetBytes(key), null, DataProtectionScope.CurrentUser));
        value = key;
        read = true;
    }

    public void Remove() { File.Delete(Path); value = null; read = true; }
}

static class StartWithWindows
{
    const string Where = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool On
    {
        get { using var k = Registry.CurrentUser.OpenSubKey(Where); return k?.GetValue("Voice Flow") is string s && s.Contains(Environment.ProcessPath!, StringComparison.OrdinalIgnoreCase); }
        set { using var k = Registry.CurrentUser.CreateSubKey(Where); if (value) k.SetValue("Voice Flow", $"\"{Environment.ProcessPath}\" --quiet"); else k.DeleteValue("Voice Flow", false); }
    }
}
