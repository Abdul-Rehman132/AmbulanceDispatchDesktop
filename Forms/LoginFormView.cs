using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class LoginFormView : PageView
{
    public LoginFormView(DispatchRepository repository, Action<DispatchUser> onLogin) : base("Emergency Operations Login", "Sign in with a provisioned dispatcher or administrator account.")
    {
        var tabs = new TabControl { Width = 900, Height = 560, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 0, 0, 12) };
        var loginTab = new TabPage("Sign in") { Padding = new Padding(18) };
        var registerTab = new TabPage("Register as Dispatcher") { Padding = new Padding(18) };
        var loginContent = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true };
        var user = Ui.TextBox(); user.MaxLength = 50;
        var password = Ui.TextBox(); password.UseSystemPasswordChar = true; password.MaxLength = 72;
        loginContent.Controls.Add(FieldLabel("USERNAME")); loginContent.Controls.Add(user);
        loginContent.Controls.Add(FieldLabel("PASSWORD")); loginContent.Controls.Add(password);
        loginContent.Controls.Add(Ui.Button("Sign in", () => Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(user.Text) || string.IsNullOrEmpty(password.Text)) throw new InvalidOperationException("Enter both username and password.");
            var result = await repository.LoginAsync(user.Text, password.Text);
            if (result is null) throw new InvalidOperationException("Username or password is incorrect, or the account is inactive.");
            onLogin(result);
        }, this), true));
        loginTab.Controls.Add(loginContent);
        registerTab.Controls.Add(new DispatcherRegisterForm(repository, onLogin) { Dock = DockStyle.Fill });
        tabs.TabPages.Add(loginTab);
        tabs.TabPages.Add(registerTab);
        Content.Controls.Add(tabs);
    }
}
