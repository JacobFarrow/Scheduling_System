# Team Schedule

A web app for teams to enter their weekly working hours, see each other's schedules, and for supervisors to
add meetings and look back at hours. Several separate **groups** (teams) can use the same app; each group only
ever sees its own people, hours, meetings and reports.

- **Everyone** enters their hours week by week on a calendar (drag to add). A block can be set to
  repeat every week. Everyone can see their group's hours and add meetings (and see who's working at that time).
- **Employees** see the meetings they're invited to or created, and can change only meetings they created.
  They can see who's in their group on the People page and add saved meeting locations.
  An employee is in one group.
- **Supervisors** also see and change every meeting, add people, and use **Reports** to look back at hours and
  meetings, with an Excel download. A supervisor can be in several groups and switch between them from the header.
- **My profile** (from the account menu): change your name, email, colour and photo, and choose whether
  My Schedule and Team open as a calendar, roster or list.

Built with .NET 10, Blazor (interactive server), MudBlazor and Entity Framework Core. The database is a SQLite file
when running on your PC and Azure SQL on the live site.
Sign-in uses ASP.NET Core Identity (email + password, stored in the app's own database).

## Running it on your PC

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project Schedule.BlazorWebApp --launch-profile http
```

Then open http://localhost:5048.

In **Development** the app creates a local database file (`Schedule.BlazorWebApp/schedule-dev.db`) and fills it
with two sample groups (Front Desk and Library), their people, hours and meetings. Windy supervises both groups.
The sign-in page shows **"Testing on your PC: sign in as"** buttons so you can switch between supervisors and
employees without typing passwords. Delete the `.db` file to start fresh.

To see what a **brand-new install** looks like (no accounts at all), use the `first-run` profile. It uses its own
database file, adds no sample data, and wipes itself every time it starts:

```bash
dotnet run --project Schedule.BlazorWebApp --launch-profile first-run
```

Then open http://localhost:5049.

## Branches

- **`main`**: the real app, with no test accounts or sample data. This is what gets hosted.
- **`testing`** (this branch): the same app plus the testing helpers above: sample groups and people, the
  quick sign-in buttons, and the `first-run` profile.

Build new features here on `testing`, then bring them into `main`:

```bash
git switch main
git merge testing
```

If the merge brings back any testing helpers (or reports a conflict in those files), keep `main`'s version without them.
Never merge `main` into `testing`, because that would delete the helpers here.

Run the automated tests with:

```bash
dotnet test
```

## Projects

| Project | What's in it |
|---|---|
| `Schedule.Core` | The schedule data (groups, people, shifts, meetings) and the rules (weeks, repeating hours, reports, join codes). |
| `Schedule.Infrastructure` | The database (SQLite on your PC, SQL Server / Azure SQL on the live site, via Entity Framework Core), sign-in account tables, and the clock. |
| `Schedule.BlazorWebApp` | The website: pages, calendar, sign-in and sign-up, People, Reports and Excel export. |
| `Schedule.Core.Test`, `Schedule.Infrastructure.Test` | Automated tests. |

See [docs/DataModel.md](docs/DataModel.md) for how the data fits together.

## Setting it up somewhere new

The live site runs on **Azure** (App Service + Azure SQL). Every push to `main` builds the app, runs the tests
and puts the new version live through GitHub Actions. **[docs/Hosting.md](docs/Hosting.md)** has the step-by-step setup.

Once the site is up:

1. Open the site and press **Create supervisor account**. Choose **Create a new group** and give it a name.
   (On a brand-new install with no accounts, the site opens this page by itself.)
2. Add your employees on the **People** page. Each person gets a temporary password to pass on, and chooses
   their own the first time they sign in.
3. Other supervisors: give them the group's **join code** (shown on the People page). They press
   **Create supervisor account**, choose **Join a group** and type the code. Supervisors who already have an
   account join from the group menu in the header instead.

### Settings (`Schedule.BlazorWebApp/appsettings.json`)

| Setting | What it does |
|---|---|
| `AppTitle` / `AppSubtitle` | The name shown in the header (e.g. your department). |
| `TimeZone` | The team's time zone, e.g. `Mountain Standard Time` or `America/Denver`. |
| `Database:Provider` | `Sqlite` (default, a single file; used on your PC) or `SqlServer` (Azure SQL; set in `appsettings.Production.json`). |
| `ConnectionStrings:ConnectionString` | Where the database is: the SQLite file name, or on Azure the SQL connection string (set on the App Service, never in the code). |

The database is created and updated automatically when the app starts.

## Accounts, groups and passwords

- Passwords: at least 8 characters with at least one number.
- 5 wrong passwords in a row locks the account for 10 minutes.
- Forgotten password: a supervisor uses **Reset password** on the People page.
- Join codes: anyone with a group's code can join it as a supervisor, so keep it private. **New code** on the
  People page replaces it straight away (people already in the group stay in it).
- Someone leaving: a supervisor **removes** them from the group. Their past hours stay in Reports. An employee
  who's removed can't sign in any more; a supervisor can still sign in if they're in other groups.
- Sign-ins are re-checked every minute, so removing someone or changing their role takes effect almost straight away.
