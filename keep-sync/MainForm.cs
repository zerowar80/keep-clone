using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

namespace KeepSync;

/// <summary>내장 아이콘 (exe 리소스에서 로드, 실패하면 시스템 기본).</summary>
internal static class AppIcon
{
    private static Icon? _ico;
    public static Icon Ico => _ico ??= LoadIcon();

    private static Icon LoadIcon()
    {
        try
        {
            using var stream = typeof(AppIcon).Assembly.GetManifestResourceStream("KeepSync.icon.ico");
            if (stream != null) return new Icon(stream);
        }
        catch { }
        return SystemIcons.Application;
    }
}

/// <summary>메인 창: WebView2 UI + 트레이 아이콘 + 동기화 엔진 연결.</summary>
public class MainForm : Form
{
    private readonly AppConfig _config;
    private readonly ApiService _api;
    private readonly LocalStore _store;
    private readonly SyncEngine _engine;
    private readonly WebView2 _web;
    private readonly NotifyIcon _tray;
    private readonly System.Windows.Forms.Timer _pullTimer;
    private bool _allowClose;

    public MainForm(AppConfig config, ApiService api, LocalStore store, SyncEngine engine)
    {
        _config = config;
        _api = api;
        _store = store;
        _engine = engine;

        Text = "KeepSync";
        Icon = AppIcon.Ico;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(1000, 700);
        MinimumSize = new Size(420, 320);

        _web = new WebView2 { Dock = DockStyle.Fill };
        Controls.Add(_web);

        _engine.StatusLine += s => PostToJs("status", new { text = s });
        _engine.DataChanged += () => { BeginInvoke(PushState); };
        _engine.AuthExpired += () => { try { BeginInvoke(Relogin); } catch { } };

        _tray = new NotifyIcon
        {
            Icon = AppIcon.Ico,
            Text = "KeepSync",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu(),
        };
        _tray.DoubleClick += (_, _) => RestoreFromTray();

        // 주기적으로 백그라운드 동기화 (엔진 루프와 별개로 UI 폴백)
        _pullTimer = new System.Windows.Forms.Timer { Interval = Math.Max(10, config.SyncSeconds) * 1000 };
        _pullTimer.Tick += async (_, _) =>
        {
            try { await _engine.SyncOnceAsync(); }
            catch (Exception ex) { DebugLog.Error("폴백 동기화 예외", ex); }
        };

        FormClosing += OnFormClosing;
        Load += async (_, _) => await InitWebAsync();
    }

    private ContextMenuStrip BuildTrayMenu()
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("KeepSync 열기", null, (_, _) => RestoreFromTray());
        menu.Items.Add("지금 동기화", null, async (_, _) => { try { await _engine.SyncOnceAsync(); } catch { } });
        menu.Items.Add("설정", null, (_, _) => OpenSettings());
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("로그아웃", null, (_, _) => Logout());
        menu.Items.Add("종료", null, (_, _) => { _allowClose = true; Close(); });
        return menu;
    }

    private async Task InitWebAsync()
    {
        DebugLog.Info("InitWebAsync 시작");
        try
        {
            Directory.CreateDirectory(AppPaths.WebView2Dir);
            ExtractWebRoot();
            var env = await CoreWebView2Environment.CreateAsync(null, AppPaths.WebView2Dir);
            await _web.EnsureCoreWebView2Async(env);
            _web.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
            _web.CoreWebView2.Settings.IsStatusBarEnabled = false;
            _web.CoreWebView2.Settings.AreDevToolsEnabled = false;
            _web.CoreWebView2.WebMessageReceived += OnWebMessage;
            // 진단: 내비게이션 결과를 debug.log 로 남긴다. (JS 오류는 app.js 의 window.onerror 로 수집)
            _web.CoreWebView2.NavigationCompleted += (_, ev) =>
                DebugLog.Info($"NavigationCompleted: success={ev.IsSuccess} httpStatus={ev.HttpStatusCode} error={ev.WebErrorStatus}");
            _web.CoreWebView2.SetVirtualHostNameToFolderMapping(
                "keepsync.local", AppPaths.WwwRoot,
                CoreWebView2HostResourceAccessKind.DenyCors);
            _web.Source = new Uri("https://keepsync.local/index.html");
            DebugLog.Info("InitWebAsync: WebView2 준비 완료");
        }
        catch (Exception ex)
        {
            DebugLog.Error("InitWebAsync WebView2 실패", ex);
            MessageBox.Show(
                "화면을 불러오지 못했습니다. Microsoft Edge WebView2 런타임이 필요할 수 있습니다.\n\n" +
                "브라우저에서 다음 주소로 접속하세요: " + _config.ServerUrl + "\n\n" + ex.Message,
                "KeepSync", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            _allowClose = true;
            Close();
            return;
        }

        try
        {
            DebugLog.Info("InitWebAsync: EnsureCacheForUser 시작");
            Program.EnsureCacheForUser(_api, _config, _store);
            DebugLog.Info("InitWebAsync: 엔진 시작");
            _engine.Start(_config.SyncSeconds);
            _pullTimer.Start();
            PushState();
            DebugLog.Info("InitWebAsync: 최초 SyncOnce 시작");
            await _engine.SyncOnceAsync();
            DebugLog.Info("InitWebAsync: 최초 SyncOnce 끝");
        }
        catch (Exception ex)
        {
            DebugLog.Error("InitWebAsync 후속 단계 예외", ex);
        }
    }

    /// <summary>임베드된 wwwroot 를 앱 데이터 폴더에 풀어 가상 호스트로 서빙한다.</summary>
    private static void ExtractWebRoot()
    {
        Directory.CreateDirectory(AppPaths.WwwRoot);
        var asm = typeof(MainForm).Assembly;
        foreach (var name in asm.GetManifestResourceNames()
                     .Where(n => n.StartsWith("KeepSync.wwwroot@", StringComparison.Ordinal)))
        {
            var rel = name["KeepSync.wwwroot@".Length..]
                .Replace('\\', Path.DirectorySeparatorChar)
                .Replace('/', Path.DirectorySeparatorChar);
            var target = Path.Combine(AppPaths.WwwRoot, rel);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var src = asm.GetManifestResourceStream(name)!;
            using var dst = File.Create(target);
            src.CopyTo(dst);
        }
    }

    // ------------------------------------------------------------ JS 브리지
    private void PostToJs(string type, object payload)
    {
        // 동기화 엔진 이벤트는 UI 스레드가 아닌 스레드에서 발생할 수 있다.
        // CoreWebView2 접근은 UI 스레드에서만 가능하므로 항상 마샬링한다.
        if (IsDisposed) return;
        try
        {
            if (InvokeRequired)
            {
                BeginInvoke(() => PostToJs(type, payload));
                return;
            }
        }
        catch { return; } // 핸들 미생성 등: 이번 메시지는 버린다.

        if (_web.CoreWebView2 == null) return;
        try
        {
            var json = System.Text.Json.JsonSerializer.Serialize(
                new { type, data = payload }, JsonOpts.ForJs);
            _web.CoreWebView2.PostWebMessageAsJson(json);
        }
        catch { }
    }

    private void PushState()
    {
        var notes = _store.AllNotes();
        var labels = _store.AllLabels();
        PostToJs("state", new
        {
            notes = notes.Select(LocalStore.NoteToJson).ToList(),
            labels = labels.Select(l => new { id = l.Id, name = l.Name }).ToList(),
            server = _api.ServerUrl,
            pending = _store.CountPending(),
        });
    }

    private async void OnWebMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            var cmd = root.TryGetProperty("cmd", out var c) ? c.GetString() : "";
            // 진단: UI 에서 들어온 모든 명령을 남긴다.
            DebugLog.Info($"WebMessage 수신: cmd={cmd}");
            switch (cmd)
            {
                case "ready":
                    PushState();
                    break;
                case "create":
                    await HandleCreateAsync(root);
                    break;
                case "update":
                    await HandleUpdateAsync(root);
                    break;
                case "trash":
                    var tid = root.GetProperty("id").GetString() ?? "";
                    if (_store.TrashLocal(tid)) await _engine.SyncOnceAsync();
                    PushState();
                    break;
                case "restore":
                    var rid = root.GetProperty("id").GetString() ?? "";
                    if (_store.RestoreLocal(rid)) await _engine.SyncOnceAsync();
                    PushState();
                    break;
                case "permaDelete":
                    var pid = root.GetProperty("id").GetString() ?? "";
                    if (_store.PermaDeleteLocal(pid)) await _engine.SyncOnceAsync();
                    PushState();
                    break;
                case "emptyTrash":
                    await EmptyTrashAsync();
                    break;
                case "labelCreate":
                    await LabelCreateAsync(root);
                    break;
                case "labelDelete":
                    await LabelDeleteAsync(root);
                    break;
                case "syncNow":
                    await _engine.SyncOnceAsync();
                    PushState();
                    break;
                case "getImage":
                    await HandleGetImageAsync(root);
                    break;
                case "logout":
                    Logout();
                    break;
                case "openSettings":
                    OpenSettings();
                    break;
                case "jsError":
                    // app.js 의 window.onerror 에서 넘어온 JS 오류 기록
                    var jm = root.TryGetProperty("message", out var jmm) ? jmm.GetString() ?? "" : "";
                    var jf = root.TryGetProperty("file", out var jff) ? jff.GetString() ?? "" : "";
                    var jl = root.TryGetProperty("line", out var jll) ? jll.GetInt32() : 0;
                    DebugLog.Error($"JS 오류: {jm} ({jf}:{jl})");
                    break;
            }
        }
        catch (Exception ex)
        {
            PostToJs("toast", new { text = "요청 처리 실패: " + ex.Message });
        }
    }

    private async Task HandleCreateAsync(System.Text.Json.JsonElement root)
    {
        var title = root.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        var content = root.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
        var type = root.TryGetProperty("type", out var ty) ? ty.GetString() ?? "text" : "text";
        var items = root.TryGetProperty("items", out var it) ? it.GetRawText() : "[]";
        var color = root.TryGetProperty("color", out var co) ? co.GetString() ?? "default" : "default";
        var labels = root.TryGetProperty("labels", out var la) ? la.GetRawText() : "[]";
        var size = root.TryGetProperty("size", out var sz) && sz.GetBoolean() ? 1 : 0;
        _store.CreateLocal(title, content, type, items, color, labels, Guid.NewGuid().ToString("N"), size);
        await _engine.SyncOnceAsync();
        PushState();
    }

    private async Task HandleUpdateAsync(System.Text.Json.JsonElement root)
    {
        var id = root.GetProperty("id").GetString() ?? "";
        var title = root.TryGetProperty("title", out var t) ? t.GetString() ?? "" : "";
        var content = root.TryGetProperty("content", out var c) ? c.GetString() ?? "" : "";
        var type = root.TryGetProperty("type", out var ty) ? ty.GetString() ?? "text" : "text";
        var items = root.TryGetProperty("items", out var it) ? it.GetRawText() : "[]";
        var color = root.TryGetProperty("color", out var co) ? co.GetString() ?? "default" : "default";
        var labels = root.TryGetProperty("labels", out var la) ? la.GetRawText() : "[]";
        var pinned = root.TryGetProperty("pinned", out var p) && p.GetBoolean() ? 1 : 0;
        var archived = root.TryGetProperty("archived", out var a) && a.GetBoolean() ? 1 : 0;
        var size = root.TryGetProperty("size", out var sz) && sz.GetBoolean() ? 1 : 0;
        var session = root.TryGetProperty("session", out var s) ? s.GetString() ?? "" : "";
        if (_store.ModifyLocal(id, title, content, type, items, color, labels, pinned, archived, size, session))
        {
            await _engine.SyncOnceAsync();
            PushState();
        }
        else
        {
            PostToJs("toast", new { text = "이 메모는 현재 편집할 수 없습니다." });
            PushState();
        }
    }

    private async Task EmptyTrashAsync()
    {
        var r = await _api.EmptyTrashAsync();
        if (r.Ok)
        {
            foreach (var n in _store.AllNotes().Where(n => n.Trashed != 0 && !n.IsLocal))
            {
                _store.DeleteRow(n.Id);
                _store.AddTombstone(n.Id);
            }
            PushState();
        }
        else PostToJs("toast", new { text = "휴지통 비우기 실패: " + r.Error });
    }

    private async Task LabelCreateAsync(System.Text.Json.JsonElement root)
    {
        var name = root.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
        if (name.Length == 0) return;
        var r = await _api.CreateLabelAsync(name);
        if (r.Ok) await _engine.SyncOnceAsync();
        else PostToJs("toast", new { text = "라벨 생성 실패: " + r.Error });
        PushState();
    }

    private async Task LabelDeleteAsync(System.Text.Json.JsonElement root)
    {
        var id = root.GetProperty("id").GetString() ?? "";
        var r = await _api.DeleteLabelAsync(id);
        if (r.Ok) await _engine.SyncOnceAsync();
        else PostToJs("toast", new { text = "라벨 삭제 실패: " + r.Error });
        PushState();
    }

    /// <summary>서버 이미지를 쿠키 인증용 HttpClient 로 가져와 data URL 로 전달한다.</summary>
    private async Task HandleGetImageAsync(System.Text.Json.JsonElement root)
    {
        var src = root.TryGetProperty("src", out var s) ? s.GetString() ?? "" : "";
        if (!src.StartsWith("/uploads/", StringComparison.Ordinal)) return;
        try
        {
            var full = _config.ServerUrl.TrimEnd('/') + src;
            using var http = new HttpClient(new HttpClientHandler
            {
                // 사설망 주소는 시스템 프록시를 우회한다.
                UseProxy = !ApiService.IsPrivateHost(new Uri(full).Host),
            })
            { Timeout = TimeSpan.FromSeconds(20) };
            if (_config.Cookies.Count > 0)
                http.DefaultRequestHeaders.TryAddWithoutValidation("Cookie",
                    string.Join("; ", _config.Cookies.Select(c => $"{c.Name}={c.Value}")));
            var bytes = await http.GetByteArrayAsync(full);
            var ext = Path.GetExtension(src).TrimStart('.').ToLowerInvariant();
            var mime = ext switch { "png" => "image/png", "gif" => "image/gif", "webp" => "image/webp",
                _ => "image/jpeg" };
            PostToJs("image", new
            {
                src,
                dataUrl = $"data:{mime};base64,{Convert.ToBase64String(bytes)}",
            });
        }
        catch
        {
            PostToJs("image", new { src, dataUrl = "" });
        }
    }

    // ------------------------------------------------------------ 트레이 동작
    private void OnFormClosing(object? sender, FormClosingEventArgs e)
    {
        if (_allowClose)
        {
            _tray.Visible = false;
            _pullTimer.Stop();
            _engine.Stop();
            return;
        }
        e.Cancel = true;
        HideToTray();
    }

    private void HideToTray()
    {
        ShowInTaskbar = false;
        Hide();
        _tray.ShowBalloonTip(1500, "KeepSync", "트레이에서 계속 실행 중입니다.",
            ToolTipIcon.Info);
    }

    private void RestoreFromTray()
    {
        Show();
        ShowInTaskbar = true;
        WindowState = FormWindowState.Normal;
        Activate();
    }

    /// <summary>두 번째 실행 요청이 도착하면 호출: 감춰진/최소화된 창을 앞으로 가져온다.</summary>
    public void BringToFrontFromSecondLaunch()
    {
        if (IsDisposed) return;
        if (InvokeRequired)
        {
            BeginInvoke(new Action(BringToFrontFromSecondLaunch));
            return;
        }
        RestoreFromTray();
        // Activate 만으로는 뒤처진 창이 있을 수 있어 TopMost 를 켰다 껐다 한다.
        TopMost = true;
        TopMost = false;
        Activate();
    }

    private void Logout()
    {
        try { _api.LogoutAsync().GetAwaiter().GetResult(); } catch { }
        _config.Cookies = [];
        _config.Save();
        _store.WipeUserData();
        _allowClose = true;
        Close();
        // 다시 로그인 화면으로
        Application.Restart();
    }

    private bool _reloginPending;

    private void Relogin()
    {
        if (_reloginPending || IsDisposed) return;
        _reloginPending = true;
        _ = ReloginAsync();
    }

    private bool _settingsPending;

    private void OpenSettings()
    {
        if (_settingsPending || IsDisposed) return;
        _settingsPending = true;
        RestoreFromTray();
        _ = OpenSettingsAsync();
    }

    /// <summary>설정 창을 열고 닫힌 뒤 결과를 적용한다. 창이 열려 있는 동안 동기화는 멈춘다.</summary>
    private async Task OpenSettingsAsync()
    {
        DebugLog.Info("설정: 설정 창 열기");
        _engine.Stop();
        _pullTimer.Stop();
        try
        {
            using var dlg = new SettingsForm(_config, _api);
            dlg.ShowDialog(this);
            await ApplySettingsResultAsync(dlg);
        }
        catch (Exception ex) { DebugLog.Error("설정 창 예외", ex); }
        finally
        {
            _settingsPending = false;
            PushState();
            _engine.Start(_config.SyncSeconds);
            _pullTimer.Start();
            try { await _engine.SyncOnceAsync(); }
            catch (Exception ex) { DebugLog.Error("설정 후 동기화 예외", ex); }
            PushState();
        }
    }

    /// <summary>설정 창이 남긴 결과(서버 전환/재동기화/동기화 주기)를 반영한다.</summary>
    private async Task ApplySettingsResultAsync(SettingsForm dlg)
    {
        if (dlg.NewInterval > 0 && dlg.NewInterval != _config.SyncSeconds)
        {
            _config.SyncSeconds = dlg.NewInterval;
            _pullTimer.Interval = Math.Max(10, dlg.NewInterval) * 1000;
            _config.Save();
            DebugLog.Info($"설정: 동기화 주기 {dlg.NewInterval}초로 변경");
        }

        if (dlg.ServerSwitched)
        {
            // 회원가입/계정 만들기로 전환 완료: 새 세션이 이미 활성화되어 있다.
            Program.EnsureCacheForUser(_api, _config, _store);
            PostToJs("toast", new { text = "서버 전환이 완료되었습니다." });
            return;
        }

        if (dlg.NeedsLoginAfterSwitch)
        {
            // 기존 계정이 있는 서버로 전환: 로그인 창을 띄운다. 취소/실패하면 원래 서버로 되돌린다.
            var oldUrl = dlg.OldServerUrl ?? _config.ServerUrl;
            var oldCookies = dlg.OldCookies ?? _config.Cookies;
            _config.ServerUrl = dlg.NewServerUrl ?? _config.ServerUrl; // 로그인 창에 새 주소 미리 채움
            bool ok = false;
            try
            {
                using var f = new LoginForm(_config);
                if (f.ShowDialog(this) == DialogResult.OK)
                {
                    if (!Program.SwitchServerIfChanged(_api, f.ServerUrl))
                        MessageBox.Show("서버 주소가 올바르지 않습니다.", "KeepSync",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    else
                    {
                        var r = await _api.LoginAsync(f.Username, f.Password);
                        if (r.Ok) { Program.ApplyLoginResult(_api, _config, f); ok = true; }
                        else
                            MessageBox.Show(r.Error ?? "로그인에 실패했습니다.", "KeepSync",
                                MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }
            }
            catch (Exception ex) { DebugLog.Error("설정 전환 후 로그인 예외", ex); }

            if (ok)
            {
                Program.EnsureCacheForUser(_api, _config, _store);
                PostToJs("toast", new { text = "서버 전환이 완료되었습니다." });
            }
            else
            {
                DebugLog.Info("설정: 전환/로그인 취소 또는 실패 → " + oldUrl + " 복원");
                try { _api.Configure(oldUrl, oldCookies); } catch { }
                _config.ServerUrl = oldUrl;
                _config.Cookies = oldCookies;
                _config.Save();
            }
        }

        if (dlg.FullResyncRequested)
        {
            // 복원으로 서버 데이터가 전부 바뀌었다: 로컬 캐시를 지우고 전체 다시 가져온다.
            _store.WipeUserData();
            Program.EnsureCacheForUser(_api, _config, _store);
            PostToJs("toast", new { text = "복원 완료. 전체 데이터를 다시 가져옵니다." });
        }
    }

    /// <summary>세션 만료 시 앱을 재시작하지 않고 이 앱 안에서 로그인 창을 다시 띄운다.</summary>
    private async Task ReloginAsync()
    {
        DebugLog.Info("Relogin: 세션 만료 → 로그인 창 표시");
        _engine.Stop();
        _pullTimer.Stop();
        bool resume = false;
        try
        {
            using var dlg = new LoginForm(_config);
            if (dlg.ShowDialog(this) == DialogResult.OK)
            {
                if (!Program.SwitchServerIfChanged(_api, dlg.ServerUrl))
                {
                    MessageBox.Show("서버 주소가 올바르지 않습니다.", "KeepSync",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
                else
                {
                    var r = await _api.LoginAsync(dlg.Username, dlg.Password);
                    if (r.Ok)
                    {
                        Program.ApplyLoginResult(_api, _config, dlg);
                        Program.EnsureCacheForUser(_api, _config, _store);
                        resume = true;
                    }
                    else
                        MessageBox.Show(r.Error ?? "로그인에 실패했습니다.", "KeepSync",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }
        catch (Exception ex) { DebugLog.Error("Relogin 예외", ex); }
        finally
        {
            _reloginPending = false;
            if (resume)
            {
                PushState();
                _engine.Start(_config.SyncSeconds);
                _pullTimer.Start();
                try { await _engine.SyncOnceAsync(); }
                catch (Exception ex) { DebugLog.Error("재로그인 후 동기화 예외", ex); }
                PushState();
            }
            else
            {
                PostToJs("status", new
                {
                    text = "로그인이 필요합니다. 트레이 메뉴의 '지금 동기화'로 다시 시도할 수 있습니다.",
                });
            }
        }
    }
}
