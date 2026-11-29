namespace StockPin.Services;

using System.Reflection;
using System.Text.Json;

public sealed record UpdateAsset(string Name, long Size, string Url, string? Digest);

public sealed record UpdateInfo(
    Version Version,
    string Tag,
    string ReleaseUrl,
    UpdateAsset? Full,
    UpdateAsset? Lite);

/// <summary>Checks the GitHub latest release (anonymous, once a day is plenty).</summary>
public static class UpdateService
{
    private const string LatestUrl = "https://api.github.com/repos/AchooLuv/StockPin/releases/latest";

    private static readonly HttpClient Http = CreateClient();

    public static Version CurrentVersion
        => Assembly.GetExecutingAssembly().GetName().Version ?? new Version(1, 0, 0);

    public static async Task<UpdateInfo?> CheckAsync(CancellationToken ct)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, LatestUrl);
            request.Headers.UserAgent.ParseAdd("StockPin-Updater");
            request.Headers.Accept.ParseAdd("application/vnd.github+json");

            using var response = await Http.SendAsync(request, HttpCompletionOption.ResponseContentRead, ct)
                .ConfigureAwait(false);
            if (!response.IsSuccessStatusCode) return null;

            await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
            var root = doc.RootElement;

            var tag = Str(root, "tag_name").Trim();
            var releaseUrl = Str(root, "html_url");
            if (tag.Length == 0 || !Version.TryParse(tag.TrimStart('v', 'V'), out var version)) return null;

            UpdateAsset? full = null, lite = null;
            if (root.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in assets.EnumerateArray())
                {
                    var name = Str(item, "name");
                    var url = Str(item, "browser_download_url");
                    if (name.Length == 0 || url.Length == 0) continue;

                    var asset = new UpdateAsset(
                        name,
                        item.TryGetProperty("size", out var size) && size.TryGetInt64(out var bytes) ? bytes : 0,
                        url,
                        Str(item, "digest"));

                    if (string.Equals(name, "StockPin.exe", StringComparison.OrdinalIgnoreCase)) full = asset;
                    else if (string.Equals(name, "StockPin-lite.exe", StringComparison.OrdinalIgnoreCase)) lite = asset;
                }
            }

            return new UpdateInfo(version, tag, releaseUrl, full, lite);
        }
        catch (OperationCanceledException)
        {
            return null;
        }
        catch (Exception ex)
        {
            Log.Warn("update check failed: " + ex.Message);
            return null;
        }
    }

    private static HttpClient CreateClient()
    {
        var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("StockPin-Updater");
        return http;
    }

    private static string Str(JsonElement element, string property)
        => element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? ""
            : "";
}
