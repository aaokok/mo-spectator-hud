using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using MoHud.Contracts;

namespace MoHud.Server.Services;

/// <summary>
/// GitHub Releases 只读更新检查服务（不自动下载/安装，30 秒缓存，响应上限 256 KB）。
/// </summary>
public sealed class UpdateCheckService : IDisposable
{
    public const string DefaultRepo = "aaokok/mo-spectator-hud";
    public const int MaxBodyBytes = 256 * 1024;
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(30);

    private readonly string _repo;
    private readonly string _currentVersion;
    private readonly HttpClient _http;
    private readonly bool _ownsHttp;
    private readonly object _cacheLock = new();
    private UpdateCheckResult? _cachedResult;
    private DateTimeOffset _cachedAtUtc;

    public UpdateCheckService(
        string? currentVersion = null,
        string repo = DefaultRepo,
        HttpClient? httpClient = null)
    {
        _currentVersion = string.IsNullOrWhiteSpace(currentVersion) ? AppVersion.Current : currentVersion.Trim();
        _repo = string.IsNullOrWhiteSpace(repo) ? DefaultRepo : repo.Trim();
        if (httpClient is not null)
        {
            _http = httpClient;
            _ownsHttp = false;
        }
        else
        {
            _http = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
            _ownsHttp = true;
        }
    }

    public async Task<UpdateCheckResult> CheckAsync(bool force = false, CancellationToken ct = default)
    {
        if (!force)
        {
            lock (_cacheLock)
            {
                if (_cachedResult is not null && DateTimeOffset.UtcNow - _cachedAtUtc < CacheDuration)
                {
                    return _cachedResult with { Cached = true };
                }
            }
        }

        UpdateCheckResult fresh = await FetchLatestAsync(ct).ConfigureAwait(false);
        if (fresh.Ok)
        {
            lock (_cacheLock)
            {
                _cachedResult = fresh;
                _cachedAtUtc = DateTimeOffset.UtcNow;
            }
        }
        return fresh;
    }

    private async Task<UpdateCheckResult> FetchLatestAsync(CancellationToken ct)
    {
        string endpoint = $"https://api.github.com/repos/{_repo}/releases/latest";
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, endpoint);
            req.Headers.UserAgent.Clear();
            req.Headers.UserAgent.Add(new ProductInfoHeaderValue("mo-spectator-hud", SanitizeUaVersion(_currentVersion)));
            req.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            req.Headers.TryAddWithoutValidation("X-GitHub-Api-Version", "2022-11-28");

            using var resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (resp.StatusCode is HttpStatusCode.Forbidden or (HttpStatusCode)429)
                return Fail("GitHub 接口限流，请稍后再试");
            if (resp.StatusCode == HttpStatusCode.NotFound)
                return Fail("该仓库暂无已发布的 Release");
            if (!resp.IsSuccessStatusCode)
                return Fail($"GitHub 返回 HTTP {(int)resp.StatusCode}");

            string body = await ReadBoundedStringAsync(resp.Content, MaxBodyBytes, ct).ConfigureAwait(false);
            return ParseReleaseJson(body, _currentVersion, _repo);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return Fail("连接 GitHub 超时，请检查网络或代理设置");
        }
        catch (InvalidDataException ex)
        {
            return Fail(ex.Message);
        }
        catch (HttpRequestException ex)
        {
            return Fail($"无法连接 GitHub：{ex.Message}");
        }
        catch (Exception ex)
        {
            return Fail($"检查更新失败：{ex.Message}");
        }
    }

    public static UpdateCheckResult ParseReleaseJson(string body, string currentVersion, string repo = DefaultRepo)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                return Fail(currentVersion, "GitHub 响应格式无效");

            string tag = root.TryGetProperty("tag_name", out var tagEl) && tagEl.ValueKind == JsonValueKind.String
                ? (tagEl.GetString() ?? "").Trim()
                : "";
            if (string.IsNullOrEmpty(tag))
                return Fail(currentVersion, "GitHub 响应缺少 tag_name");

            string rawUrl = root.TryGetProperty("html_url", out var urlEl) && urlEl.ValueKind == JsonValueKind.String
                ? (urlEl.GetString() ?? "").Trim()
                : "";
            string safeUrl = IsTrustedReleaseUrl(rawUrl, repo)
                ? rawUrl
                : $"https://github.com/{repo}/releases";

            string publishedAt = root.TryGetProperty("published_at", out var pubEl) && pubEl.ValueKind == JsonValueKind.String
                ? (pubEl.GetString() ?? "").Trim()
                : "";

            string notes = root.TryGetProperty("body", out var bodyEl) && bodyEl.ValueKind == JsonValueKind.String
                ? (bodyEl.GetString() ?? "")
                : "";
            if (notes.Length > 1200) notes = notes[..1200] + "\n…";

            bool prerelease = root.TryGetProperty("prerelease", out var preEl) && preEl.ValueKind == JsonValueKind.True;
            bool? newer = IsNewer(currentVersion, tag);
            if (newer is null)
                return Fail(currentVersion, $"无法识别远端版本号：{tag}");

            return new UpdateCheckResult(
                Ok: true,
                CurrentVersion: currentVersion,
                LatestVersion: tag.TrimStart('v', 'V'),
                HasUpdate: newer.Value,
                Url: safeUrl,
                PublishedAt: publishedAt,
                Notes: notes,
                Prerelease: prerelease,
                Cached: false,
                Error: "");
        }
        catch (JsonException ex)
        {
            return Fail(currentVersion, $"GitHub 响应解析失败：{ex.Message}");
        }
    }

    /// <summary>
    /// 语义化版本对比（支持可选 v 前缀与预发布后缀：1.0.0-alpha &lt; 1.0.0）。
    /// </summary>
    public static bool? IsNewer(string local, string latest)
    {
        if (!TryParseSemVer(local, out var a) || !TryParseSemVer(latest, out var b))
            return null;
        return b.CompareTo(a) > 0;
    }

    private readonly record struct SemVer(int Major, int Minor, int Patch, string PreRelease) : IComparable<SemVer>
    {
        public int CompareTo(SemVer other)
        {
            int c = Major.CompareTo(other.Major);
            if (c != 0) return c;
            c = Minor.CompareTo(other.Minor);
            if (c != 0) return c;
            c = Patch.CompareTo(other.Patch);
            if (c != 0) return c;

            bool aPre = !string.IsNullOrEmpty(PreRelease);
            bool bPre = !string.IsNullOrEmpty(other.PreRelease);
            if (!aPre && !bPre) return 0;
            if (!aPre) return 1;  // 正式版 > 预发布
            if (!bPre) return -1;
            return string.Compare(PreRelease, other.PreRelease, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static bool TryParseSemVer(string raw, out SemVer version)
    {
        version = default;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        string s = raw.Trim();
        if (s.StartsWith('v') || s.StartsWith('V')) s = s[1..];
        int plus = s.IndexOf('+');
        if (plus >= 0) s = s[..plus];

        string pre = "";
        int dash = s.IndexOf('-');
        if (dash >= 0)
        {
            pre = s[(dash + 1)..];
            s = s[..dash];
        }

        string[] parts = s.Split('.');
        if (parts.Length is < 2 or > 3) return false;
        if (!int.TryParse(parts[0], out int major) || major < 0) return false;
        if (!int.TryParse(parts[1], out int minor) || minor < 0) return false;
        int patch = 0;
        if (parts.Length == 3 && (!int.TryParse(parts[2], out patch) || patch < 0)) return false;

        version = new SemVer(major, minor, patch, pre);
        return true;
    }

    private static bool IsTrustedReleaseUrl(string url, string repo)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase)) return false;
        return uri.AbsolutePath.StartsWith($"/{repo}/", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> ReadBoundedStringAsync(HttpContent content, int maxBytes, CancellationToken ct)
    {
        if (content.Headers.ContentLength is long cl && cl > maxBytes)
            throw new InvalidDataException($"GitHub 响应超过 {maxBytes / 1024} KB，已中止");

        await using var stream = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        byte[] buffer = new byte[8192];
        int total = 0;
        while (true)
        {
            int n = await stream.ReadAsync(buffer, ct).ConfigureAwait(false);
            if (n == 0) break;
            total += n;
            if (total > maxBytes)
                throw new InvalidDataException($"GitHub 响应超过 {maxBytes / 1024} KB，已中止");
            ms.Write(buffer, 0, n);
        }
        return Encoding.UTF8.GetString(ms.GetBuffer(), 0, (int)ms.Length);
    }

    private static string SanitizeUaVersion(string v)
    {
        var sb = new StringBuilder(v.Length);
        foreach (char ch in v)
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_') sb.Append(ch);
        }
        return sb.Length > 0 ? sb.ToString() : "1.0.0";
    }

    private UpdateCheckResult Fail(string error) => Fail(_currentVersion, error);

    private static UpdateCheckResult Fail(string currentVersion, string error) =>
        new(Ok: false, CurrentVersion: currentVersion, Error: error);

    public void Dispose()
    {
        if (_ownsHttp) _http.Dispose();
    }
}
