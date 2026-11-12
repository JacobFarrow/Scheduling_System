# Schedule – Data Plan

This is the plan for what the scheduling system stores and how the pieces relate.
Each **entity** below becomes a C# class in `Schedule.Core/Entities` and a table in the database.

## Decisions this is based on

| Question | Decision |
|---|---|
| Does a schedule repeat weekly? | **Default + changes**: each person has a standard weekly pattern, and can change individual days. |
| More than one block of hours per day? | **Yes**: e.g. Mon 8–11am and 2–5pm. |
| Who is a meeting for? | **Pick who attends**: the boss chooses the coworkers. |
| Do schedule edits need approval? | **No**: coworkers edit freely; bosses can see everything. |

## Who can do what

| Person | Login role (from `Security.cs`) | Can do |
|---|---|---|
| Coworker | `Users.Employee` | See and edit **their own** default pattern and day changes. See meetings they're invited to. |
| Boss | `Users.Admin` | See **everyone's** schedules. Create, edit, and delete meetings/events and choose attendees. |

## The entities

All entities inherit from `AuditableEntity`, so every row automatically records
**who** created/changed it and **when** (`CreatedOn`, `CreatedByName`, `LastUpdatedOn`, ...).

### 1. `Employee` – a person on the team
| Field | Type | Notes |
|---|---|---|
| Id | int | Primary key (auto number) |
| INumber | string | Comes from their login. Unique. Used to match the logged-in user to their row. |
| Name | string | Full name from their login (kept up to date each visit). |
| IsActive | bool | Set to false when someone leaves (instead of deleting them and losing history). |

> The row is created automatically the first time someone logs in.

### 2. `DefaultShift` – the standard weekly pattern
One row per block of hours. Multiple rows on the same day = split shift.

| Field | Type | Notes |
|---|---|---|
| Id | int | |
| EmployeeId | int | Whose shift it is |
| DayOfWeek | DayOfWeek | Monday, Tuesday, ... |
| StartTime | TimeOnly | e.g. 08:00 |
| EndTime | TimeOnly | e.g. 11:00 (must be after StartTime) |

*Example:* Jacob works Mon 8–11 and 2–5, Tue 9–5 → three `DefaultShift` rows.

### 3. `DayOverride` – "this specific date is different"
Used when a single day doesn't follow the default pattern.

| Field | Type | Notes |
|---|---|---|
| Id | int | |
| EmployeeId | int | |
| Date | DateOnly | e.g. 2026-11-25. One override per employee per date. |
| Note | string? | Optional, e.g. "Dentist", "Thanksgiving" |

### 4. `DayOverrideBlock` – the hours for that changed day
| Field | Type | Notes |
|---|---|---|
| Id | int | |
| DayOverrideId | int | Which override it belongs to |
| StartTime | TimeOnly | |
| EndTime | TimeOnly | |

> **Zero blocks = day off.** An override with no blocks means "not working that day".

### 5. `Meeting` – a meeting or event a boss adds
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

### 6. `MeetingAttendee` – who is invited
A "joining" table: one row per person invited to a meeting.

| Field | Type | Notes |
|---|---|---|
| MeetingId | int | |
| EmployeeId | int | |

## How they connect

```mermaid
erDiagram
    Employee ||--o{ DefaultShift : "has weekly pattern"
    Employee ||--o{ DayOverride : "changes a date"
    DayOverride ||--o{ DayOverrideBlock : "new hours"
    Meeting ||--o{ MeetingAttendee : "invites"
    Employee ||--o{ MeetingAttendee : "is invited to"
```

## The key rule: "What are my hours on a given date?"

```
For an employee on a date:
  1. Is there a DayOverride for that date?
       YES -> use its DayOverrideBlocks (none = day off)
       NO  -> use the DefaultShifts for that day of the week
  2. Add any Meetings on that date where they are an attendee
```

Hour totals (per day / per week) are **calculated** from the blocks, not stored, so they can never get out of sync.

## Things we're deliberately leaving out for now
- Approval workflow (decided: not needed)
- Repeating meetings (e.g. "every Tuesday"), which we can add later
- Time zones: everything is Rexburg local time (the template's `IClock` already uses Rexburg time)
