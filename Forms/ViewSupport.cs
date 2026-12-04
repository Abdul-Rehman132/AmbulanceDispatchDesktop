using System.Globalization;
using System.Text;
using AmbulanceDispatchDesktop;

namespace AmbulanceDispatchDesktop.Forms;

internal static class Ui
{
    public static readonly Color Ink = Color.FromArgb(28, 42, 60);
    public static readonly Color Muted = Color.FromArgb(102, 119, 139);
    public static readonly Color Blue = Color.FromArgb(39, 93, 154);

    public static Label Heading(string text, int size = 23) => new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", size, FontStyle.Bold), ForeColor = Ink, Margin = new Padding(0, 0, 0, 5) };
    public static Label Hint(string text) => new() { Text = text, AutoSize = true, Font = new Font("Segoe UI", 9), ForeColor = Muted, Margin = new Padding(0, 0, 0, 14) };
    public static Button Button(string text, Action action, bool primary = false)
    {
        var button = new Button { Text = text, AutoSize = true, MinimumSize = new Size(112, 38), FlatStyle = FlatStyle.Flat, BackColor = primary ? Blue : Color.White, ForeColor = primary ? Color.White : Ink, Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand, Padding = new Padding(10, 4, 10, 4), Margin = new Padding(0, 0, 9, 8) };
        button.FlatAppearance.BorderColor = Color.FromArgb(212, 221, 231);
        button.Click += (_, _) => action();
        return button;
    }
    public static TextBox TextBox(string placeholder = "") => new() { PlaceholderText = placeholder, Width = 290, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 0, 16, 12) };
    public static ComboBox Combo<T>() where T : struct, Enum => new() { DropDownStyle = ComboBoxStyle.DropDownList, DataSource = Enum.GetValues<T>(), Width = 200, Font = new Font("Segoe UI", 10), Margin = new Padding(0, 0, 16, 12) };
    public static DataGridView Grid()
    {
        return new DataGridView
        {
            Dock = DockStyle.Fill,
            ReadOnly = true,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AutoGenerateColumns = true,
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells,
            BackgroundColor = Color.White,
            BorderStyle = BorderStyle.None,
            RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect,
            MultiSelect = false,
            EnableHeadersVisualStyles = false,
            ColumnHeadersDefaultCellStyle = { BackColor = Color.FromArgb(232, 238, 245), ForeColor = Ink, Font = new Font("Segoe UI", 9, FontStyle.Bold), Padding = new Padding(5) },
            DefaultCellStyle = { Font = new Font("Segoe UI", 9), SelectionBackColor = Color.FromArgb(218, 234, 250), SelectionForeColor = Ink },
            RowTemplate = { Height = 32 }
        };
    }
    public static void Error(Exception ex) => MessageBox.Show(ex.Message, "Operation failed", MessageBoxButtons.OK, MessageBoxIcon.Error);
    public static void Info(string text) => MessageBox.Show(text, "Ambulance Dispatch", MessageBoxButtons.OK, MessageBoxIcon.Information);
}

internal abstract class PageView : UserControl
{
    protected readonly FlowLayoutPanel Content = new() { Dock = DockStyle.Top, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(4, 3, 20, 20) };
    protected readonly SmoothScrollPanel ScrollHost = new() { Dock = DockStyle.Fill, AutoScroll = true };

    protected PageView(string title, string subtitle)
    {
        BackColor = Color.FromArgb(244, 247, 251);
        ScrollHost.Controls.Add(Content);
        ScrollHost.ControlAdded += (_, e) => { if (e.Control is not null) HookControl(e.Control); };
        Controls.Add(ScrollHost);
        Content.Controls.Add(Ui.Heading(title));
        Content.Controls.Add(Ui.Hint(subtitle));
    }

    protected FlowLayoutPanel Row()
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = true, FlowDirection = FlowDirection.LeftToRight, Margin = new Padding(0, 0, 0, 14), Padding = new Padding(0) };
        Content.Controls.Add(row);
        return row;
    }

    protected static Label FieldLabel(string text) => new() { Text = text, AutoSize = true, ForeColor = Ui.Muted, Font = new Font("Segoe UI", 9, FontStyle.Bold), Margin = new Padding(0, 0, 14, 3) };
    private void HookControl(Control control)
    {
        control.MouseWheel += (_, e) => ScrollHost.ForwardWheel(e);
        control.ControlAdded += (_, e) => { if (e.Control is not null) HookControl(e.Control); };
        foreach (Control child in control.Controls) HookControl(child);
    }
    protected static void Run(Func<Task> action, Control owner)
    {
        _ = Execute();
        async Task Execute()
        {
            try { await action(); }
            catch (Exception ex) { Ui.Error(ex); }
        }
    }
}

internal sealed class SmoothScrollPanel : Panel
{
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 12 };
    private int _target;
    public SmoothScrollPanel()
    {
        _timer.Tick += (_, _) =>
        {
            var current = -AutoScrollPosition.Y;
            var difference = _target - current;
            if (Math.Abs(difference) < 2) { AutoScrollPosition = new Point(0, _target); _timer.Stop(); }
            else AutoScrollPosition = new Point(0, current + difference / 3);
        };
        MouseWheel += ScrollWheel;
    }
    private void ScrollWheel(object? sender, MouseEventArgs e)
    {
        if (VerticalScroll.Visible)
        {
            var max = Math.Max(0, DisplayRectangle.Height - ClientSize.Height);
            _target = Math.Clamp(-AutoScrollPosition.Y - e.Delta, 0, max);
            _timer.Start();
        }
    }
    public void ForwardWheel(MouseEventArgs e) => ScrollWheel(this, e);
    protected override void Dispose(bool disposing) { if (disposing) _timer.Dispose(); base.Dispose(disposing); }
}

internal static class CsvExport
{
    public static async Task WriteAsync(string path, IReadOnlyCollection<EmergencyLog> logs)
    {
        var csv = new StringBuilder("EmergencyLogId,CallerName,CallerPhone,Location,EmergencyType,Severity,Status,AmbulanceUnit,CreatedAt,DispatchedAt,OnSceneAt,EnRouteHospitalAt,ResolvedAt,Notes\r\n");
        foreach (var x in logs)
        {
            var values = new object?[] { x.EmergencyLogId, x.CallerName, x.CallerPhone, x.Location, x.EmergencyType, x.Severity, x.Status, x.UnitCode, x.CreatedAt, x.DispatchedAt, x.OnSceneAt, x.EnRouteHospitalAt, x.ResolvedAt, x.Notes };
            csv.AppendLine(string.Join(",", values.Select(CsvValue)));
        }
        await File.WriteAllTextAsync(path, csv.ToString(), new UTF8Encoding(true));
    }

    private static string CsvValue(object? value)
    {
        var text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? "";
        if (text.Length > 0 && text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }
}
