using System.Windows;

namespace VoiceFlow;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, "VoiceFlow.SingleInstance", out bool first);
        if (!first) { MessageBox.Show("Voice Flow is already running."); return; }
        new Application().Run(new MainWindow());
    }
}
