# Schedule – Data Plan

This is the plan for what the scheduling system stores and how the pieces relate.
Each **entity** below is a C# class in `Schedule.Core/Entities` and a table in the database.

## Decisions this is based on

| Question | Decision |
|---|---|
| Does a schedule repeat weekly? | **Per week by default.** Most people work different hours each week. Any block can optionally be switched to **"Repeat every week"**. |
| More than one block of hours per day? | **Yes**: e.g. Mon 8–11am and 2–5pm. |
| Who is a meeting for? | **Pick who attends**: a supervisor chooses the employees. |
| Do schedule edits need approval? | **No**: employees edit freely; supervisors can see everything in their group. |
| More than one team? | **Yes – separate groups.** Each group's data is private to it. Supervisors sign themselves up and create a group or join one with its code; they can be in several groups. Employees are in one group and are added by a supervisor. |

## Who can do what

The supervisor role is called `Boss` in the code; the screens say "Supervisor".

| Person | Account role (from `Security.cs`) | Policy | Can do |
|---|---|---|---|
| Employee | `Employee` | `Staff` | See and edit **their own** hours. See their group's hours and the meetings they're invited to or created. Create meetings; change or delete only meetings they created. See who's in their group on the People page (no join code, no changes) and add saved meeting locations. |
| Supervisor | `Boss` | `Staff` + `Boss` | Everything an employee can do (including their own hours), plus: manage the group's people (People page), see and change every meeting, look back with Reports (Excel download), switch between their groups. |

## Accounts

Sign-in accounts are stored by **ASP.NET Core Identity** in the same database (the `AspNet*` tables):
email, hashed password, role, lockout. Our extra fields live on `AppUser`
(`Schedule.Infrastructure/Identity/AppUser.cs`):

| Field | Notes |
|---|---|
| DisplayName | The person's name, shown in the header. |
| MustChangePassword | True after a supervisor creates the account or resets the password – they must choose their own at next sign-in. |
| CurrentGroupId | The group a supervisor is looking at right now (for supervisors in several groups). |
| Photo | Their profile photo: a small JPEG, shrunk in the browser before upload (empty = none). |
| MyScheduleView / TeamView | How My Schedule and Team open for them ("Calendar", "Roster", "List"), or empty for automatic (list on phones). |

An employee's account has one `Employee` row; a supervisor's account has one per group they're in
(all linked by `Employee.UserId`).

## The entities

Most entities inherit from `AuditableEntity`, so every row automatically records
**who** created/changed it and **when** (`CreatedOn`, `CreatedByName`, `LastUpdatedOn`, ...).

### 0. `Group` – a team using the app
| Field | Type | Notes |
|---|---|---|
| Id | int | Primary key |
| Name | string | e.g. "Front Desk" (supervisors can rename it) |
| JoinCode | string | e.g. "K7QF-2M9P". Unique. Supervisors type it to join; **New code** replaces it. No look-alike characters. |

Every page and query is limited to the signed-in person's current group (see `GroupContext` in the web project).

### 1. `Employee` – a person in a group
| Field | Type | Notes |
|---|---|---|
| Id | int | Primary key (auto number) |
| GroupId | int | The group they're in |
| UserId | string | Their sign-in account's id. Unique together with GroupId (someone can be in a group only once). |
| Name | string | Full name (edited on the People page; kept the same across all their groups). |
| IsActive | bool | False when someone has been removed from the group – kept instead of deleting so history stays in Reports. |
| IsBoss | bool | Supervisors also manage people, see every meeting and use Reports. They keep hours like everyone else. |
| Color | string? | The colour they picked on My profile (one of the app's palette), or empty for an automatic one. Same in all their groups. |
| PhotoVersion | string? | Changes when they upload a new profile photo (empty = no photo). The photo itself is stored on their sign-in account and served at `/photos/{id}` only to people in the same group. |

> Created together with their account (People page or supervisor sign-up), or when a supervisor joins/creates another group.

### 2. `Shift` – a block of working hours
| Field | Type | Notes |
|---|---|---|
| Id | int | |
| EmployeeId | int | Whose hours they are |
| Date | DateOnly | The day of a one-off block, or the **first** day of a repeating one |
| StartTime | TimeOnly | e.g. 09:00 |
| EndTime | TimeOnly | e.g. 12:00 (must be after StartTime) |
| IsRecurring | bool | **Off (normal):** happens only on `Date`. **On:** repeats every week on the same weekday from `Date` on. |
| RepeatUntil | DateOnly? | Last day a repeating block happens. Empty = forever. |

### 3. `ShiftSkip` – "not this week"
When someone moves or removes a repeating block for **just one week**, we don't touch the repeating block itself.
We record a skip for that date (and, if it was moved, add a one-off block in its new spot).

| Field | Type | Notes |
|---|---|---|
| Id | int | |
| ShiftId | int | The repeating shift being skipped |
| Date | DateOnly | The date it doesn't happen |

### 4. `Meeting` – a meeting or event a supervisor adds
| Field | Type | Notes |
|---|---|---|
| Id | int | |
| GroupId | int | The group it belongs to. Only people in that group can be invited. |
| Title | string | |
| Description | string? | |
| Location | string? | Free text. The pop-up offers the group's saved locations (below) but anything can be typed. |
| Type | MeetingType | `Meeting` or `Event` |
| Date | DateOnly | |
| StartTime | TimeOnly | |
| EndTime | TimeOnly | |

### 5. `MeetingAttendee` – who is invited
A "joining" table: one row per person invited to a meeting.

| Field | Type | Notes |
|---|---|---|
| MeetingId | int | |
| EmployeeId | int | |

### 6. `MeetingLocation` – a saved place the group often meets
Quick picks for the Location box, on the People page: anyone in the group can add one; only supervisors can remove one.

| Field | Type | Notes |
|---|---|---|
| Id | int | |
| GroupId | int | Each group has its own list. Unique together with Name. |
| Name | string | Like "Room 214" (up to 100 characters). Removing it doesn't change meetings that already used it. |

## How they connect

```mermaid
erDiagram
    Group ||--o{ Employee : "has members"
    Group ||--o{ Meeting : "has"
    Group ||--o{ MeetingLocation : "saves"
    Employee ||--o{ Shift : "works"
    Shift ||--o{ ShiftSkip : "skipped on"
    Meeting ||--o{ MeetingAttendee : "invites"
    Employee ||--o{ MeetingAttendee : "is invited to"
```

## The key rule: "What are my hours this week?"

```
For an employee and a week (Monday–Sunday):
  1. Every one-off Shift whose Date is in that week
  2. Every repeating Shift that has started (Date <= Sunday) and not ended (RepeatUntil empty or >= Monday),
     placed on its weekday — unless there's a ShiftSkip for that date
  3. Any Meetings in that week where they are an attendee
```

This lives in `ScheduleService.GetWeekAsync`. Hour totals are **calculated**, never stored.

## Changing a repeating block

Like Google/Outlook Calendar, you choose what a change applies to:

| Choice | What happens in the data |
|---|---|
| **Only this week** | Add a `ShiftSkip` for that date (+ a one-off `Shift` in the new spot if it was moved) |
| **This and following weeks** | End the old block (`RepeatUntil` = day before) and start a new repeating block with the new times |
| **Turn "Repeat" off** | Earlier weeks keep it, this week becomes a one-off, future weeks drop it |

## Things we're deliberately leaving out for now
- Approval workflow (decided: not needed)
- Repeating meetings (e.g. "every Tuesday"), which we can add later
- Time zones: everything is in the team's local time zone (the `TimeZone` setting in appsettings.json)
