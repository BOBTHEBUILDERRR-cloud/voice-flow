namespace VoiceFlow;

/// <summary>The Whisper model file. Downloaded once and checked before it is used.</summary>
public static class SpeechModel
{
    const string FileName = "ggml-large-v3-turbo-q5_0.bin";
    const long Size = 574041195;
    // Pinned to one revision, so the file can't change under the checksum.
    const string Url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/" + FileName;

    /// <summary>Returns the path to the model, downloading it first if needed. Progress runs from 0 to 1.</summary>
    public static async Task<string> Ensure(string folder, Action<double> onProgress)
    {
        var path = Path.Combine(folder, FileName);
        if (!File.Exists(path) || new FileInfo(path).Length != Size)
            await Download.Get(Url, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2", Size, path, onProgress);
        return path;
    }
}
