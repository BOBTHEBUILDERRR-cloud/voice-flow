using System.Security.Cryptography;

namespace VoiceFlow;

/// <summary>Fetches a large file once and checks it before it's used.</summary>
static class Download
{
    public static async Task Get(string url, string sha256, long size, string path, Action<double> onProgress)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var partial = path + ".partial";
        using var http = new HttpClient();
        using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead);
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
                catch (OperationCanceledException) { throw new IOException("The download stalled."); }
                if (n == 0) break;
                hash.AppendData(buffer, 0, n);
                await to.WriteAsync(buffer.AsMemory(0, n));
                done += n;
                if ((int)(done * 100 / size) is var p && p != percent) onProgress((percent = p) / 100.0);
            }
        }
        if (!Convert.ToHexString(hash.GetHashAndReset()).Equals(sha256, StringComparison.OrdinalIgnoreCase))
        {
            File.Delete(partial);
            throw new IOException("The download was damaged. Try again.");
        }
        File.Move(partial, path, overwrite: true);
    }
}
