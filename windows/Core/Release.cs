using System.Text.Json;

namespace VoiceFlow;

/// <summary>The newest published version, as listed on the website.</summary>
public sealed record Release(string Version, string Url, string Sha256, long Size)
{
    public const string List = "https://bobthebuilderrr-cloud.github.io/voice-flow/updates.json";
    public const string Home = "https://github.com/BOBTHEBUILDERRR-cloud/voice-flow/releases/download/";

    public static Release Read(string json)
    {
        using var all = JsonDocument.Parse(json);
        var r = all.RootElement.GetProperty("windows").Deserialize<Release>(JsonSerializerOptions.Web);
        if (r is not { Version: not null, Url: not null, Sha256: not null, Size: > 0 } || !System.Version.TryParse(r.Version, out _)) throw new FlowException("The list of versions couldn't be read. Try again later.");
        if (!r.Url.StartsWith(Home, StringComparison.Ordinal)) throw new FlowException("The new version is in an unexpected place.");
        return r;
    }

    public bool NewerThan(Version mine) => new Version(Version) > new Version(mine.Major, mine.Minor, Math.Max(0, mine.Build));

    public static async Task<Release> Newest()
    {
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        http.DefaultRequestHeaders.CacheControl = new() { NoCache = true };
        return Read(await http.GetStringAsync(List));
    }

    /// <summary>Downloads the installer, unless it's already there and whole.</summary>
    public async Task<string> Fetch(string folder, Action<double> progress)
    {
        var path = Path.Combine(folder, $"Voice-Flow-Setup-{new Version(Version)}.exe");
        if (File.Exists(path) && await IsWhole(path)) return path;
        if (Directory.Exists(folder)) Directory.Delete(folder, true);       // older installers
        await Download.Get(Url, Sha256, Size, path, progress);
        return path;
    }

    /// <summary>Checked again right before it's opened.</summary>
    public async Task<bool> IsWhole(string path)
    {
        await using var f = File.OpenRead(path);
        return Convert.ToHexString(await System.Security.Cryptography.SHA256.HashDataAsync(f)).Equals(Sha256, StringComparison.OrdinalIgnoreCase);
    }
}
