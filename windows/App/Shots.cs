using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace VoiceFlow;

/// <summary>Takes a picture of every screen with made-up data, so the design can be checked without a Windows PC.</summary>
static class Shots
{
    public static bool Active { get; private set; }

    public static int Run(string folder)
    {
        Active = true;
        Directory.CreateDirectory(folder);
        var app = Program.NewApp();
        int bad = 0;
        app.Startup += async (_, _) =>
        {
            try { await All(folder); }
            catch (Exception e) { bad = 1; File.WriteAllText(Path.Combine(folder, "problem.txt"), e.ToString()); }
            app.Shutdown();
        };
        app.Run();
        return bad;
    }

    static Store Sample(string folder)
    {
        var s = new Store(folder);
        s.Update(s.Settings with { Name = "Sam", Welcomed = true, Pro = true, ActiveMode = AiMode.BuiltIn[1].Id });
        var r = new Random(7);
        var now = DateTime.Today.AddHours(15);
        for (int d = 150; d > 0; d--) if (r.Next(10) < 7) s.Stats[Store.DayKey(now.AddDays(-d))] = new(r.Next(60, 1400), r.Next(60, 600));
        (int, string, string, string)[] said = [(30, "so lets meet at two actually three on friday", "Let's meet at 3 on Friday.", "Outlook"), (26, "we need three things first milk second eggs third bread", "We need:\n1. Milk\n2. Eggs\n3. Bread", "Notepad"), (3, "can you review the pull request before lunch", "Can you review the pull request before lunch?", "Slack"), (2, "sounds good see you there", "sounds good, see you there", "Discord"), (1, "the design looks great ship the design today", "The design looks great. Ship the design today.", "Microsoft Teams")];
        foreach (var (h, raw, text, app) in said) s.Record(new(now.AddHours(-h), raw, text, app, 4));
        s.Add(new DictionaryEntry("Kubernetes", ["Cooper Netties"])); s.Add(new DictionaryEntry("Aoife", ["Eva", "Ifa"]));
        s.Add(new Snippet("my address", "42 Example Street\nSpringfield")); s.Add(new Snippet("sign off", "Thanks so much,\nSam\n{date}"));
        s.Put(new Note("Trip ideas\nLisbon in May. Trains, not flights.", now)); s.Put(new Note("Things to ask the landlord", now.AddDays(-1)));
        return s;
    }

    static async Task Settle() { for (int i = 0; i < 3; i++) { await Dispatcher.Yield(DispatcherPriority.ApplicationIdle); await Task.Delay(60); } }

    static void Save(FrameworkElement e, string path, Brush? behind = null)
    {
        e.UpdateLayout();
        const double scale = 1.5;
        var size = new Size(e.ActualWidth, e.ActualHeight);
        var v = new DrawingVisual();
        using (var d = v.RenderOpen())
        {
            if (behind != null) d.DrawRectangle(behind, null, new(size));
            d.DrawRectangle(new VisualBrush(e) { ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new(size) }, null, new(size));
        }
        var image = new RenderTargetBitmap((int)(size.Width * scale), (int)(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        image.Render(v);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(image) } };
        using var file = File.Create(path);
        png.Save(file);
    }

    static async Task All(string folder)
    {
        var display = (FontFamily)Application.Current.Resources["Display"];
        new Typeface(display, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out var face);
        File.AppendAllText(Path.Combine(folder, "report.txt"), $"Headline font: {display.Source}, really {face?.FamilyNames.Values.FirstOrDefault()}\n");
        var temp = Path.Combine(Path.GetTempPath(), $"vf-shots-{Guid.NewGuid()}");
        var c = new Controller(Sample(temp));
        foreach (var (look, accent) in new[] { (Appearance.Light, Accent.Purple), (Appearance.Dark, Accent.Teal) })
        {
            c.Store.Update(c.Settings with { Appearance = look, Accent = accent });
            Theme.Apply(c.Settings);
            var w = new MainWindow(c) { Quitting = true };
            w.Show();
            foreach (var p in Enum.GetValues<Place>())
            {
                w.Go(p);
                await Settle();
                Save((FrameworkElement)w.Content, Path.Combine(folder, $"{look}-{p}.png".ToLowerInvariant()), (Brush)Application.Current.Resources["Back"]);
            }
            for (int step = 0; step < 5; step++)
            {
                var welcome = new Welcome(c, () => { }, step);
                System.Windows.Controls.Grid.SetColumnSpan(welcome, 2);
                var root = (System.Windows.Controls.Grid)w.Content;
                root.Children.Add(welcome);
                await Settle();
                Save(welcome, Path.Combine(folder, $"{look}-welcome{step}.png".ToLowerInvariant()));
                root.Children.Remove(welcome);
            }
            w.Close();
        }
        Directory.Delete(temp, true);
        await Pills(folder);
    }

    static async Task Pills(string folder)
    {
        var temp = Path.Combine(Path.GetTempPath(), $"vf-shots-{Guid.NewGuid()}");
        var c = new Controller(Sample(temp));
        var pill = new Pill(c, () => { });
        pill.Show();
        foreach (var look in Enum.GetValues<BarLook>())
        {
            c.Store.Update(c.Settings with { BarLook = look });
            c.Pretend(Controller.Phase.Listening, Mode.Dictate, look == BarLook.Aurora, look == BarLook.Neon ? "so let's meet on Friday at three, and can you bring the notes from last week" : "");
            for (int i = 0; i < 24; i++) c.PretendLevel((float)Math.Pow(Math.Abs(Math.Sin(i * .9) * Math.Cos(i * .31)), 2));
            await Settle();
            Save((FrameworkElement)VisualTreeHelper.GetChild(pill, 0), Path.Combine(folder, $"bar-{look}.png".ToLowerInvariant()), Brushes.LightSteelBlue);
        }
        foreach (var p in new[] { Controller.Phase.Idle, Controller.Phase.Thinking, Controller.Phase.Message, Controller.Phase.Done })
        {
            c.Pretend(p, Mode.Ask, false, "");
            await Settle();
            Save((FrameworkElement)VisualTreeHelper.GetChild(pill, 0), Path.Combine(folder, $"bar-{p}.png".ToLowerInvariant()), Brushes.LightSteelBlue);
        }
        pill.Close();
        Directory.Delete(temp, true);
    }
}
