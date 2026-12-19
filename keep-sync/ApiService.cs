using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace KeepSync;

public record ApiResult(
    bool Ok,
    int Status,
    JsonNode? Data,
    string? Error = null,
    bool NetworkError = false,
    bool AuthExpired = false);

/// <summary>keep-clone 서버 REST API 클라이언트. 세션 쿠키를 유지한다.</summary>
public class ApiService : IDisposable
{
    private CookieContainer _cookies = new();
    private HttpClient? _http;
    private Uri? _base;

    public string ServerUrl => _base?.ToString().TrimEnd('/') ?? "";
    public bool Configured => _http != null;

    public void Configure(string serverUrl, IEnumerable<CookieRec>? cookies = null)
    {
        var url = (serverUrl ?? "").Trim().TrimEnd('/');
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            throw new ArgumentException("서버 주소가 올바르지 않습니다 (http:// 또는 https://)");

        _base = uri;
        _cookies = new CookieContainer();
        if (cookies != null)
        {
            foreach (var c in cookies)
            {
                if (string.IsNullOrEmpty(c.Name)) continue;
                var cookie = new Cookie(c.Name, c.Value, c.Path, c.Domain)
                {
                    HttpOnly = c.HttpOnly,
                    Secure = c.Secure,
                };
                if (DateTime.TryParse(c.Expires, CultureInfo.InvariantCulture,
                        DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var exp))
                    cookie.Expires = exp;
                _cookies.Add(cookie);
            }
        }
        RebuildClient();
    }

    /// <summary>저장된 모든 세션 쿠키를 지우고 클라이언트를 다시 만든다 (로그아웃/서버 변경 시).</summary>
    public void ClearCookies()
    {
        _cookies = new CookieContainer();
        RebuildClient();
    }

    private void RebuildClient()
    {
        if (_base == null) return;
        _http?.Dispose();
        _http = new HttpClient(new HttpClientHandler
        {
            CookieContainer = _cookies,
            UseCookies = true,
            // 사설망/루프백 주소는 시스템 프록시를 우회한다 (공유기 프록시 설정에도 불구하고).
            UseProxy = !IsPrivateHost(_base.Host),
        })
        {
            BaseAddress = _base,
            Timeout = TimeSpan.FromSeconds(20),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("KeepSync/1.0");
    }

    internal static bool IsPrivateHost(string host)
    {
        if (host == "localhost" || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase))
            return true;
        if (System.Net.IPAddress.TryParse(host, out var ip))
        {
            if (System.Net.IPAddress.IsLoopback(ip)) return true;
            var bytes = ip.GetAddressBytes();
            if (bytes.Length == 4)
                return bytes[0] == 10 ||
                       (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31) ||
                       (bytes[0] == 192 && bytes[1] == 168);
        }
        return false;
    }

    public List<CookieRec> ExportCookies()
    {
        var list = new List<CookieRec>();
        if (_base == null) return list;
        foreach (Cookie c in _cookies.GetCookies(_base))
        {
            list.Add(new CookieRec
            {
                Name = c.Name,
                Value = c.Value,
                Domain = c.Domain,
                Path = c.Path,
                Expires = c.Expires == DateTime.MinValue ? null : c.Expires.ToString("o", CultureInfo.InvariantCulture),
                HttpOnly = c.HttpOnly,
                Secure = c.Secure,
            });
        }
        return list;
    }

    private async Task<ApiResult> SendAsync(HttpMethod method, string path, JsonNode? body = null)
    {
        if (_http == null) return new ApiResult(false, 0, null, "서버 주소가 설정되지 않았습니다");
        try
        {
            using var req = new HttpRequestMessage(method, path);
            if (body != null)
                req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var resp = await _http.SendAsync(req).ConfigureAwait(false);
            var text = await resp.Content.ReadAsStringAsync().ConfigureAwait(false);
            JsonNode? data = null;
            string? error = null;
            try
            {
                var parsed = JsonNode.Parse(text);
                if (parsed is JsonObject obj && obj.TryGetPropertyValue("error", out var errNode))
                {
                    error = errNode is JsonValue v1 && v1.TryGetValue<string>(out var s1)
                        ? s1
                        : errNode?["message"]?.GetValue<string>() ?? "요청 실패";
                }
                data = parsed;
            }
            catch
            {
                // JSON 이 아닌 응답이면 그대로 둔다.
            }
            if (!resp.IsSuccessStatusCode && error == null)
                error = $"서버 오류 (HTTP {resp.StatusCode})";
            return new ApiResult(resp.IsSuccessStatusCode, (int)resp.StatusCode, data, error,
                AuthExpired: resp.StatusCode == HttpStatusCode.Unauthorized);
        }
        catch (TaskCanceledException)
        {
            return new ApiResult(false, 0, null, "서버 응답 시간이 초과되었습니다", NetworkError: true);
        }
        catch (HttpRequestException)
        {
            return new ApiResult(false, 0, null, "서버에 연결할 수 없습니다", NetworkError: true);
        }
    }

    private static JsonObject Obj(params object?[] kv)
    {
        var o = new JsonObject();
        for (int i = 0; i + 1 < kv.Length; i += 2)
            o[(string)kv[i]!] = kv[i + 1] is JsonNode n ? n : JsonValue.Create(kv[i + 1]);
        return o;
    }

    // ------------------------------------------------------------ 인증
    /// <summary>/api/auth 응답으로 실제 로그인 여부를 판정한다.
    /// 서버는 세션 쿠키가 없어도 HTTP 200 과 {"authed":false} 를 반환하므로
    /// 상태 코드만으로는 로그인 여부를 알 수 없다.</summary>
    public static bool IsAuthed(ApiResult r) =>
        r.Ok && r.Data is JsonObject o &&
        o["authed"] is JsonValue v && v.TryGetValue<bool>(out var b) && b;

    public Task<ApiResult> ProbeAuthAsync() => SendAsync(HttpMethod.Get, "/api/auth");

    public async Task<ApiResult> LoginAsync(string username, string password)
    {
        var r = await SendAsync(HttpMethod.Post, "/api/login", Obj("username", username, "password", password));
        if (!r.Ok) return r;
        return await ProbeAuthAsync();
    }

    public Task<ApiResult> LogoutAsync() => SendAsync(HttpMethod.Post, "/api/logout");

    public Task<ApiResult> ChangePasswordAsync(string current, string next) =>
        SendAsync(HttpMethod.Put, "/api/me", Obj("current_password", current, "password", next));

    // ------------------------------------------------------------ 메모
    public Task<ApiResult> ListNotesAsync(string view) =>
        SendAsync(HttpMethod.Get, $"/api/notes?view={Uri.EscapeDataString(view)}");

    public Task<ApiResult> CreateNoteAsync(JsonObject payload) =>
        SendAsync(HttpMethod.Post, "/api/notes", payload);

    public Task<ApiResult> UpdateNoteAsync(string id, JsonObject payload) =>
        SendAsync(HttpMethod.Put, $"/api/notes/{Uri.EscapeDataString(id)}", payload);

    public Task<ApiResult> DeleteNoteAsync(string id) =>
        SendAsync(HttpMethod.Delete, $"/api/notes/{Uri.EscapeDataString(id)}");

    public Task<ApiResult> EmptyTrashAsync() => SendAsync(HttpMethod.Delete, "/api/trash");

    // ------------------------------------------------------------ 라벨
    public Task<ApiResult> ListLabelsAsync() => SendAsync(HttpMethod.Get, "/api/labels");

    public Task<ApiResult> CreateLabelAsync(string name) =>
        SendAsync(HttpMethod.Post, "/api/labels", Obj("name", name));

    public Task<ApiResult> DeleteLabelAsync(string id) =>
        SendAsync(HttpMethod.Delete, $"/api/labels/{Uri.EscapeDataString(id)}");

    public void Dispose() => _http?.Dispose();
}