using System.Windows;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace VoiceFlow;

static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        if (args is ["--shots", var folder]) return Shots.Run(folder);
        if (args is ["--selftest", var log, .. var rest]) return SelfTest.Run(log, rest.FirstOrDefault());

        using var single = new Mutex(true, "VoiceFlow.SingleInstance", out bool first);
        using var knock = new EventWaitHandle(false, EventResetMode.AutoReset, "VoiceFlow.Open");
        if (!first) { knock.Set(); return 0; }          // the one that's running opens its window

        var app = NewApp();
        app.DispatcherUnhandledException += (_, e) =>
        {
            e.Handled = true;
            MessageBox.Show($"Something went wrong: {e.Exception.Message}", "Voice Flow");
        };
        var c = new Controller(new Store(Controller.DataFolder));
        Theme.Apply(c.Settings);
        var window = new MainWindow(c);
        app.MainWindow = window;
        var pill = new Pill(c, () => window.Bring(Place.Ask));
        var answer = new AnswerWindow(c);
        c.AnswerWanted += answer.Pop;

        using var tray = new Forms.NotifyIcon { Text = "Voice Flow", Visible = true, Icon = new System.Drawing.Icon(Application.GetResourceStream(new Uri("pack://application:,,,/Assets/icon.ico")).Stream, Forms.SystemInformation.SmallIconSize) };
        void Quit() { window.Quitting = true; c.Quit(); app.Shutdown(); }
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("Open Voice Flow", null, (_, _) => window.Bring());
        menu.Items.Add("Start hands-free", null, async (_, _) => { await Task.Delay(300); c.StartHandsFree(); });
        menu.Items.Add("Paste the last one again", null, (_, _) => { if (c.Store.History.FirstOrDefault() is { } h) c.PasteAgain(h.Text); });
        menu.Items.Add("Settings", null, (_, _) => window.Bring(Place.Settings));
        menu.Items.Add(new Forms.ToolStripSeparator());
        var update = menu.Items.Add("Update and restart", null, (_, _) => c.Updates.Install());
        update.Visible = false;
        c.Updates.Changed += () => update.Visible = c.Updates.Current == Updater.State.Ready;
        c.Updates.Quit = Quit;
        c.Updates.WindowIsOpen = () => window.IsVisible || answer.IsVisible;
        menu.Items.Add("Quit", null, (_, _) => Quit());
        tray.ContextMenuStrip = menu;
        tray.MouseClick += (_, e) => { if (e.Button == Forms.MouseButtons.Left) window.Bring(); };
        bool told = false;
        window.Hidden += () => { if (told) return; told = true; tray.ShowBalloonTip(4000, "Voice Flow is still here", $"Hold {c.Keys} to talk. Quit from this icon.", Forms.ToolTipIcon.None); };

        ThreadPool.RegisterWaitForSingleObject(knock, (_, _) => app.Dispatcher.BeginInvoke(() => window.Bring()), null, -1, false);
        UserPreferenceChangedEventHandler colours = (_, e) => app.Dispatcher.BeginInvoke(() =>
        {
            if (e.Category != UserPreferenceCategory.General || c.Settings.Appearance != Appearance.System || Theme.WindowsIsDark == Theme.Dark || !c.Settings.Welcomed) return;
            Theme.Apply(c.Settings);
            window.Build(window.Where);
        });
        SystemEvents.UserPreferenceChanged += colours;
        app.Exit += (_, _) => { SystemEvents.UserPreferenceChanged -= colours; c.Quit(); };
        app.SessionEnding += (_, _) => Quit();

        pill.Show();
        if (!args.Contains("--quiet") || !c.Settings.Welcomed) window.Show();
        c.Launch();
        c.Updates.Start();
        return app.Run();
    }

    public static Application NewApp()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Voice Flow;component/Styles.xaml") });
        // Found by looking in the app itself, so it works whatever name Windows gives the font.
        if (System.Windows.Media.Fonts.GetFontFamilies(new Uri("pack://application:,,,/"), "./Assets/").FirstOrDefault() is { } display) app.Resources["Display"] = display;
        return app;
    }
}
