# Ambulance Dispatch Desktop

A Windows Forms dispatch desktop application targeting .NET 10 for Windows. The UI is organized as one command shell with ten navigable views; database operations use parameterized `Microsoft.Data.SqlClient` commands, and assignment/release operations use SQL transactions.

## Database setup

1. Open `database\AmbulanceDispatchDB.sql` in SSMS and execute it using an account allowed to create the database (or create it beforehand).
2. The script creates `AmbulanceDispatchDB`, `Users`, `Ambulances`, and `EmergencyLogs` if missing, with checks, foreign keys, uniqueness constraints, indexes, and idempotent demo seed data.
3. Demo logins seeded by SQL are `admin` / `password` and `dispatcher` / `password`. Change these seed credentials before using any non-development database.
4. The script also adds the optional `EmergencyLogs.DispatchedByUserId` audit column (nullable for older/unassigned records). No additional tables are required.

## Connection setup

Edit `appsettings.json`'s `ConnectionStrings.AmbulanceDispatchDB`, for example:

```json
"AmbulanceDispatchDB": "Server=localhost;Database=AmbulanceDispatchDB;Trusted_Connection=True;TrustServerCertificate=True;Encrypt=True"
```

The environment variable `AMBULANCE_DISPATCH_CONNECTION`, when set, overrides the JSON connection string. Prefer Windows Integrated Authentication; do not commit real passwords or production secrets.

## Build and run

From this directory in PowerShell, VS Code terminal, or a Visual Studio Developer PowerShell:

```powershell
dotnet new winforms -n AmbulanceDispatchDesktop -f net10.0
dotnet add package Microsoft.Data.SqlClient
dotnet add package BCrypt.Net-Next
dotnet build
dotnet run
```

The repository is already a WinForms project with the package references installed; do not run `dotnet new` over these existing files. .NET 10 Windows Desktop SDK and Windows are required.

## Pages and role behavior

1. Login / switch user
2. Command center with current KPIs and recent logs
3. Emergency intake with required-field validation
4. Severity-ordered queue and transactional assignment
5. Active dispatch stages with timestamp updates
6. Fleet availability and new ambulance entry (Admin)
7. Incident closure, ambulance release, and automatic queued reassignment
8. Searchable/filterable emergency history and filtered CSV export
9. Response-time/severity analytics and full CSV export
10. Profile, shift duration, SQL health check, demo seed, and admin user creation

All pages are hosted by the main shell with persistent sidebar navigation and active-page highlighting. Long views use AutoScroll and animated wheel scrolling. Fleet controls and user creation/activation management are restricted to Admin accounts; Dispatchers can intake calls, dispatch, progress, and close incidents.

## Structure

```text
AmbulanceDispatchDesktop.csproj
Program.cs
MainForm.cs
Views.cs
Models.cs
Data\DispatchRepository.cs
Services\DispatchQueueService.cs
appsettings.json
database\AmbulanceDispatchDB.sql
```
