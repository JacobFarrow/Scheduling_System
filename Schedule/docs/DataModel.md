# Schedule – Data Plan

This is the plan for what the scheduling system stores and how the pieces relate.
Each **entity** below is a C# class in `Schedule.Core/Entities` and a table in the database.

## Decisions this is based on

| Question | Decision |
|---|---|
| Does a schedule repeat weekly? | **Per week by default.** Most people work different hours each week. Any block can optionally be switched to **"Repeat every week"**. |
| More than one block of hours per day? | **Yes**: e.g. Mon 8–11am and 2–5pm. |
| Who is a meeting for? | **Pick who attends**: the boss chooses the coworkers. |
| Do schedule edits need approval? | **No**: coworkers edit freely; bosses can see everything. |

## Who can do what

| Person | Login role (from `Security.cs`) | Policy | Can do |
|---|---|---|---|
| Coworker | `Users.Employee` | `Staff` + `Worker` | See and edit **their own** hours. See the team's hours and the meetings they're invited to. |
| Boss | `Users.Admin` | `Staff` + `Boss` | **No schedule of their own.** See everyone's hours, create/edit/delete meetings, and look back with Reports (Excel download). If someone has both roles, boss wins. |

## The entities

Most entities inherit from `AuditableEntity`, so every row automatically records
**who** created/changed it and **when** (`CreatedOn`, `CreatedByName`, `LastUpdatedOn`, ...).

### 1. `Employee` – a person on the team
| Field | Type | Notes |
|---|---|---|
| Id | int | Primary key (auto number) |
| INumber | string | Comes from their login. Unique. Used to match the signed-in user to their row. |
| Name | string | Full name from their login (kept up to date each visit). |
| IsActive | bool | Set to false when someone leaves (instead of deleting them and losing history). |
| IsBoss | bool | Bosses don't keep a schedule: they're left off the team calendar, invite lists and reports. Kept in step with their login role (`Users.Admin`). |

> The row is created automatically the first time someone opens their schedule.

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

### 4. `Meeting` – a meeting or event a boss adds
| Field | Type | Notes |
|---|---|---|
| Id | int | |
| Title | string | |
| Description | string? | |
| Location | string? | |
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

## How they connect

```mermaid
erDiagram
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
- Time zones: everything is Rexburg local time (the template's `IClock` already uses Rexburg time)
