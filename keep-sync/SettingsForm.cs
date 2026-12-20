using System.Diagnostics;
using System.Text.Json.Nodes;

namespace KeepSync;

/// <summary>설정 창: 서버 / 계정 / 사용자 관리 / 백업·복원 / 앱.
/// 웹 버전의 설정 패널과 동일한 기능을 제공한다.
/// 모달로 열린 뒤 MainForm 는 결과 프로퍼티를 읽어서 후속 처리한다.</summary>
public class SettingsForm : Form
{
    private readonly AppConfig _config;
    private readonly ApiService _api;

    // ---- 창이 닫힌 후 MainForm 가 읽는 결과 ----
    /// <summary>새 서버로 전환하고 가입/계정 만들기에 성공했다 (새 세션이 활성화됨).</summary>
    public bool ServerSwitched { get; private set; }
    /// <summary>새 서버로 전환해야 하지만 로그인이 필요하다. MainForm 가 로그인 창을 띄운다.</summary>
    public bool NeedsLoginAfterSwitch { get; private set; }
    public string? NewServerUrl { get; private set; }
    /// <summary>로그인을 취소했을 때 되돌릴 원래 서버 주소/쿠키.</summary>
    public string? OldServerUrl { get; private set; }
    public List<CookieRec>? OldCookies { get; private set; }
    /// <summary>동기화 주기의 새 값(초). -1 이면 변경 없음.</summary>
    public int NewInterval { get; private set; } = -1;
    /// <summary>백업 복원으로 서버 데이터가 전부 바뀌었다 → 로컬 캐시를 지우고 전체 재동기화.</summary>
    public bool FullResyncRequested { get; private set; }
    /// <summary>테이크아웃 가져오기로 서버 데이터가 늘어났다 → 일반 동기화 1회.</summary>
    public bool ResyncRequested { get; private set; }

    // 현재 세션 정보 (/api/auth 로 채워진다)
    private int _myId;
    private string _myName = "";
    private bool _myAdmin;
    private string _notifyUrl = "";
    private bool _userWebhook;
    private bool _defaultWebhook;

    private TabControl _tabs = null!;
    private TabPage _tabServer = null!, _tabAccount = null!, _tabApp = null!;
    private TabPage? _tabUsers, _tabBackup;

    public SettingsForm(AppConfig config, ApiService api)
    {
        _config = config;
        _api = api;

        Text = "KeepSync 설정";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(664, 548);
        Font = new Font("Segoe UI", 9F);
        Icon = AppIcon.Ico;

        _tabs = new TabControl { Location = new Point(8, 8), Size = new Size(648, 532) };
        _tabServer = new TabPage("서버");
        _tabAccount = new TabPage("계정");
        _tabUsers = new TabPage("사용자 관리");
        _tabBackup = new TabPage("백업 · 복원");
        _tabApp = new TabPage("앱");
        _tabs.TabPages.Add(_tabServer);
        _tabs.TabPages.Add(_tabAccount);
        _tabs.TabPages.Add(_tabUsers);
        _tabs.TabPages.Add(_tabBackup);
        _tabs.TabPages.Add(_tabApp);
        Controls.Add(_tabs);

        BuildServerTab();
        BuildAccountTab();
        BuildUsersTab();
        BuildBackupTab();
        BuildAppTab();

        Load += async (_, _) => await LoadAuthAsync();
    }

    // ------------------------------------------------------------ 공통 헬퍼
    private static Label Lbl(string text, int x, int y) =>
        new() { Text = text, Location = new Point(x, y), AutoSize = true };

    private static Label Wrap(string text, int x, int y, int w, int h) =>
        new() { Text = text, Location = new Point(x, y), Size = new Size(w, h), AutoSize = false };

    private static TextBox Tbx(int x, int y, int w, bool password = false) =>
        new() { Location = new Point(x, y), Width = w, UseSystemPasswordChar = password };

    private static Button Btn(string text, int x, int y, int w = 130, int h = 30) =>
        new() { Text = text, Location = new Point(x, y), Size = new Size(w, h), UseVisualStyleBackColor = true };

    private static void Say(Label lbl, string msg, bool bad = false)
    {
        lbl.Text = msg;
        lbl.ForeColor = bad ? Color.Firebrick : SystemColors.ControlText;
    }

    /// <summary>긴 작업을 버튼 비활성화로 실행하고 예외는 메시지 박스로 알린다.</summary>
    private static async Task RunBusyAsync(Button btn, Func<Task> action)
    {
        btn.Enabled = false;
        try { await action(); }
        catch (Exception ex)
        {
            DebugLog.Error("설정 창 작업 예외", ex);
            MessageBox.Show("요청 처리 중 오류가 발생했습니다.\n\n" + ex.Message, "KeepSync",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally { if (!btn.IsDisposed) btn.Enabled = true; }
    }

    private static string SizeTxt(long bytes) =>
        bytes >= 1048576 ? (bytes / 1048576.0).ToString("0.0") + "MB"
                         : Math.Max(1, bytes / 1024) + "KB";

    /// <summary>작은 텍스트 입력 대화상자. 취소되면 null 을 돌려준다.</summary>
    private static string? PromptText(string title, string message, string placeholder,
        bool password = false, Form? owner = null)
    {
        using var f = new Form
        {
            Text = title,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(420, 200),
        };
        var lbl = new Label { Text = message, Location = new Point(16, 14), Size = new Size(388, 90) };
        var tb = new TextBox { Location = new Point(16, 108), Width = 388, PlaceholderText = placeholder, UseSystemPasswordChar = password };
        var ok = new Button { Text = "확인", Location = new Point(244, 152), Size = new Size(75, 32), DialogResult = DialogResult.OK };
        var cancel = new Button { Text = "취소", Location = new Point(329, 152), Size = new Size(75, 32), DialogResult = DialogResult.Cancel };
        f.AcceptButton = ok;
        f.CancelButton = cancel;
        f.Controls.AddRange([lbl, tb, ok, cancel]);
        return f.ShowDialog(owner) == DialogResult.OK ? tb.Text.Trim() : null;
    }

    // ------------------------------------------------------------ 시작: 현재 세션 정보 채우기
    private async Task LoadAuthAsync()
    {
        try
        {
            var r = await _api.ProbeAuthAsync();
            if (ApiService.IsAuthed(r)) FillMe(r.Data);
            else _authLbl.Text = "로그인 안 됨 (세션이 만료되었을 수 있습니다)";
        }
        catch (Exception ex)
        {
            _authLbl.Text = "서버 상태를 확인하지 못했습니다: " + ex.Message;
        }
    }

    /// <summary>로그인한 사용자 정보를 채우고 관리자 UI 표시 여부를 정한다.</summary>
    private void FillMe(JsonNode? d)
    {
        if (d == null) return;
        var u = d["user"];
        if (u != null)
        {
            _myId = u["id"]?.GetValue<int>() ?? 0;
            _myName = u["username"]?.GetValue<string>() ?? "";
            _myAdmin = u["is_admin"]?.GetValue<bool>() ?? false;
            _notifyUrl = u["notify_url"]?.GetValue<string>() ?? "";
        }
        _userWebhook = d["user_webhook"]?.GetValue<bool>() ?? false;
        _defaultWebhook = d["default_webhook"]?.GetValue<bool>() ?? false;
        UpdateAuthUi();
        // 관리자가 아니면 관리자 탭을 제거한다. (한번 제거하면 이 세션에서는 되돌아오지 않는다)
        if (!_myAdmin && _tabUsers != null)
        {
            _tabs.TabPages.Remove(_tabUsers);
            _tabs.TabPages.Remove(_tabBackup!);
            _tabUsers = null;
            _tabBackup = null;
        }
        else if (_myAdmin)
        {
            _ = SafeAdminRefreshAsync();
        }
    }

    private void UpdateAuthUi()
    {
        _curServerLbl.Text = "현재 서버: " + _api.ServerUrl;
        var adminTag = _myAdmin ? " (관리자)" : "";
        _authLbl.Text = _myName.Length > 0 ? $"로그인됨: {_myName}{adminTag}" : "로그인 안 됨";
        _accNameLbl.Text = _myName.Length > 0 ? $"내 계정 — {_myName}{adminTag}" : "내 계정";
        _webhookUrl.Text = _notifyUrl;
        bool canWebhook = _myAdmin || _userWebhook;
        _grpWebhook.Visible = canWebhook;
        _webhookNoteLbl.Visible = !canWebhook;
        if (!canWebhook)
            _webhookNoteLbl.Text = _defaultWebhook
                ? "서버에 기본 푸시 알림 주소가 설정되어 있습니다."
                : "푸시 알림 주소는 관리자가 설정합니다.";
    }
    // ------------------------------------------------------------ 서버 탭
    private Label _curServerLbl = null!, _authLbl = null!, _probeLbl = null!;
    private TextBox _newUrl = null!;
    private Button _btnProbe = null!, _btnSetup = null!, _btnSignup = null!, _btnSwitchLogin = null!;
    private GroupBox _grpSetup = null!, _grpSignup = null!;
    private Label _setupLbl = null!, _signupLbl = null!;
    private TextBox _setupUser = null!, _setupPw = null!, _setupPw2 = null!;
    private TextBox _suUser = null!, _suPw = null!, _suPw2 = null!;

    private void BuildServerTab()
    {
        _curServerLbl = Lbl("현재 서버: -", 16, 16);
        _authLbl = Lbl("", 16, 40);
        var grp = new GroupBox
        {
            Text = "서버 주소 변경",
            Location = new Point(16, 68),
            Size = new Size(608, 344),
        };
        grp.Controls.Add(Lbl("새 서버 주소", 12, 28));
        _newUrl = Tbx(12, 48, 430);
        _newUrl.Text = _api.ServerUrl;
        _btnProbe = Btn("연결 확인", 452, 46, 140);
        _btnProbe.Click += BtnProbeClick;
        _probeLbl = Wrap("", 12, 88, 580, 40);
        grp.Controls.Add(_newUrl);
        grp.Controls.Add(_btnProbe);
        grp.Controls.Add(_probeLbl);

        // 최초 설정 (서버에 계정이 하나도 없을 때)
        _grpSetup = new GroupBox
        {
            Text = "최초 실행 — 관리자 계정 만들기",
            Location = new Point(12, 136),
            Size = new Size(584, 126),
            Visible = false,
        };
        _grpSetup.Controls.Add(Lbl("아이디", 12, 24));
        _grpSetup.Controls.Add(Lbl("비밀번호", 200, 24));
        _grpSetup.Controls.Add(Lbl("비밀번호 확인", 388, 24));
        _setupUser = Tbx(12, 44, 176);
        _setupPw = Tbx(200, 44, 176, true);
        _setupPw2 = Tbx(388, 44, 176, true);
        _btnSetup = Btn("계정 만들고 적용", 12, 78, 170, 28);
        _btnSetup.Click += async (_, _) => await RunBusyAsync(_btnSetup,
            () => ApplyAccountAsync(_setupUser.Text.Trim(), _setupPw.Text, _setupPw2.Text, true));
        _setupLbl = Wrap("", 194, 84, 380, 34);
        _grpSetup.Controls.AddRange([_setupUser, _setupPw, _setupPw2, _btnSetup, _setupLbl]);
        grp.Controls.Add(_grpSetup);

        // 회원가입 (서버가 가입을 허용할 때)
        _grpSignup = new GroupBox
        {
            Text = "회원가입",
            Location = new Point(12, 136),
            Size = new Size(584, 126),
            Visible = false,
        };
        _grpSignup.Controls.Add(Lbl("아이디", 12, 24));
        _grpSignup.Controls.Add(Lbl("비밀번호", 200, 24));
        _grpSignup.Controls.Add(Lbl("비밀번호 확인", 388, 24));
        _suUser = Tbx(12, 44, 176);
        _suPw = Tbx(200, 44, 176, true);
        _suPw2 = Tbx(388, 44, 176, true);
        _btnSignup = Btn("가입하고 적용", 12, 78, 170, 28);
        _btnSignup.Click += async (_, _) => await RunBusyAsync(_btnSignup,
            () => ApplyAccountAsync(_suUser.Text.Trim(), _suPw.Text, _suPw2.Text, false));
        _signupLbl = Wrap("", 194, 84, 380, 34);
        _grpSignup.Controls.AddRange([_suUser, _suPw, _suPw2, _btnSignup, _signupLbl]);
        grp.Controls.Add(_grpSignup);

        // 가입도 최초 설정도 아닌 서버: 전환 후 로그인
        _btnSwitchLogin = Btn("이 서버로 전환 후 로그인", 12, 140, 220, 32);
        _btnSwitchLogin.Visible = false;
        _btnSwitchLogin.Click += BtnSwitchLoginClick;
        grp.Controls.Add(_btnSwitchLogin);

        grp.Controls.Add(Wrap(
            "다른 Keep 서버를 보거나 전환할 수 있습니다. 서버가 처음이면\n" +
            "'관리자 계정 만들기'가, 가입을 허용하면 '회원가입'이 표시됩니다.\n" +
            "기존 계정이 있는 서버로 전환할 때는 '이 서버로 전환 후 로그인' 버튼을\n" +
            "누른 뒤 나타나는 로그인 창에서 아이디와 비밀번호를 입력하세요.",
            12, 268, 580, 56));
        _tabServer.Controls.Add(grp);
    }

    private void HideSignupSections()
    {
        _grpSetup.Visible = false;
        _grpSignup.Visible = false;
        _btnSwitchLogin.Visible = false;
    }

    private async void BtnProbeClick(object? sender, EventArgs e)
    {
        await RunBusyAsync(_btnProbe, async () =>
        {
            var url = _newUrl.Text.Trim();
            var r = await ApiService.ProbeUrlAsync(url);
            HideSignupSections();
            if (!r.Ok)
            {
                Say(_probeLbl, r.Error ?? "연결에 실패했습니다", true);
                return;
            }
            var d = r.Data;
            bool setup = d?["setup_needed"]?.GetValue<bool>() ?? false;
            bool signup = d?["signup"]?.GetValue<bool>() ?? false;
            bool sameServer = string.Equals(url.TrimEnd('/'), _api.ServerUrl, StringComparison.OrdinalIgnoreCase);

            if (sameServer && _api.Configured)
            {
                // 현재 서버: 세션이 있는 클라이언트로 실제 로그인 상태를 확인한다.
                var cur = await _api.ProbeAuthAsync();
                if (ApiService.IsAuthed(cur))
                {
                    FillMe(cur.Data);
                    var who = _myName + (_myAdmin ? ", 관리자" : "");
                    Say(_probeLbl, $"연결됨. 현재 서버에 로그인됨 ({who}).", false);
                }
                else
                {
                    Say(_probeLbl, "연결됨. 현재 서버에서 로그인 되어 있지 않습니다. 다시 로그인해야 합니다.", true);
                }
                return;
            }

            if (setup)
            {
                _grpSetup.Visible = true;
                Say(_probeLbl, "연결됨. 이 서버는 첫 실행이라 관리자 계정을 만들어야 합니다.", false);
            }
            else if (signup)
            {
                _grpSignup.Visible = true;
                Say(_probeLbl, "연결됨. 이 서버에서 회원가입할 수 있습니다.", false);
            }
            else
            {
                _btnSwitchLogin.Visible = true;
                Say(_probeLbl, "연결됨. 로그인이 필요합니다 (회원가입은 비활성화되어 있습니다).", false);
            }
        });
    }

    /// <summary>새 서버에 계정을 만들고 (최초 설정/회원가입) 새 세션을 적용한다. 실패하면 원래 서버로 되돌린다.</summary>
    private async Task ApplyAccountAsync(string username, string pw, string pw2, bool isSetup)
    {
        var status = isSetup ? _setupLbl : _signupLbl;
        if (username.Length == 0) { Say(status, "아이디를 입력하세요", true); return; }
        if (pw.Length < 4) { Say(status, "비밀번호는 4자 이상이어야 합니다", true); return; }
        if (pw != pw2) { Say(status, "비밀번호가 서로 일치하지 않습니다", true); return; }

        var oldUrl = _api.ServerUrl;
        var oldCookies = _config.Cookies;
        try { _api.Configure(_newUrl.Text.Trim(), null); }
        catch (Exception ex) { Say(status, ex.Message, true); return; }

        var r = isSetup ? await _api.SetupAsync(username, pw) : await _api.SignupAsync(username, pw);
        if (!r.Ok)
        {
            // 실패하면 이전 서버로 되돌린다.
            try { _api.Configure(oldUrl, oldCookies); } catch { }
            Say(status, r.Error ?? "요청에 실패했습니다", true);
            return;
        }

        _config.ServerUrl = _api.ServerUrl;
        _config.Username = username;
        _config.RememberPassword = false;
        _config.EncryptedPassword = "";
        Program.SaveSession(_api, _config);
        var what = isSetup ? "관리자 계정 만들기" : "회원가입";
        DebugLog.Info($"설정: 새 서버 {_config.ServerUrl} 에 {what} 성공 ({username})");
        ServerSwitched = true;
        Close();
    }

    private void BtnSwitchLoginClick(object? sender, EventArgs e)
    {
        var url = _newUrl.Text.Trim();
        var q = MessageBox.Show(this,
            $"아래 서버로 전환하고 로그인 창을 열까요?\n\n{url}\n\n취소하면 이전 서버로 다시 돌아옵니다.",
            "KeepSync", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
        if (q != DialogResult.OK) return;
        OldServerUrl = _api.ServerUrl;
        OldCookies = _config.Cookies;
        try { _api.Configure(url, null); }
        catch (Exception ex) { Say(_probeLbl, ex.Message, true); return; }
        NewServerUrl = _api.ServerUrl;
        NeedsLoginAfterSwitch = true;
        DebugLog.Info($"설정: 새 서버 {NewServerUrl} 전환 (로그인 필요)");
        Close();
    }
    // ------------------------------------------------------------ 계정 탭
    private Label _accNameLbl = null!, _pwLbl = null!, _webhookLbl = null!, _webhookNoteLbl = null!;
    private GroupBox _grpWebhook = null!;
    private TextBox _webhookUrl = null!, _curPw = null!, _newPw = null!;
    private Button _btnPw = null!, _btnWebhookSave = null!, _btnWebhookTest = null!;

    private void BuildAccountTab()
    {
        _accNameLbl = Lbl("내 계정", 16, 16);

        var grpPw = new GroupBox { Text = "비밀번호 변경", Location = new Point(16, 44), Size = new Size(608, 142) };
        grpPw.Controls.Add(Lbl("현재 비밀번호", 12, 30));
        _curPw = Tbx(130, 26, 220, true);
        grpPw.Controls.Add(Lbl("새 비밀번호 (4자 이상)", 12, 64));
        _newPw = Tbx(130, 60, 220, true);
        _btnPw = Btn("비밀번호 변경", 380, 58, 150, 30);
        _btnPw.Click += BtnPwClick;
        _pwLbl = Wrap("", 12, 96, 580, 36);
        grpPw.Controls.AddRange([_curPw, _newPw, _btnPw, _pwLbl]);

        _grpWebhook = new GroupBox { Text = "푸시 알림", Location = new Point(16, 198), Size = new Size(608, 160) };
        _grpWebhook.Controls.Add(Lbl("푸시 알림 주소 (ntfy / Discord / Slack 웹훅)", 12, 28));
        _webhookUrl = Tbx(12, 48, 440);
        _btnWebhookSave = Btn("저장", 462, 46, 130, 30);
        _btnWebhookSave.Click += BtnWebhookSaveClick;
        _btnWebhookTest = Btn("테스트 알림 보내기", 12, 84, 150, 30);
        _btnWebhookTest.Click += BtnWebhookTestClick;
        _webhookLbl = Wrap("", 172, 90, 420, 36);
        _grpWebhook.Controls.AddRange([_webhookUrl, _btnWebhookSave, _btnWebhookTest, _webhookLbl,
            Wrap("예) ntfy: https://ntfy.sh/내토픅 · Discord/Slack: 채널 웹훅 URL", 12, 132, 580, 20)]);

        _webhookNoteLbl = Wrap("", 16, 210, 608, 24);
        _webhookNoteLbl.Visible = false;

        _tabAccount.Controls.AddRange([_accNameLbl, grpPw, _grpWebhook, _webhookNoteLbl]);
    }

    private async void BtnPwClick(object? sender, EventArgs e)
    {
        await RunBusyAsync(_btnPw, async () =>
        {
            var cur = _curPw.Text;
            var next = _newPw.Text;
            if (cur.Length == 0 || next.Length == 0)
            { Say(_pwLbl, "현재 비밀번호와 새 비밀번호를 입력하세요", true); return; }
            if (next.Length < 4) { Say(_pwLbl, "새 비밀번호는 4자 이상이어야 합니다", true); return; }
            var r = await _api.ChangePasswordAsync(cur, next);
            if (!r.Ok) { Say(_pwLbl, r.Error ?? "비밀번호 변경에 실패했습니다", true); return; }
            _curPw.Text = "";
            _newPw.Text = "";
            Say(_pwLbl, "비밀번호가 변경되었습니다");
            DebugLog.Info("설정: 비밀번호 변경 성공");
        });
    }

    private async void BtnWebhookSaveClick(object? sender, EventArgs e)
    {
        await RunBusyAsync(_btnWebhookSave, async () =>
        {
            var url = _webhookUrl.Text.Trim();
            if (url.Length > 0)
            {
                if (!Uri.TryCreate(url, UriKind.Absolute, out var u) ||
                    (u.Scheme != Uri.UriSchemeHttp && u.Scheme != Uri.UriSchemeHttps))
                { Say(_webhookLbl, "http:// 또는 https:// 주소만 사용할 수 있습니다", true); return; }
            }
            var r = await _api.UpdateMeAsync(new JsonObject { ["notify_url"] = url });
            if (!r.Ok) { Say(_webhookLbl, r.Error ?? "저장에 실패했습니다", true); return; }
            _notifyUrl = url;
            Say(_webhookLbl, "저장되었습니다");
            DebugLog.Info("설정: 푸시 알림 주소 저장 성공");
        });
    }

    private async void BtnWebhookTestClick(object? sender, EventArgs e)
    {
        await RunBusyAsync(_btnWebhookTest, async () =>
        {
            var r = await _api.TestWebhookAsync();
            Say(_webhookLbl, r.Ok ? "테스트 알림을 보냈습니다" : r.Error ?? "테스트 알림 전송에 실패했습니다", !r.Ok);
        });
    }
    // ------------------------------------------------------------ 사용자 관리 탭 (관리자)
    private ListView _userList = null!;
    private TextBox _nuUser = null!, _nuPw = null!;
    private CheckBox _nuAdmin = null!;
    private Button _btnUserRefresh = null!, _btnUserPw = null!, _btnUserDel = null!, _btnUserAdd = null!;
    private Label _userLbl = null!;

    private void BuildUsersTab()
    {
        _userList = new ListView
        {
            Location = new Point(16, 16),
            Size = new Size(608, 288),
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            HideSelection = false,
            MultiSelect = false,
        };
        _userList.Columns.Add("아이디", 220);
        _userList.Columns.Add("메모 수", 100);
        _userList.Columns.Add("관리자", 80);

        _btnUserRefresh = Btn("목록 새로 고침", 16, 312, 130, 30);
        _btnUserRefresh.Click += async (_, _) => await RunBusyAsync(_btnUserRefresh, RefreshUsersAsync);
        _btnUserPw = Btn("비밀번호 재설정", 156, 312, 140, 30);
        _btnUserPw.Click += BtnUserPwClick;
        _btnUserDel = Btn("삭제", 306, 312, 90, 30);
        _btnUserDel.Click += BtnUserDelClick;

        var grpAdd = new GroupBox { Text = "사용자 추가", Location = new Point(16, 352), Size = new Size(608, 134) };
        grpAdd.Controls.Add(Lbl("새 아이디", 12, 30));
        _nuUser = Tbx(90, 26, 180);
        grpAdd.Controls.Add(Lbl("비밀번호", 290, 30));
        _nuPw = Tbx(360, 26, 180, true);
        _nuAdmin = new CheckBox { Text = "관리자", Location = new Point(12, 62), AutoSize = true };
        _btnUserAdd = Btn("추가", 462, 58, 130, 28);
        _btnUserAdd.Click += BtnUserAddClick;
        _userLbl = Wrap("", 12, 90, 580, 34);
        grpAdd.Controls.AddRange([_nuUser, _nuPw, _nuAdmin, _btnUserAdd, _userLbl]);

        _tabUsers!.Controls.AddRange([_userList, _btnUserRefresh, _btnUserPw, _btnUserDel, grpAdd]);
    }

    private async Task RefreshUsersAsync()
    {
        var r = await _api.ListUsersAsync();
        if (!r.Ok) { Say(_userLbl, r.Error ?? "사용자 목록을 불러오지 못했습니다", true); return; }
        _userList.BeginUpdate();
        _userList.Items.Clear();
        if (r.Data is JsonArray arr)
        {
            foreach (var node in arr)
            {
                if (node is not JsonObject o) continue;
                var id = o["id"]?.GetValue<int>() ?? 0;
                var name = o["username"]?.GetValue<string>() ?? "";
                var notes = o["note_count"]?.GetValue<int>() ?? 0;
                var admin = o["is_admin"]?.GetValue<bool>() ?? false;
                var item = new ListViewItem(name) { Tag = id };
                item.SubItems.Add(notes.ToString());
                item.SubItems.Add(admin ? "예" : "");
                _userList.Items.Add(item);
            }
        }
        _userList.EndUpdate();
        Say(_userLbl, "");
    }

    private async void BtnUserPwClick(object? sender, EventArgs e)
    {
        if (_userList.SelectedItems.Count == 0) { Say(_userLbl, "사용자를 선택하세요", true); return; }
        var item = _userList.SelectedItems[0];
        var uid = (int)(item.Tag ?? 0);
        var pw = PromptText("비밀번호 재설정",
            item.Text + " 사용자의 새 비밀번호를 입력하세요 (4자 이상)",
            "새 비밀번호 (4자 이상)", true, this);
        if (pw == null) return;
        if (pw.Length < 4) { Say(_userLbl, "비밀번호는 4자 이상이어야 합니다", true); return; }
        await RunBusyAsync(_btnUserPw, async () =>
        {
            var r = await _api.UpdateUserAsync(uid, new JsonObject { ["password"] = pw });
            if (!r.Ok) { Say(_userLbl, r.Error ?? "비밀번호 변경에 실패했습니다", true); return; }
            Say(_userLbl, item.Text + " 사용자의 비밀번호를 변경했습니다");
            await RefreshUsersAsync();
        });
    }

    private async void BtnUserDelClick(object? sender, EventArgs e)
    {
        if (_userList.SelectedItems.Count == 0) { Say(_userLbl, "삭제할 사용자를 선택하세요", true); return; }
        var item = _userList.SelectedItems[0];
        var uid = (int)(item.Tag ?? 0);
        if (uid == _myId) { Say(_userLbl, "자기 자신은 삭제할 수 없습니다", true); return; }
        var q = MessageBox.Show(this,
            "\"" + item.Text + "\" 사용자와 모든 메모를 삭제할까요?\n되돌릴 수 없습니다.",
            "KeepSync", MessageBoxButtons.OKCancel, MessageBoxIcon.Warning);
        if (q != DialogResult.OK) return;
        await RunBusyAsync(_btnUserDel, async () =>
        {
            var r = await _api.DeleteUserAsync(uid);
            if (!r.Ok) { Say(_userLbl, r.Error ?? "삭제에 실패했습니다", true); return; }
            Say(_userLbl, item.Text + " 사용자와 메모를 삭제했습니다");
            await RefreshUsersAsync();
        });
    }

    private async void BtnUserAddClick(object? sender, EventArgs e)
    {
        var name = _nuUser.Text.Trim();
        var pw = _nuPw.Text;
        if (name.Length == 0 || pw.Length == 0) { Say(_userLbl, "아이디와 비밀번호를 입력하세요", true); return; }
        if (pw.Length < 4) { Say(_userLbl, "비밀번호는 4자 이상이어야 합니다", true); return; }
        await RunBusyAsync(_btnUserAdd, async () =>
        {
            var r = await _api.CreateUserAsync(name, pw, _nuAdmin.Checked);
            if (!r.Ok) { Say(_userLbl, r.Error ?? "사용자 추가에 실패했습니다", true); return; }
            _nuUser.Text = "";
            _nuPw.Text = "";
            _nuAdmin.Checked = false;
            Say(_userLbl, name + " 사용자를 추가했습니다");
            await RefreshUsersAsync();
        });
    }
    // ------------------------------------------------------------ 백업 · 복원 탭 (관리자)
    private ListView _bkList = null!;
    private Button _btnBkDownload = null!, _btnBkUpload = null!, _btnBkRefresh = null!,
        _btnBkRestore = null!, _btnTk = null!;
    private Label _bkLbl = null!, _tkLbl = null!;

    private void BuildBackupTab()
    {
        _tabBackup!.Controls.Add(Wrap(
            "모든 사용자·메모(잠긴 문서 포함)·라벨·버전 기록·업로드 이미지를\n" +
            "함께 저장하는 전체 백업입니다. 복원하면 현재 데이터가 백업 시점으로\n" +
            "완전히 대체되며, 복원 직전 상태는 안전 백업으로 자동 보관됩니다.\n" +
            "자동 백업은 24시간마다 만들어지고 최근 7개가 보관됩니다.",
            16, 12, 608, 64));
        _btnBkDownload = Btn("전체 백업 내려받기", 16, 82, 160, 30);
        _btnBkDownload.Click += BtnBkDownloadClick;
        _btnBkUpload = Btn("백업 파일로 복원", 186, 82, 140, 30);
        _btnBkUpload.Click += BtnBkUploadClick;
        _btnBkRefresh = Btn("목록 새로 고침", 336, 82, 120, 30);
        _btnBkRefresh.Click += async (_, _) => await RunBusyAsync(_btnBkRefresh, RefreshBackupsAsync);
        _btnBkRestore = Btn("선택한 백업 복원", 466, 82, 140, 30);
        _btnBkRestore.Click += BtnBkRestoreClick;

        _bkList = new ListView
        {
            Location = new Point(16, 122),
            Size = new Size(608, 200),
            View = View.Details,
            FullRowSelect = true,
            GridLines = true,
            HideSelection = false,
            MultiSelect = false,
        };
        _bkList.Columns.Add("종류", 130);
        _bkList.Columns.Add("일시", 150);
        _bkList.Columns.Add("크기", 90);
        _bkList.Columns.Add("파일명", 210);

        _bkLbl = Wrap("", 16, 330, 608, 36);
        _tabBackup!.Controls.Add(Lbl("구글 테이크아웃 가져오기", 16, 372));
        _tabBackup!.Controls.Add(Wrap(
            "takeout.google.com 에서 Keep만 골라 내려받은 zip 을 업로드하면\n" +
            "메모·체크리스트·라벨·이미지가 이 계정에 추가됩니다.\n" +
            "기존 데이터는 그대로 유지되고, 같은 내용이 이미 있으면 중복은 자동으로\n" +
            "건너뜁니다. 분할 파일(-001.zip 등)은 여러 개를 한 번에 선택하세요.",
            16, 394, 608, 56));
        _btnTk = Btn("테이크아웃 zip 선택해 가져오기", 16, 454, 240, 30);
        _btnTk.Click += BtnTkClick;
        _tkLbl = Wrap("", 268, 460, 356, 36);
        _tabBackup!.Controls.AddRange([_btnBkDownload, _btnBkUpload, _btnBkRefresh, _btnBkRestore,
            _bkList, _bkLbl, _btnTk, _tkLbl]);
    }

    /// <summary>복원 확인: '복원'이라고 직접 입력해야 진행된다 (웹 버전과 동일).</summary>
    private bool ConfirmRestore(string desc)
    {
        var typed = PromptText("복원할까요? 되돌릴 수 없습니다",
            desc + "\n\n현재 모든 데이터(사용자·메모·라벨·이미지)가 대체됩니다.\n" +
            "복원 직전 상태는 자동으로 안전 백업에 남지만, 신중하게 진행하세요.\n\n" +
            "계속하려면 아래에 \"복원\"이라고 입력하세요",
            "복원", false, this);
        return typed != null && typed.Trim() == "복원";
    }

    private async Task RefreshBackupsAsync()
    {
        var r = await _api.ListBackupsAsync();
        if (!r.Ok) { Say(_bkLbl, r.Error ?? "백업 목록을 불러오지 못했습니다", true); return; }
        _bkList.BeginUpdate();
        _bkList.Items.Clear();
        if (r.Data is JsonArray arr)
        {
            foreach (var node in arr)
            {
                if (node is not JsonObject o) continue;
                var name = o["name"]?.GetValue<string>() ?? "";
                var kind = o["kind"]?.GetValue<string>() ?? "other";
                long size = 0;
                double mtime = 0;
                try { size = o["size"]?.GetValue<long>() ?? 0; } catch { }
                try { mtime = o["mtime"]?.GetValue<double>() ?? 0; } catch { }
                var when = mtime > 0
                    ? DateTimeOffset.FromUnixTimeSeconds((long)mtime).LocalDateTime.ToString("yyyy-MM-dd HH:mm")
                    : "-";
                var kindTxt = kind == "auto" ? "자동 백업" : kind == "safety" ? "복원 전 안전 백업" : "백업";
                var item = new ListViewItem(kindTxt) { Tag = name };
                item.SubItems.Add(when);
                item.SubItems.Add(SizeTxt(size));
                item.SubItems.Add(name);
                _bkList.Items.Add(item);
            }
        }
        _bkList.EndUpdate();
        Say(_bkLbl, _bkList.Items.Count == 0 ? "서버에 보관된 백업이 아직 없습니다" : "");
    }

    private async void BtnBkDownloadClick(object? sender, EventArgs e)
    {
        using var sfd = new SaveFileDialog
        {
            Title = "전체 백업 저장 위치",
            Filter = "zip (*.zip)|*.zip",
            FileName = "keep-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".zip",
        };
        if (sfd.ShowDialog(this) != DialogResult.OK) return;
        await RunBusyAsync(_btnBkDownload, async () =>
        {
            Say(_bkLbl, "백업을 내려받는 중...");
            var r = await _api.DownloadToAsync("/api/admin/backup", sfd.FileName);
            if (!r.Ok) { Say(_bkLbl, r.Error ?? "내려받기에 실패했습니다", true); return; }
            Say(_bkLbl, "저장 완료: " + sfd.FileName);
            DebugLog.Info("설정: 전체 백업 내려받기 완료 (" + sfd.FileName + ")");
        });
    }

    private async void BtnBkRestoreClick(object? sender, EventArgs e)
    {
        if (_bkList.SelectedItems.Count == 0) { Say(_bkLbl, "복원할 백업을 선택하세요", true); return; }
        var item = _bkList.SelectedItems[0];
        var name = item.Tag as string ?? "";
        if (!ConfirmRestore(item.SubItems[1].Text + " 서버 백업으로 복원하면")) return;
        await RunBusyAsync(_btnBkRestore, async () =>
        {
            Say(_bkLbl, "복원 중...");
            var r = await _api.RestoreLocalAsync(name);
            if (!r.Ok) { Say(_bkLbl, r.Error ?? "복원에 실패했습니다", true); return; }
            DebugLog.Info("설정: 서버 백업 복원 완료 (" + name + ")");
            MessageBox.Show(this, "복원 완료. 전체 데이터를 다시 가져오도록 동기화를 재시작합니다.",
                "KeepSync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            FullResyncRequested = true;
            Close();
        });
    }

    private async void BtnBkUploadClick(object? sender, EventArgs e)
    {
        using var ofd = new OpenFileDialog
        {
            Title = "복원할 백업 zip 선택",
            Filter = "백업 zip (*.zip)|*.zip|모든 파일 (*.*)|*.*",
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var size = new FileInfo(ofd.FileName).Length;
        if (!ConfirmRestore("업로드한 파일 \"" + Path.GetFileName(ofd.FileName) + "\" (" + SizeTxt(size) + ")으로 복원하면")) return;
        await RunBusyAsync(_btnBkUpload, async () =>
        {
            Say(_bkLbl, "업로드 후 복원 중...");
            var r = await _api.UploadRestoreAsync(ofd.FileName);
            if (!r.Ok) { Say(_bkLbl, r.Error ?? "복원에 실패했습니다", true); return; }
            DebugLog.Info("설정: 업로드한 백업으로 복원 완료 (" + Path.GetFileName(ofd.FileName) + ")");
            MessageBox.Show(this, "복원 완료. 전체 데이터를 다시 가져오도록 동기화를 재시작합니다.",
                "KeepSync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            FullResyncRequested = true;
            Close();
        });
    }

    private async void BtnTkClick(object? sender, EventArgs e)
    {
        using var ofd = new OpenFileDialog
        {
            Title = "테이크아웃 zip 선택 (여러 개 가능)",
            Filter = "zip (*.zip)|*.zip|모든 파일 (*.*)|*.*",
            Multiselect = true,
        };
        if (ofd.ShowDialog(this) != DialogResult.OK) return;
        var files = ofd.FileNames;
        await RunBusyAsync(_btnTk, async () =>
        {
            Say(_tkLbl, "가져오는 중... (" + files.Length + "개)");
            var r = await _api.ImportTakeoutAsync(files);
            if (!r.Ok) { Say(_tkLbl, r.Error ?? "가져오기에 실패했습니다", true); return; }
            var imported = r.Data?["imported"] as JsonObject;
            var skipped = r.Data?["skipped"] as JsonObject;
            int N(JsonObject? o, string k) => o != null && o[k] is JsonValue v && v.TryGetValue<int>(out var x) ? x : 0;
            var iNotes = N(imported, "notes");
            var iLabels = N(imported, "labels");
            var iImages = N(imported, "images");
            var msg = "가져오기 완료 — 메모 " + iNotes + "개 · 라벨 " + iLabels + "개 · 이미지 " + iImages + "개";
            var skipTotal = N(skipped, "notes") + N(skipped, "duplicates") + N(skipped, "attachments");
            if (skipTotal > 0) msg += " (건너뜀 " + skipTotal + "개)";
            Say(_tkLbl, msg);
            DebugLog.Info("설정: 테이크아웃 가져오기 완료 — " + msg);
            MessageBox.Show(this, msg + "\n\n동기화하여 화면에 반영합니다.",
                "KeepSync", MessageBoxButtons.OK, MessageBoxIcon.Information);
            ResyncRequested = true;
            Close();
        });
    }
    // ------------------------------------------------------------ 앱 탭
    private NumericUpDown _intervalNum = null!;

    private void BuildAppTab()
    {
        var grpSync = new GroupBox { Text = "동기화", Location = new Point(16, 16), Size = new Size(608, 112) };
        grpSync.Controls.Add(Lbl("자동 동기화 주기", 12, 32));
        _intervalNum = new NumericUpDown
        {
            Location = new Point(140, 28),
            Width = 90,
            Minimum = 10,
            Maximum = 3600,
            Increment = 10,
            Value = Math.Clamp(_config.SyncSeconds, 10, 3600),
        };
        grpSync.Controls.Add(_intervalNum);
        grpSync.Controls.Add(Lbl("초 (10 ~ 3600)", 240, 32));
        grpSync.Controls.Add(Wrap("변경하고 창을 닫으면 다음 동기화부터 적용됩니다. 기본값은 60초입니다.", 12, 66, 580, 22));
        _tabApp.Controls.Add(grpSync);

        var grpData = new GroupBox { Text = "데이터 · 로그", Location = new Point(16, 140), Size = new Size(608, 118) };
        grpData.Controls.Add(Wrap("설정, 로컬 데이터베이스, 동작 로그는 아래 폴더에 저장됩니다.", 12, 28, 580, 22));
        grpData.Controls.Add(new Label
        {
            Text = AppPaths.DataDir,
            Location = new Point(12, 54),
            AutoSize = true,
            MaximumSize = new Size(580, 0),
        });
        var btnOpen = Btn("데이터 폴더 열기", 12, 78, 140, 28);
        btnOpen.Click += (_, _) =>
        {
            try
            {
                Process.Start(new ProcessStartInfo("explorer.exe", "\"" + AppPaths.DataDir + "\"")
                { UseShellExecute = true });
            }
            catch (Exception ex) { DebugLog.Error("데이터 폴더 열기 실패", ex); }
        };
        grpData.Controls.Add(btnOpen);
        _tabApp.Controls.Add(grpData);

        var grpInfo = new GroupBox { Text = "앱 정보", Location = new Point(16, 270), Size = new Size(608, 96) };
        var ver = System.Reflection.Assembly.GetExecutingAssembly().GetName().Version;
        grpInfo.Controls.Add(Wrap("KeepSync " + (ver?.ToString(3) ?? "1.0.0") + " — keep-clone 서버 동기화 데스크톱 클라이언트", 12, 28, 580, 22));
        grpInfo.Controls.Add(Wrap("오프라인에서도 편집할 수 있고, 연결이 복구되면 변경사항이 자동 전송됩니다.", 12, 54, 580, 22));
        _tabApp.Controls.Add(grpInfo);
    }

    /// <summary>관리자면 목록을 미리 불러온다. 예외는 로그로만 남긴다.</summary>
    private async Task SafeAdminRefreshAsync()
    {
        try { await RefreshUsersAsync(); await RefreshBackupsAsync(); }
        catch (Exception ex) { DebugLog.Error("관리자 목록 갱신 예외", ex); }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        // 동기화 주기 변경은 창이 닫힐 때 확정된다.
        if (_intervalNum != null && (int)_intervalNum.Value != _config.SyncSeconds)
            NewInterval = (int)_intervalNum.Value;
        base.OnFormClosed(e);
    }
}