using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class ProfileSystemForm : PageView
{
    public ProfileSystemForm(DispatchRepository repository, DispatchUser user, Session session) : base("Profile, Shift & System Status", "Current signed-in profile, SQL health, shift duration, and administrator utilities.")
    {
        if (session.User.Role != UserRole.Admin || user.Role != UserRole.Admin)
            throw new UnauthorizedAccessException("Profile & System is available only to an authenticated Admin.");

        var profile = new Label { AutoSize = true, Font = new Font("Segoe UI", 12), ForeColor = Ui.Ink, Padding = new Padding(15), BackColor = Color.White, Text = $"Signed in as: {user.DisplayName}\nUsername: {user.Username}\nRole: {user.Role}\nShift signed in: {session.SignedInAt:g}" };
        Content.Controls.Add(profile);
        var shift = new Label { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Ui.Blue, Margin = new Padding(0, 12, 0, 12) };
        Content.Controls.Add(shift);
        var timer = new System.Windows.Forms.Timer { Interval = 1000, Enabled = true };
        timer.Tick += (_, _) => shift.Text = $"Current shift duration: {session.ShiftDuration:hh\\:mm\\:ss}";
        Disposed += (_, _) => timer.Dispose();
        var status = new Label { AutoSize = true, Font = new Font("Segoe UI", 11, FontStyle.Bold), ForeColor = Ui.Muted, Padding = new Padding(4, 12, 4, 12) };
        Content.Controls.Add(status);
        var row = Row();
        row.Controls.Add(Ui.Button("Test SQL connection", () => Run(async () => { var healthy = await repository.HealthCheckAsync(); status.Text = healthy ? "SQL Server connection: ONLINE" : "SQL Server connection: unavailable"; status.ForeColor = healthy ? Color.SeaGreen : Color.Firebrick; }, this), true));
        Content.Controls.Add(Ui.Heading("Manage accounts", 15));
        var userGrid = Ui.Grid();
        var userHost = new Panel { Width = 900, Height = 210, Margin = new Padding(0, 0, 0, 10) };
        userHost.Controls.Add(userGrid);
        Content.Controls.Add(userHost);
        var userActions = Row();
        userActions.Controls.Add(Ui.Button("Refresh users", () => Run(LoadUsersAsync, this)));
        userActions.Controls.Add(Ui.Button("Toggle selected account active", () => Run(async () =>
        {
            if (userGrid.CurrentRow?.DataBoundItem is not ManagedUser selected) throw new InvalidOperationException("Select a user account first.");
            await repository.SetUserActiveAsync(session.User, selected.UserId, !selected.IsActive);
            await LoadUsersAsync();
        }, this), true));
        Load += async (_, _) => await LoadUsersAsync();
        async Task LoadUsersAsync() => userGrid.DataSource = await repository.GetUsersAsync(session.User);
        Content.Controls.Add(Ui.Heading("Create dispatcher/admin account", 15));
        var username = Ui.TextBox("Username"); var display = Ui.TextBox("Display name"); var password = Ui.TextBox("Temporary password"); password.UseSystemPasswordChar = true;
        var role = Ui.Combo<UserRole>();
        var formRow = Row(); formRow.Controls.Add(username); formRow.Controls.Add(display); formRow.Controls.Add(password); formRow.Controls.Add(role);
        formRow.Controls.Add(Ui.Button("Create user", () => Run(async () =>
        {
            await repository.CreateUserAsync(session.User, username.Text, display.Text, password.Text, (UserRole)role.SelectedItem!);
            Ui.Info("User created successfully."); username.Clear(); display.Clear(); password.Clear();
        }, this), true));
    }
}
