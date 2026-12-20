using System.Security.Cryptography;
using System.Text;

namespace KeepSync;

internal static class Program
{
    /// <summary>두 번째 실행이 기존 인스턴스에게 "창을 앞으로" 요청할 때 쓰는 이벤트 이름.</summary>
    private const string ShowWindowEventName = "KeepSync_ShowFromSecondLaunch";

    [STAThread]
    private static void Main()
    {
        // 단일 인스턴스 강제
        using var mutex = new Mutex(true, "KeepSync_SingleInstance", out bool createdNew);
        if (!createdNew)
        {
            // 이미 실행 중: 메시지 상자를 띄우는 대신 기존 인스턴스에게 창을 앞으로 가져오라고 요청한다.
            try
            {
                using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
                showEvent.Set();
            }
            catch
            {
                MessageBox.Show("KeepSync가 이미 실행 중입니다.\n트레이 아이콘을 확인하세요.",
                    "KeepSync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            return;
        }

        ApplicationConfiguration.Initialize();
        var config = AppConfig.Load();
        using var api = new ApiService();
        using var store = new LocalStore(AppPaths.DbFile);
        using var engine = new SyncEngine(api, store);

        DebugLog.Info($"Main 시작: server={config.ServerUrl} cookies={config.Cookies.Count}");

        // 저장된 서버/쿠키 복원
        try { api.Configure(config.ServerUrl, config.Cookies); }
        catch (Exception ex) { DebugLog.Error("Configure 실패", ex); }

        // 첫 실행이거나 세션이 없으면 로그인
        if (!TryRestoreSession(api, config, store))
        {
            DebugLog.Info("세션 복원 실패 → 종료");
            return;
        }

        DebugLog.Info("Main: MainForm 실행");
        var form = new MainForm(config, api, store, engine);
        StartShowWindowListener(form);
        Application.Run(form);
        DebugLog.Info("Main: Application.Run 종료");
    }

    /// <summary>두 번째 실행의 "창 보여줘" 요청을 대기하다가 메인 창을 앞으로 가져오는 백그라운드 스레드.</summary>
    private static void StartShowWindowListener(MainForm form)
    {
        var thread = new Thread(() =>
        {
            using var showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
            while (true)
            {
                if (!showEvent.WaitOne(1000)) continue;
                try { form.BringToFrontFromSecondLaunch(); }
                catch { /* 창이 이미 종료된 경우 무시 */ }
            }
        })
        { IsBackground = true };
        thread.Start();
    }

    /// <summary>저장된 쿠키/비밀번호로 자동 로그인. 실패하면 로그인 창을 띄운다.</summary>
    private static bool TryRestoreSession(ApiService api, AppConfig config, LocalStore store)
    {
        // 1) 저장된 세션 쿠키 확인 (서버는 미로그인이어도 200 을 주므로 authed 필드로 판정한다)
        var probe = api.ProbeAuthAsync().GetAwaiter().GetResult();
        DebugLog.Info($"TryRestoreSession 프롭: ok={probe.Ok} authed={ApiService.IsAuthed(probe)} status={probe.Status} err={probe.Error ?? "-"}");
        if (ApiService.IsAuthed(probe)) return true;

        // 2) 기억된 비밀번호로 재로그인
        if (config.RememberPassword && config.Username.Length > 0 &&
            config.EncryptedPassword.Length > 0)
        {
            try
            {
                var pw = ProtectedData.Unprotect(Convert.FromBase64String(config.EncryptedPassword),
                    null, DataProtectionScope.CurrentUser);
                var r = api.LoginAsync(config.Username, Encoding.UTF8.GetString(pw))
                    .GetAwaiter().GetResult();
                if (r.Ok) { SaveSession(api, config); return true; }
            }
            catch { /* 복호화 실패 등은 수동 로그인으로 */ }
        }

        // 3) 수동 로그인 창
        using var dlg = new LoginForm(config);
        if (dlg.ShowDialog() != DialogResult.OK) return false;
        if (!SwitchServerIfChanged(api, dlg.ServerUrl))
        {
            MessageBox.Show("서버 주소가 올바르지 않습니다.", "KeepSync",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        var result = api.LoginAsync(dlg.Username, dlg.Password).GetAwaiter().GetResult();
        if (!result.Ok)
        {
            MessageBox.Show(result.Error ?? "로그인에 실패했습니다.", "KeepSync",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        ApplyLoginResult(api, config, dlg);
        return true;
    }

    /// <summary>로그인 창에서 입력한 서버 주소가 현재 클라이언트와 다르면 새 서버로 전환한다.</summary>
    public static bool SwitchServerIfChanged(ApiService api, string serverUrl)
    {
        if (string.Equals(serverUrl.TrimEnd('/'), api.ServerUrl.TrimEnd('/'),
                StringComparison.OrdinalIgnoreCase))
            return true;
        try { api.Configure(serverUrl, null); return true; }
        catch { return false; }
    }

    /// <summary>로그인 창 결과를 설정에 반영하고 세션 쿠키를 저장한다.</summary>
    public static void ApplyLoginResult(ApiService api, AppConfig config, LoginForm dlg)
    {
        config.ServerUrl = api.ServerUrl;
        config.Username = dlg.Remember ? dlg.Username : "";
        config.RememberPassword = dlg.Remember;
        config.EncryptedPassword = dlg.Remember
            ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(dlg.Password),
                null, DataProtectionScope.CurrentUser))
            : "";
        SaveSession(api, config);
    }

    public static void SaveSession(ApiService api, AppConfig config)
    {
        config.Cookies = api.ExportCookies();
        config.Save();
    }

    /// <summary>서버/계정 전환 감지: 로그인 응답의 사용자 id가 달라지면 캐시 초기화.</summary>
    public static void EnsureCacheForUser(ApiService api, AppConfig config, LocalStore store)
    {
        var r = api.ProbeAuthAsync().GetAwaiter().GetResult();
        DebugLog.Info($"EnsureCacheForUser 프롭: ok={r.Ok} authed={ApiService.IsAuthed(r)} status={r.Status}");
        if (!r.Ok) return;
        if (!ApiService.IsAuthed(r))
        {
            // 인증 전 상태: 메타를 덮어쓰지 않고 엔진의 재로그인 흐름에 맡긴다.
            DebugLog.Info("EnsureCacheForUser: 인증 안 됨 → 건너뜀");
            return;
        }
        // 서버는 user 객체 안에 id(숫자)를 넣는다.
        var idNode = r.Data?["user"]?["id"];
        var uid = idNode == null ? "" : idNode.ToString();
        var savedUid = store.MetaGet("uid");
        var savedServer = store.MetaGet("server");
        DebugLog.Info($"uid='{uid}' savedUid='{savedUid}' savedServer='{savedServer}'");
        if ((savedUid != null && savedUid != uid) || (savedServer != null && savedServer != config.ServerUrl))
        {
            DebugLog.Info("계정/서버 변경 → 캐시 초기화");
            store.WipeUserData();
        }
        store.MetaSet("uid", uid);
        store.MetaSet("server", config.ServerUrl);
    }
}
