namespace KeepSync;

/// <summary>서버 주소 + 아이디/비밀번호 입력 로그인 창.</summary>
public class LoginForm : Form
{
    private readonly TextBox _server;
    private readonly TextBox _user;
    private readonly TextBox _pass;
    private readonly CheckBox _remember;

    public string ServerUrl => _server.Text.Trim();
    public string Username => _user.Text.Trim();
    public string Password => _pass.Text;
    public bool Remember => _remember.Checked;

    public LoginForm(AppConfig config)
    {
        Text = "KeepSync 로그인";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(360, 210);
        Font = new Font("Segoe UI", 9F);
        Icon = AppIcon.Ico;

        var lblServer = new Label { Text = "서버 주소", Location = new Point(20, 18), AutoSize = true };
        _server = new TextBox { Text = config.ServerUrl, Location = new Point(20, 38), Width = 320 };

        var lblUser = new Label { Text = "아이디", Location = new Point(20, 70), AutoSize = true };
        _user = new TextBox { Text = config.Username, Location = new Point(20, 90), Width = 320 };

        var lblPass = new Label { Text = "비밀번호", Location = new Point(20, 122), AutoSize = true };
        _pass = new TextBox { Text = "", Location = new Point(20, 142), Width = 320, UseSystemPasswordChar = true };

        _remember = new CheckBox
        {
            Text = "비밀번호 기억 (이 Windows 사용자만 복호화 가능)",
            Location = new Point(20, 172),
            AutoSize = true,
            Checked = config.RememberPassword,
        };

        var btnLogin = new Button
        {
            Text = "로그인",
            Location = new Point(265, 168),
            Size = new Size(75, 28),
        };
        btnLogin.Click += (_, _) =>
        {
            if (ServerUrl.Length == 0 || Username.Length == 0 || Password.Length == 0)
            {
                MessageBox.Show("서버 주소, 아이디, 비밀번호를 모두 입력하세요.", "KeepSync",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            DialogResult = DialogResult.OK;
            Close();
        };
        AcceptButton = btnLogin;
        CancelButton = btnLogin;

        Controls.AddRange([lblServer, _server, lblUser, _user, lblPass, _pass, _remember, btnLogin]);
    }
}
