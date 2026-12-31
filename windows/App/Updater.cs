using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace VoiceFlow;

/// <summary>Finds new versions, downloads them and installs them. Use it from the window's thread.</summary>
sealed class Updater
{
    public enum State { UpToDate, Checking, Downloading, Ready, Installing, Failed }

    readonly Controller c;
    readonly string folder = Path.Combine(Path.GetTempPath(), "Voice Flow update");
    Release? release;
    string? installer;

    public State Current { get; private set; }
    public double Progress { get; private set; }
    public string Problem { get; private set; } = "";
    public string NewVersion => release?.Version ?? "";
    public static Version Mine => typeof(Updater).Assembly.GetName().Version!;
    public event Action? Changed;
    /// <summary>Closes the app so the installer can replace it.</summary>
    public Action Quit { get; set; } = () => { };
    public Func<bool> WindowIsOpen { get; set; } = () => true;

    public Updater(Controller c) => this.c = c;

    public void Start()
    {
        var first = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        first.Tick += (_, _) => { first.Stop(); _ = Look(); };
        first.Start();
        var later = new DispatcherTimer { Interval = TimeSpan.FromHours(4) };
        later.Tick += (_, _) => _ = Look();
        later.Start();
        var idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(30) };
        idle.Tick += (_, _) => InstallIfIdle();
        idle.Start();
    }

    void Set(State s, string problem = "") { (Current, Problem) = (s, problem); Changed?.Invoke(); }

    /// <summary>Problems are only shown to someone who asked.</summary>
    public async Task Look(bool asked = false)
    {
        if (Current is State.Checking or State.Downloading or State.Installing) return;
        if (Current == State.Failed && !asked) return;          // don't keep retrying something that broke
        var had = Current == State.Ready;
        try
        {
            if (!had) Set(State.Checking);
            var newest = await Release.Newest();
            if (!newest.NewerThan(Mine)) { Set(State.UpToDate); return; }
            if (had && newest == release) return;
            release = newest;
            Progress = 0;
            Set(State.Downloading);
            var ui = Dispatcher.CurrentDispatcher;
            installer = await Task.Run(() => newest.Fetch(folder, p => ui.BeginInvoke(() => { Progress = p; if (Current == State.Downloading) Changed?.Invoke(); })));
            Set(State.Ready);
        }
        catch (Exception e)
        {
            if (had && installer != null && File.Exists(installer)) Set(State.Ready);
            else if (asked) Set(State.Failed, e is FlowException ? e.Message : "Couldn't check for updates. Check your internet and try again.");
            else Set(State.UpToDate);
        }
    }

    bool Busy => c.Now is Controller.Phase.Listening or Controller.Phase.Thinking || c.Assistant.Busy || c.Assistant.Aloud || c.Assistant.Speaker.Speaking || c.ReadingFile;

    /// <summary>Installs a waiting update once nobody has touched the PC for two minutes and Voice Flow isn't in use.</summary>
    void InstallIfIdle()
    {
        if (c.Settings.AutoUpdate && Current == State.Ready && !Busy && !WindowIsOpen() && IdleFor() > TimeSpan.FromMinutes(2)) Install(quietly: true);
    }

    public async void Install(bool quietly = false)
    {
        if (Current != State.Ready || Busy || installer == null || release == null) return;
        Set(State.Installing);
        try
        {
            if (!await release.IsWhole(installer)) throw new FlowException("The download was damaged. Try again.");
            Process.Start(new ProcessStartInfo(installer, $"/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /REOPEN={(quietly ? "quiet" : "window")}") { UseShellExecute = false })?.Dispose();
            Quit();
        }
        catch (Exception e) { Set(State.Failed, e is FlowException ? e.Message : $"Windows wouldn't open the update: {e.Message}"); }
    }

    static TimeSpan IdleFor()
    {
        var i = new LastInput { Size = (uint)Marshal.SizeOf<LastInput>() };
        return GetLastInputInfo(ref i) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - i.Time)) : TimeSpan.Zero;
    }

    [StructLayout(LayoutKind.Sequential)] struct LastInput { public uint Size, Time; }
    [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput i);
}
