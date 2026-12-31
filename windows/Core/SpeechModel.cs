using System.Security.Cryptography;

namespace VoiceFlow;

/// <summary>The Whisper model file. Downloaded once and checked before it is used.</summary>
public static class SpeechModel
{
    const string FileName = "ggml-large-v3-turbo-q5_0.bin";
    const string Sha256 = "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2";
    const long Size = 574041195;
    // Pinned to one revision, so the file can't change under the checksum.
    const string Url = "https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/" + FileName;

    /// <summary>Returns the path to the model, downloading it first if needed. Progress runs from 0 to 1.</summary>
    public static async Task<string> Ensure(string folder, IProgress<double> progress)
    {
        var path = Path.Combine(folder, FileName);
        if (File.Exists(path) && new FileInfo(path).Length == Size) return path;

        Directory.CreateDirectory(folder);
        var partial = path + ".partial";
        using var http = new HttpClient();
        using var response = await http.GetAsync(Url, HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var from = await response.Content.ReadAsStreamAsync())
        await using (var to = File.Create(partial))
        {
            var buffer = new byte[1 << 20];
            long done = 0;
            int percent = -1;
            while (true)
            {
                // HttpClient's own timeout doesn't cover the body, so a dead connection would hang here.
                using var stalled = new CancellationTokenSource(TimeSpan.FromSeconds(60));
                int n;
                try { n = await from.ReadAsync(buffer, stalled.Token); }
                catch (OperationCanceledException) { throw new IOException("The model download stalled."); }
                if (n == 0) break;
                hash.AppendData(buffer, 0, n);
                await to.WriteAsync(buffer.AsMemory(0, n));
                done += n;
                if ((int)(done * 100 / Size) is var p && p != percent) { percent = p; progress.Report(p / 100.0); }
            }
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(Sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(partial);
            throw new IOException("The model download was damaged. Restart Voice Flow to try again.");
        }
        File.Move(partial, path, overwrite: true);
        return path;
    }
}
