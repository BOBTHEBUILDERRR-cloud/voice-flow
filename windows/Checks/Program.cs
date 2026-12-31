// Runs anywhere, including the Mac:  dotnet run --project windows/Checks
// Add a model and a 16 kHz mono WAV to hear real speech:  ... -- model.bin speech.wav
using VoiceFlow;
using static VoiceFlow.KeyEvent;

int failed = 0;
void Expect<T>(T got, T want, string what)
{
    if (EqualityComparer<T>.Default.Equals(got, want)) return;
    failed++;
    Console.WriteLine($"FAIL {what}: got \"{got}\", wanted \"{want}\"");
}
string Play(params (KeyEvent, double)[] steps)
{
    var m = new HotkeyMachine();
    return string.Join(" ", steps.Select(s => m.Handle(s.Item1, s.Item2).Action).Where(a => a != HotkeyAction.None));
}

Expect(Play((Down, 0), (Up, 2)), "Start Finish", "hold");
Expect(Play((Down, 0), (Up, .1), (Down, .3), (Up, .4), (Down, 5), (Up, 5.1)), "Start WaitForSecondTap Lock Finish", "double tap");
Expect(Play((Down, 0), (Up, .1), (TapTimeout, .45)), "Start WaitForSecondTap Cancel", "single tap");
Expect(Play((Down, 0), (Space, .5), (Up, 1), (Down, 5), (Up, 5.1)), "Start Lock Finish", "space locks");
Expect(Play((Down, 0), (OtherKey, .1), (Up, .2)), "Start Cancel", "normal shortcut");
Expect(Play((Down, 0), (Escape, 1), (Up, 2), (Down, 3)), "Start Cancel Start", "escape while holding");
Expect(Play((Down, 0), (Up, 2), (TapTimeout, 2.1), (OtherKey, 3)), "Start Finish", "late timeout ignored");
Expect(new HotkeyMachine().Handle(Escape, 0).Swallow, false, "escape passes through when idle");

// Raw keys: +key is a press, -key a release. Swallowed ones are marked with *.
string Type(Hotkey h, params int[] keys)
{
    var down = new HashSet<int>();
    var input = new HotkeyInput(down.Contains) { Hotkey = h };
    var log = new List<string>();
    double at = 0;
    foreach (int k in keys)
    {
        at += .3;
        var (action, swallow) = input.Handle(Math.Abs(k), k > 0, at);
        if (k > 0) down.Add(k); else down.Remove(-k);
        if (action != HotkeyAction.None || swallow) log.Add((action == HotkeyAction.None ? "" : action.ToString()) + (swallow ? "*" : ""));
    }
    return string.Join(" ", log);
}
const int LCtrl = 0xA2, RCtrl = 0xA3, LShift = 0xA0, LAlt = 0xA4, RAlt = 0xA5, Spc = 0x20, F8 = 0x77, C = 'C';
Hotkey ctrlSpace = new(Modifier.Ctrl, Spc), rightCtrl = new();
Expect(Type(rightCtrl, RCtrl, RCtrl, -RCtrl), "Start Finish", "modifier alone, with repeats");
Expect(Type(rightCtrl, RCtrl, C, -C, -RCtrl), "Start Cancel", "modifier alone, normal shortcut");
Expect(Type(rightCtrl, LCtrl, -LCtrl), "", "the other Ctrl does nothing");
Expect(Type(ctrlSpace, LCtrl, Spc, Spc, -Spc, -LCtrl), "Start* * Finish*", "combo, action key let go first");
Expect(Type(ctrlSpace, RCtrl, Spc, -RCtrl, Spc, -Spc), "Start* Finish * *", "combo, modifier let go first");
Expect(Type(ctrlSpace, Spc, -Spc, LCtrl, C, -C, -LCtrl), "", "combo leaves normal keys alone");
Expect(Type(ctrlSpace, LCtrl, LShift, Spc, -Spc), "", "an extra modifier is another shortcut");
Expect(Type(ctrlSpace, LCtrl, Spc, Hotkey.Esc, -Hotkey.Esc, -Spc, -LCtrl), "Start* Cancel* *", "escape cancels a combo");
Expect(Type(new(Modifier.RightAlt, F8), LCtrl, RAlt, F8, -F8), "Start* Finish*", "AltGr keyboards");
Expect(Type(new(Modifier.Alt, F8), LCtrl, LAlt, F8, -F8), "", "Ctrl+Alt isn't Alt");
{
    var down = new HashSet<int> { LCtrl };
    var input = new HotkeyInput(down.Contains) { Hotkey = ctrlSpace };
    var taps = new[] { (true, 0), (false, .1), (true, .3), (false, .4), (true, 5), (false, 5.1) };
    var got = taps.Select(p => input.Handle(Spc, p.Item1, p.Item2).Action).Where(a => a != HotkeyAction.None);
    Expect(string.Join(" ", got), "Start WaitForSecondTap Lock Finish", "combo double tap");
}

Expect(rightCtrl.Problem, null, "default hotkey is allowed");
Expect(ctrlSpace.Problem, null, "Ctrl+Space is allowed");
Expect(new Hotkey(Modifier.Shift, F8).Problem, null, "Shift+F8 is allowed");
foreach (var bad in new Hotkey[] { new(Modifier.Ctrl), new(Modifier.Shift, 'A'), new(Modifier.Ctrl, Hotkey.Esc), new(Modifier.Win, 'L'), new(Modifier.Ctrl, 'V'), new(Modifier.Alt, LCtrl) })
    Expect(bad.Problem != null, true, $"{bad} is refused");

var file = Path.Combine(Path.GetTempPath(), $"vf-{Guid.NewGuid()}", "settings.json");
Expect(Settings.Load(file), new Settings(), "no settings yet");
new Settings { Hotkey = ctrlSpace }.Save(file);
Expect(Settings.Load(file).Hotkey, ctrlSpace, "settings are remembered");
File.WriteAllText(file, "{ broken");
Expect(Settings.Load(file), new Settings(), "damaged settings");
File.WriteAllText(file, """{"Hotkey":{"Modifier":"Ctrl","Key":0}}""");
Expect(Settings.Load(file), new Settings(), "unusable hotkey");
Directory.Delete(Path.GetDirectoryName(file)!, true);

Expect(Transcriber.Clean(" Hello   there. [BLANK_AUDIO] (music playing)"), "Hello there.", "sound notes removed");
Expect(Transcriber.Clean("Call me (after five)."), "Call me (after five).", "real brackets kept");
Expect(Transcriber.IsSilent(new float[16000]), true, "silence");
Expect(Transcriber.IsSilent(Enumerable.Range(0, 16000).Select(i => MathF.Sin(i * .1f) * .05f).ToArray()), false, "quiet voice");

if (args.Length == 2)
{
    var wav = File.ReadAllBytes(args[1]);
    int data = wav.AsSpan().IndexOf("data"u8) + 8;
    var samples = new float[(wav.Length - data) / 2];
    for (int i = 0; i < samples.Length; i++) samples[i] = BitConverter.ToInt16(wav, data + i * 2) / 32768f;
    using var t = new Transcriber(args[0], "en");
    await t.WarmUp();
    var clock = System.Diagnostics.Stopwatch.StartNew();
    Console.WriteLine($"Heard: {await t.Transcribe(samples)}");
    Console.WriteLine($"{samples.Length / 16000.0:0.0}s of speech took {clock.Elapsed.TotalSeconds:0.0}s");
    var tiny = await t.Transcribe(samples[8000..16000]);
    Console.WriteLine($"Half a second: \"{tiny}\"");
}

Console.WriteLine(failed == 0 ? "All checks passed" : $"{failed} failed");
return failed == 0 ? 0 : 1;
