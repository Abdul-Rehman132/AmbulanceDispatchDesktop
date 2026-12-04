using AmbulanceDispatchDesktop;
using AmbulanceDispatchDesktop.Data;

namespace AmbulanceDispatchDesktop.Forms;

internal sealed class NewEmergencyCallForm : PageView
{
    public NewEmergencyCallForm(DispatchRepository repository, DispatchUser dispatcher) : base("New Emergency Call", "Capture caller and incident details. New incidents enter the priority queue as Waiting.")
    {
        if (dispatcher.Role != UserRole.Dispatcher || string.IsNullOrWhiteSpace(dispatcher.DispatcherCode))
            throw new UnauthorizedAccessException("An authenticated Dispatcher with an assigned Dispatcher ID is required.");
        Content.Controls.Add(new Label
        {
            AutoSize = true,
            Text = $"Request submitted by Dispatcher ID: {dispatcher.DispatcherCode}",
            Font = new Font("Segoe UI", 11, FontStyle.Bold),
            ForeColor = Ui.Blue,
            BackColor = Color.White,
            Padding = new Padding(12),
            Margin = new Padding(0, 0, 0, 14)
        });
        var caller = Ui.TextBox("Caller name"); var phone = Ui.TextBox("Phone number");
        var location = Ui.TextBox("Incident location"); var type = Ui.TextBox("Emergency type");
        var severity = Ui.Combo<EmergencySeverity>();
        var notes = new TextBox { Multiline = true, Height = 100, Width = 610, ScrollBars = ScrollBars.Vertical, Font = new Font("Segoe UI", 10), MaxLength = 4000 };
        AddInput("CALLER NAME", caller); AddInput("PHONE", phone); AddInput("LOCATION", location); AddInput("EMERGENCY TYPE", type); AddInput("SEVERITY", severity); AddInput("NOTES", notes);
        var row = Row();
        row.Controls.Add(Ui.Button("Save emergency call", () => Run(async () =>
        {
            if (string.IsNullOrWhiteSpace(caller.Text) || string.IsNullOrWhiteSpace(phone.Text) || string.IsNullOrWhiteSpace(location.Text) || string.IsNullOrWhiteSpace(type.Text))
                throw new InvalidOperationException("Caller, phone, location, and emergency type are required.");
            if (phone.Text.Trim().Length > 30) throw new InvalidOperationException("Phone number must be 30 characters or fewer.");
            var id = await repository.CreateEmergencyAsync(caller.Text, phone.Text, location.Text, type.Text, (EmergencySeverity)severity.SelectedItem!, notes.Text, dispatcher);
            Ui.Info($"Emergency #{id} saved to the dispatch queue.");
            caller.Clear(); phone.Clear(); location.Clear(); type.Clear(); notes.Clear();
        }, this), true));
    }

    private void AddInput(string label, Control control) { Content.Controls.Add(FieldLabel(label)); Content.Controls.Add(control); }
}
