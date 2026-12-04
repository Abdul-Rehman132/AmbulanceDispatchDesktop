using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class DispatcherRegisterForm : UserControl
{
    public DispatcherRegisterForm(DispatchRepository repository, Action<DispatchUser> onRegistered)
    {
        BackColor = Color.White;
        AutoScroll = true;
        var content = new FlowLayoutPanel
        {
            AutoSize = true,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(14),
            Dock = DockStyle.Top,
            Width = 800
        };
        var displayName = Ui.TextBox("Full name / display name"); displayName.MaxLength = 100;
        var username = Ui.TextBox("Username"); username.MaxLength = 50;
        var password = Ui.TextBox("Password"); password.UseSystemPasswordChar = true; password.MaxLength = 72;
        var confirmPassword = Ui.TextBox("Confirm password"); confirmPassword.UseSystemPasswordChar = true; confirmPassword.MaxLength = 72;
        var phone = Ui.TextBox("Phone (optional)"); phone.MaxLength = 30;
        var badgeInfo = Ui.TextBox("Badge info (optional)"); badgeInfo.MaxLength = 50;

        AddField(content, "FULL NAME / DISPLAY NAME", displayName);
        AddField(content, "USERNAME", username);
        AddField(content, "PASSWORD", password);
        AddField(content, "CONFIRM PASSWORD", confirmPassword);
        AddField(content, "PHONE (OPTIONAL)", phone);
        AddField(content, "BADGE INFO (OPTIONAL)", badgeInfo);
        content.Controls.Add(Ui.Hint("Use at least 12 characters with lowercase, uppercase, a number, and a symbol."));
        content.Controls.Add(Ui.Button("Create dispatcher account", () => Run(async () =>
        {
            if (!string.Equals(password.Text, confirmPassword.Text, StringComparison.Ordinal))
                throw new InvalidOperationException("The password and confirmation do not match.");
            var dispatcher = await repository.RegisterDispatcherAsync(username.Text, displayName.Text, password.Text, phone.Text, badgeInfo.Text);
            Ui.Info($"Dispatcher registration complete. Your Dispatcher ID is {dispatcher.DispatcherCode}.");
            onRegistered(dispatcher);
        }, this), true));
        Controls.Add(content);
    }

    private static void AddField(FlowLayoutPanel content, string label, Control input)
    {
        content.Controls.Add(new Label { Text = label, AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(0, 0, 0, 3) });
        content.Controls.Add(input);
    }

    private static void Run(Func<Task> action, Control owner)
    {
        _ = Execute();
        async Task Execute()
        {
            try { await action(); }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}
