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
