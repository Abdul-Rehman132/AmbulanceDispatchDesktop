using System.Text.Json;
using AmbulanceDispatchDesktop.Data;
using AmbulanceDispatchDesktop.Forms;
using AmbulanceDispatchDesktop.Services;

namespace AmbulanceDispatchDesktop;

public sealed class MainForm : Form
{
    private readonly DispatchRepository _repository;
    private readonly DispatchQueueService _queueService;
    private readonly Panel _host = new() { Dock = DockStyle.Fill, Padding = new Padding(28), AutoScroll = true };
    private readonly Panel _sidebar = new() { Dock = DockStyle.Left, Width = 235, Padding = new Padding(14), BackColor = Color.FromArgb(18, 30, 48) };
    private readonly Label _identity = new() { ForeColor = Color.White, AutoSize = true, Dock = DockStyle.Bottom, Padding = new Padding(4, 12, 4, 12) };
    private readonly Dictionary<string, Func<UserControl>> _pages = new();
    private readonly Dictionary<string, Button> _navButtons = new();
    private readonly FlowLayoutPanel _navPanel = new() { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(0, 8, 0, 8) };
    private Session? _session;
    private string? _activePage;
    private static readonly string[] AdminPages =
    {
        "Command Center", "Fleet Readiness", "Analytics & Reports", "Profile & System", "User Audit Log"
    };
    private static readonly string[] DispatcherPages =
    {
        "Command Center", "New Emergency Call", "Dispatch Queue", "Active Missions",
        "Incident Closure", "Emergency History"
    };
    private const string LoginPage = "Login / Switch User";

    public MainForm()
    {
        Text = "Ambulance Dispatch | Emergency Operations";
        MinimumSize = new Size(1000, 680);
        Size = new Size(1440, 900);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(244, 247, 251);

        var connectionString = ResolveConnectionString();
        _repository = new DispatchRepository(connectionString);
        _queueService = new DispatchQueueService(_repository);
        _identity.Text = "Signed out";

        Controls.Add(_host);
        Controls.Add(_sidebar);
        RebuildNavigation();
        ShowLogin();
    }

    private static string ResolveConnectionString()
    {
        const string fallback = "Server=.\\SQLEXPRESS;Database=AmbulanceDispatchDB;Trusted_Connection=True;TrustServerCertificate=True;";

        var envConn = Environment.GetEnvironmentVariable("AMBULANCE_DISPATCH_CONNECTION");
        if (!string.IsNullOrWhiteSpace(envConn))
            return envConn;

        var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(configPath))
            return fallback;

        using var config = JsonDocument.Parse(File.ReadAllText(configPath));
        if (config.RootElement.TryGetProperty("ConnectionStrings", out var cs))
        {
            if (cs.TryGetProperty("DefaultConnection", out var defConn) && !string.IsNullOrWhiteSpace(defConn.GetString()))
                return defConn.GetString()!;

            if (cs.TryGetProperty("AmbulanceDispatchDB", out var ambConn) && !string.IsNullOrWhiteSpace(ambConn.GetString()))
                return ambConn.GetString()!;
        }

        return fallback;
    }

    private void RebuildNavigation()
    {
        _sidebar.SuspendLayout();
        foreach (Control control in _sidebar.Controls.Cast<Control>().Where(control => control != _identity && control != _navPanel).ToArray())
            control.Dispose();
        foreach (Control control in _navPanel.Controls.Cast<Control>().ToArray()) control.Dispose();
        _navPanel.Controls.Clear();
        _sidebar.Controls.Clear();
        _navButtons.Clear();
        var brand = new Label
        {
            Text = "EMS  |  DISPATCH",
            ForeColor = Color.White,
            Font = new Font("Segoe UI", 13, FontStyle.Bold),
            Height = 62,
            Dock = DockStyle.Top,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(9, 0, 0, 0)
        };
        _sidebar.Controls.Add(brand);
        _sidebar.Controls.Add(_identity);
        _sidebar.Controls.Add(_navPanel);
        _sidebar.Controls.SetChildIndex(_navPanel, 1);

        var pageNames = _session?.User.Role switch
        {
            UserRole.Admin => AdminPages,
            UserRole.Dispatcher => DispatcherPages,
            _ => Array.Empty<string>()
        };
        foreach (var name in pageNames.Append(LoginPage))
        {
            var button = new Button
            {
                Text = name,
                Width = 196,
                Height = 43,
                FlatStyle = FlatStyle.Flat,
                ForeColor = Color.FromArgb(215, 225, 238),
                BackColor = _sidebar.BackColor,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                Margin = new Padding(0, 3, 0, 3),
                Cursor = Cursors.Hand
            };
            button.FlatAppearance.BorderSize = 0;
            button.Click += (_, _) => Navigate(name);
            _navPanel.Controls.Add(button);
            _navButtons[name] = button;
        }
        _sidebar.ResumeLayout(true);
    }

    private void Navigate(string name)
    {
        if (name != LoginPage && (_session is null || !IsPageAllowed(_session.User.Role, name)))
        {
            MessageBox.Show("This screen is not available for the signed-in role.", "Access restricted", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (name == LoginPage)
        {
            _session = null;
            _pages.Clear();
            _identity.Text = "Signed out";
            RebuildNavigation();
            ShowLogin();
            return;
        }
        if (_pages.TryGetValue(name, out var factory))
        {
            ShowPage(factory());
            UpdateNavigationState(name);
            return;
        }
        RegisterPageFactories();
        ShowPage(_pages[name]());
        UpdateNavigationState(name);
    }

    private static bool IsPageAllowed(UserRole role, string name) =>
        role switch
        {
            UserRole.Admin => AdminPages.Contains(name, StringComparer.Ordinal),
            UserRole.Dispatcher => DispatcherPages.Contains(name, StringComparer.Ordinal),
            _ => false
        };

    private void RegisterPageFactories()
    {
        var user = _session!.User;
        _pages["Command Center"] = () => new CommandCenterForm(_repository, user.Role, Navigate);
        if (user.Role == UserRole.Dispatcher)
        {
            _pages["New Emergency Call"] = () => new NewEmergencyCallForm(_repository, user);
            _pages["Dispatch Queue"] = () => new DispatchQueueForm(_repository, _queueService, user.UserId);
            _pages["Active Missions"] = () => new ActiveMissionsForm(_repository);
            _pages["Incident Closure"] = () => new IncidentClosureForm(_repository, _queueService, user.UserId);
            _pages["Emergency History"] = () => new EmergencyHistoryForm(_repository);
        }
        else if (user.Role == UserRole.Admin)
        {
            _pages["Fleet Readiness"] = () => new FleetReadinessForm(_repository, _queueService, user);
            _pages["Analytics & Reports"] = () => new AnalyticsReportsForm(_repository, user);
            _pages["Profile & System"] = () => new ProfileSystemForm(_repository, user, _session!);
            _pages["User Audit Log"] = () => new UserAuditLogForm(_repository, user);
        }
    }

    private void ShowLogin()
    {
        UpdateNavigationState(LoginPage);
        ShowPage(new LoginFormView(_repository, user =>
        {
            _session = new Session(user);
            _identity.Text = user.Role == UserRole.Dispatcher
                ? $"{user.DisplayName}\n{user.Role}\nDispatcher ID: {user.DispatcherCode}"
                : $"{user.DisplayName}\n{user.Role}";
            _pages.Clear();
            RebuildNavigation();
            RegisterPageFactories();
            Navigate("Command Center");
        }));
    }

    private void UpdateNavigationState(string name)
    {
        _activePage = name;
        foreach (var pair in _navButtons)
            pair.Value.BackColor = pair.Key == name ? Color.FromArgb(39, 93, 154) : _sidebar.BackColor;
    }

    private void ShowPage(UserControl view)
    {
        _host.SuspendLayout();
        foreach (Control control in _host.Controls.Cast<Control>().ToArray()) control.Dispose();
        _host.Controls.Clear();
        view.Dock = DockStyle.Fill;
        _host.Controls.Add(view);
        _host.AutoScrollPosition = Point.Empty;
        _host.ResumeLayout(true);
    }
}