using System.Text.Json.Serialization;

namespace KeepSync;

/// <summary>앱 데이터 경로 ( %APPDATA%\KeepSync ).</summary>
public static class AppPaths
{
    public static string DataDir =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "KeepSync");

    public static string ConfigFile => Path.Combine(DataDir, "config.json");
    public static string DbFile => Path.Combine(DataDir, "keep-sync.db");
    public static string WwwRoot => Path.Combine(DataDir, "wwwroot");
    public static string WebView2Dir => Path.Combine(DataDir, "webview2");
}

public class CookieRec
{
    public string Name { get; set; } = "";
    public string Value { get; set; } = "";
    public string Domain { get; set; } = "";
    public string Path { get; set; } = "/";
    public string? Expires { get; set; }
    public bool HttpOnly { get; set; }
    public bool Secure { get; set; }
}

/// <summary>사용자 설정. config.json 으로 저장된다.</summary>
public class AppConfig
{
    /// <summary>기본 서버 주소. 서버가 Tailscale 전용으로 전환되어 tailnet 주소로 접속한다.</summary>
    public const string DefaultServerUrl = "https://keep.taila338ea.ts.net";

    /// <summary>과거 LAN 기본 주소. 이 값이면 새 기본 주소로 자동 마이그레이션한다.</summary>
    private const string LegacyLanUrl = "http://192.168.1.234:8080";

    public string ServerUrl { get; set; } = DefaultServerUrl;
    public bool RememberPassword { get; set; } = true;
    public string Username { get; set; } = "";
    /// <summary>DPAPI(현재 사용자)로 암호화된 비밀번호. rememberPassword=true 일 때만 채워진다.</summary>
    public string EncryptedPassword { get; set; } = "";
    public List<CookieRec> Cookies { get; set; } = [];
    public int SyncSeconds { get; set; } = 60;

    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(AppPaths.ConfigFile))
            {
                var cfg = System.Text.Json.JsonSerializer.Deserialize<AppConfig>(
                    File.ReadAllText(AppPaths.ConfigFile), JsonOpts.Default);
                if (cfg != null)
                {
                    // 옛 LAN 기본 주소에 머무르는 설치만 Tailscale 주소로 옮긴다.
                    // 사용자가 직접 입력한 주소는 건드리지 않는다.
                    if (string.Equals(cfg.ServerUrl, LegacyLanUrl, StringComparison.OrdinalIgnoreCase))
                        cfg.ServerUrl = DefaultServerUrl;
                    return cfg;
                }
            }
        }
        catch
        {
            // 설정 파일이 깨졌으면 기본값으로 시작한다.
        }
        return new AppConfig();
    }

    public void Save()
    {
        Directory.CreateDirectory(AppPaths.DataDir);
        File.WriteAllText(AppPaths.ConfigFile,
            System.Text.Json.JsonSerializer.Serialize(this, JsonOpts.Default));
    }
}

public static class JsonOpts
{
    /// <summary>서버/로컬 저장용: camelCase, 들여쓰기 없음.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions Default = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>JS 로 내보낼 때: 항상 모든 필드 포함.</summary>
    public static readonly System.Text.Json.JsonSerializerOptions ForJs = new()
    {
        PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never,
        WriteIndented = false,
    };
}