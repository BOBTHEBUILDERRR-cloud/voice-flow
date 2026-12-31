using System.Formats.Tar;
using SharpCompress.Compressors;
using SharpCompress.Compressors.BZip2;
using SherpaOnnx;

namespace VoiceFlow;

/// <summary>PocketTTS, the same natural voices as the Mac app. English only, and it runs on this PC.</summary>
public sealed class NaturalVoice(string folder)
{
    public enum State { Off, Downloading, Loading, Ready, Failed }

    public const string Prefix = "natural:";
    const string Name = "sherpa-onnx-pocket-tts-int8-2026-01-26", Url = "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/" + Name + ".tar.bz2";
    // Short recordings the voices are based on. From Kyutai and the VCTK dataset, both CC BY 4.0.
    const string Samples = "https://huggingface.co/kyutai/tts-voices/resolve/323332d33f997de8394f24a193e1a76df720e01a/";
    static readonly (string Name, string File, string Sha, long Size)[] Speakers =
    [
        ("Alba", "alba-mackenna/casual.wav", "46264e83cb99115c3d210260e029117566d9c64f20266d10daa78107759ede3e", 958542),
        ("Anna", "vctk/p228_023_enhanced.wav", "0a6de25cf12bf1540beb85979f306a92be81fecc051c547c5395e7e5237a3856", 804630),
        ("Eve", "vctk/p361_023_enhanced.wav", "396e7cbd066b0f3fb6d67fa26e7904076958239d736d4390f15b5fe88feb14cd", 671872),
        ("Jane", "vctk/p339_023_enhanced.wav", "2f12e7f155eb3118f55425394f1b049e5b1b67bdc9b3932c8ba4521420aeb84a", 759340),
        ("George", "vctk/p315_023_enhanced.wav", "29a41f93bf5236e5b21501091d7774c255d5f3d4e62fa4f9fdf0a92a793c84ae", 642692),
        ("Michael", "vctk/p360_023_enhanced.wav", "b6743e9195e5e3fd34fe9d1633ae93f7ffab787b249e45f6467d7d6f7a6ee6ad", 751140),
        ("Paul", "vctk/p259_023_enhanced.wav", "7aba504fe0b3b16478b69eb27ce6007e3cb42b0c1915b5f1c6a6024ae37d679b", 717182),
    ];
    public static IEnumerable<string> Voices => Speakers.Select(s => s.Name);

    OfflineTts? tts;
    readonly Dictionary<string, OfflineTtsGenerationConfig> speakers = [];
    public State Current { get; private set; }
    public double Progress { get; private set; }
    public string Problem { get; private set; } = "";
    /// <summary>May be raised on any thread.</summary>
    public event Action? Changed;

    void Set(State s) { Current = s; Changed?.Invoke(); }

    public async Task Prepare()
    {
        if (Current is not (State.Off or State.Failed)) return;
        Set(State.Loading);
        try
        {
            var model = Path.Combine(folder, Name);
            if (!File.Exists(Path.Combine(model, "ready")))
            {
                Set(State.Downloading);
                var archive = Path.Combine(folder, "voice.tar.bz2");
                await Download.Get(Url, "f4da7c7bd465f7b91e89191487fe90504396a51d6f0bcf94d0787633e2657293", 98337865, archive, p => { Progress = p; Changed?.Invoke(); });
                foreach (var v in Speakers) await Download.Get(Samples + v.File, v.Sha, v.Size, Path.Combine(folder, v.Name + ".wav"), _ => { });
                Set(State.Loading);
                await Task.Run(() =>
                {
                    using (var stream = File.OpenRead(archive))
                    using (var tar = new BZip2Stream(stream, CompressionMode.Decompress, false))
                        TarFile.ExtractToDirectory(tar, folder, overwriteFiles: true);
                    File.Delete(archive);
                    File.WriteAllText(Path.Combine(model, "ready"), "");        // so half an unpacked voice is never used
                });
            }
            await Task.Run(() =>
            {
                var c = new OfflineTtsConfig();
                c.Model.Pocket.LmFlow = Path.Combine(model, "lm_flow.int8.onnx");
                c.Model.Pocket.LmMain = Path.Combine(model, "lm_main.int8.onnx");
                c.Model.Pocket.Encoder = Path.Combine(model, "encoder.onnx");
                c.Model.Pocket.Decoder = Path.Combine(model, "decoder.int8.onnx");
                c.Model.Pocket.TextConditioner = Path.Combine(model, "text_conditioner.onnx");
                c.Model.Pocket.VocabJson = Path.Combine(model, "vocab.json");
                c.Model.Pocket.TokenScoresJson = Path.Combine(model, "token_scores.json");
                c.Model.NumThreads = Math.Clamp(Environment.ProcessorCount / 2, 1, 6);
                c.Model.Provider = "cpu";
                tts = new OfflineTts(c);
                foreach (var v in Speakers)
                {
                    var (sound, rate) = Wave.Read(File.ReadAllBytes(Path.Combine(folder, v.Name + ".wav")));
                    var how = new OfflineTtsGenerationConfig { ReferenceAudio = sound, ReferenceSampleRate = rate };
                    how.Extra["max_reference_audio_len"] = 12;
                    speakers[v.Name] = how;
                }
                Say("Hi.", Speakers[0].Name);       // the first one is slow, so get it over with
            });
            Set(State.Ready);
        }
        catch (Exception e) { Problem = e.Message; Set(State.Failed); }
    }

    /// <summary>Slow, so call it on a background thread, one sentence at a time.</summary>
    public (float[] Samples, int Rate) Say(string text, string voice)
    {
        var how = speakers.GetValueOrDefault(voice, speakers[Speakers[0].Name]);
        lock (speakers)
        {
            var audio = tts!.GenerateWithConfig(text, how, (_, _, _, _) => 1);
            return (audio.Samples, audio.SampleRate);
        }
    }
}
