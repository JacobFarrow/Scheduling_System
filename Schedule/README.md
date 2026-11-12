# Team Schedule

A web app for a team to enter their weekly working hours, see each other's schedules, and for bosses to
add meetings and look back at hours.

- **Coworkers** enter their hours week by week on a calendar (drag to add). A block can be set to
  repeat every week. They can see the whole team's hours and the meetings they're invited to.
- **Bosses** don't keep a schedule. They add people, create meetings (and see who's working at that time),
  and use **Reports** to look back at hours and meetings, with an Excel download.

Built with .NET 10, Blazor (interactive server), MudBlazor, Entity Framework Core and SQLite.
Sign-in uses ASP.NET Core Identity (email + password, stored in the app's own database).

## Running it on your PC

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet run --project Schedule.BlazorWebApp --launch-profile http
```

Then open http://localhost:5048.

In **Development** the app creates a local database file (`Schedule.BlazorWebApp/schedule-dev.db`) and fills it
with sample accounts, hours and meetings. The sign-in page shows **"Testing on your PC: sign in as"** buttons so you
can switch between a boss and coworkers without typing passwords. Delete the `.db` file to start fresh.

## Projects

| Project | What's in it |
|---|---|
| `Schedule.Core` | The schedule data (people, shifts, meetings) and the rules (weeks, repeating hours, reports). |
| `Schedule.Infrastructure` | The database (SQLite via Entity Framework Core), sign-in account tables, and the clock. |
| `Schedule.BlazorWebApp` | The website: pages, calendar, sign-in, People, Reports and Excel export. |
| `Schedule.Core.Test`, `Schedule.Infrastructure.Test` | Automated tests. |

See [docs/DataModel.md](docs/DataModel.md) for how the data fits together.

## Setting it up somewhere new

1. Publish: `dotnet publish Schedule.BlazorWebApp -c Release -o publish`
2. Copy the `publish` folder to the server and run `Schedule.BlazorWebApp` (or host it in IIS / as a service).
3. Open the site. With no accounts yet, it asks you to **create the first boss account**.
4. Sign in as that boss and add everyone else on the **People** page. Each person gets a temporary password
   to pass on, and chooses their own the first time they sign in.

### Settings (`Schedule.BlazorWebApp/appsettings.json`)

| Setting | What it does |
|---|---|
| `AppTitle` / `AppSubtitle` | The name shown in the header (e.g. your department). |
| `TimeZone` | The team's time zone, e.g. `Mountain Standard Time` or `America/Denver`. |
| `ConnectionStrings:ConnectionString` | Where the SQLite database file lives. **Back this file up** – it holds all the data. |

The database is created and updated automatically when the app starts.

## Accounts and passwords

- Passwords: at least 8 characters with at least one number.
- 5 wrong passwords in a row locks the account for 10 minutes.
- Forgotten password: a boss uses **Reset password** on the People page.
- Someone leaving: a boss **disables** them. They can't sign in and drop off the team calendar, but their past
  hours stay in Reports.
