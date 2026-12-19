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
    public string ServerUrl { get; set; } = "http://192.168.1.234:8080";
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
                if (cfg != null) return cfg;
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