namespace KeepSync;

/// <summary>디버깅용 파일 로거. %APPDATA%\KeepSync\debug.log 에 남긴다.</summary>
public static class DebugLog
{
    private static readonly object Gate = new();
    private static string? _path;

    private static string PathFile
    {
        get
        {
            if (_path == null)
            {
                try
                {
                    Directory.CreateDirectory(AppPaths.DataDir);
                    _path = System.IO.Path.Combine(AppPaths.DataDir, "debug.log");
                }
                catch { _path = ""; }
            }
            return _path;
        }
    }

    public static void Info(string msg) => Write("INFO", msg);
    public static void Error(string msg, Exception? ex = null) =>
        Write("ERR", msg + (ex == null ? "" : " | " + ex.GetType().Name + ": " + ex.Message + Environment.NewLine + ex.StackTrace));

    private static void Write(string level, string msg)
    {
        try
        {
            if (string.IsNullOrEmpty(PathFile)) return;
            lock (Gate)
            {
                // 512KB를 넘으면 새로 시작한다 (무한 증가 방지).
                var fi = new FileInfo(PathFile);
                if (fi.Exists && fi.Length > 512 * 1024) fi.Delete();
                File.AppendAllText(PathFile,
                    $"{DateTime.Now:HH:mm:ss.fff} [{level}] {msg}{Environment.NewLine}");
            }
        }
        catch { /* 로깅 실패는 무시 */ }
    }
}
