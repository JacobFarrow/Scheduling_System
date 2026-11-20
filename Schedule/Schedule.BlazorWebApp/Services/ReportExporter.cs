using Schedule.Core.Entities;
using Schedule.Core.Services;
using ClosedXML.Excel;
using Schedule.BlazorWebApp.Common;

namespace Schedule.BlazorWebApp.Services;

/// <summary>
/// Turns an <see cref="HoursReport"/> into an Excel file with four sheets:
/// <list type="bullet">
/// <item><b>Hours by week</b>: one row per person, one column per week.</item>
/// <item><b>Hours by day</b>: one row per person, one column per day, with their times in each cell.</item>
/// <item><b>Timesheet</b>: every block of hours (date, start, end, hours), with weekly and overall totals per person.</item>
/// <item><b>Meetings</b>: every meeting in the dates.</item>
/// </list>
/// </summary>
public class ReportExporter
{
    private static readonly XLColor HeaderBlue = XLColor.FromHtml("#006EB6");
    private static readonly XLColor WeekendGrey = XLColor.FromHtml("#F1F5F9");
    private static readonly XLColor SubtotalFill = XLColor.FromHtml("#E6F1FA");
    private static readonly XLColor TotalFill = XLColor.FromHtml("#CFE3F3");
    private static readonly XLColor Muted = XLColor.FromHtml("#64748B");

    /// <summary>Each sheet starts with a title and the dates, then the table's headings on this row.</summary>
    private const int HeaderRow = 4;

    public byte[] ToExcel(HoursReport report, string groupName)
    {
        using var workbook = new XLWorkbook();

        AddHoursByWeekSheet(workbook, report, groupName);
        AddHoursByDaySheet(workbook, report, groupName);
        AddTimesheetSheet(workbook, report, groupName);
        AddMeetingsSheet(workbook, report, groupName);
        AddDayReportsSheet(workbook, report, groupName);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static string FileName(HoursReport report) =>
        $"Schedule hours {report.From:yyyy-MM-dd} to {report.To:yyyy-MM-dd}.xlsx";

    // ---------- Hours by week ----------

    /// <summary>One row per person, one column per week, plus totals.</summary>
    private static void AddHoursByWeekSheet(XLWorkbook workbook, HoursReport report, string groupName)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Hours by week");
        int totalCol = 2 + report.Weeks.Count;
        AddTitle(sheet, report, groupName, "Hours by week", totalCol);

        sheet.Cell(HeaderRow, 1).Value = "Name";
        for (int w = 0; w < report.Weeks.Count; w++)
        {
            sheet.Cell(HeaderRow, 2 + w).Value = $"Week of {report.Weeks[w]:MMM d}";
        }
        sheet.Cell(HeaderRow, totalCol).Value = "Total";

        int row = HeaderRow + 1;
        foreach (PersonHours person in report.People)
        {
            sheet.Cell(row, 1).Value = person.Employee.Name;
            for (int w = 0; w < report.Weeks.Count; w++)
            {
                sheet.Cell(row, 2 + w).Value = person.HoursByWeek.GetValueOrDefault(report.Weeks[w]);
            }
            sheet.Cell(row, totalCol).FormulaA1 = $"SUM({sheet.Cell(row, 2).Address}:{sheet.Cell(row, totalCol - 1).Address})";
            row++;
        }

        AddTotalsRow(sheet, row, 2, totalCol);
        sheet.Range(HeaderRow + 1, 2, row, totalCol).Style.NumberFormat.Format = "General";
        sheet.Column(totalCol).Style.Font.Bold = true;

        StyleHeader(sheet, totalCol);
    }

    // ---------- Hours by day ----------

    /// <summary>
    /// One row per person, one column per day. Each cell shows that day's hours (a number, so it adds up),
    /// and a note on the row underneath shows when they were, like "9:00 AM–12:00 PM, 1:00–5:00 PM".
    /// </summary>
    private static void AddHoursByDaySheet(XLWorkbook workbook, HoursReport report, string groupName)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Hours by day");
        List<DateOnly> days = Enumerable.Range(0, report.To.DayNumber - report.From.DayNumber + 1)
            .Select(i => report.From.AddDays(i))
            .Where(WorkWeek.IsWorkDay) // Monday to Friday only
            .ToList();
        int totalCol = 2 + days.Count;
        AddTitle(sheet, report, groupName, "Hours by day (with times)", totalCol);

        sheet.Cell(HeaderRow, 1).Value = "Name";
        for (int d = 0; d < days.Count; d++)
        {
            sheet.Cell(HeaderRow, 2 + d).Value = days[d].ToString("ddd MMM d");
        }
        sheet.Cell(HeaderRow, totalCol).Value = "Total";

        ILookup<(int, DateOnly), ShiftOccurrence> byPersonDay = report.Shifts.ToLookup(s => (s.EmployeeId, s.Date));

        // Each person gets two rows: their hours, then the times those hours were
        int row = HeaderRow + 1;
        var hourRows = new List<int>();
        foreach (PersonHours person in report.People)
        {
            sheet.Cell(row, 1).Value = person.Employee.Name;
            sheet.Cell(row + 1, 1).Value = "   times";
            sheet.Cell(row + 1, 1).Style.Font.FontColor = Muted;

            for (int d = 0; d < days.Count; d++)
            {
                List<ShiftOccurrence> blocks = byPersonDay[(person.Employee.Id, days[d])].OrderBy(s => s.StartTime).ToList();
                if (blocks.Count == 0)
                {
                    continue;
                }

                sheet.Cell(row, 2 + d).Value = blocks.Sum(s => s.Hours);
                sheet.Cell(row + 1, 2 + d).Value = string.Join("\n", blocks.Select(s => TimeRange(s.StartTime, s.EndTime)));
            }
            sheet.Cell(row, totalCol).FormulaA1 = $"SUM({sheet.Cell(row, 2).Address}:{sheet.Cell(row, totalCol - 1).Address})";

            IXLRange timesRow = sheet.Range(row + 1, 1, row + 1, totalCol);
            timesRow.Style.Font.FontColor = Muted;
            timesRow.Style.Font.FontSize = 9;
            timesRow.Style.Alignment.WrapText = true;
            timesRow.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            timesRow.Style.Border.BottomBorder = XLBorderStyleValues.Hair;
            timesRow.Style.Border.BottomBorderColor = XLColor.FromHtml("#CBD5E1");

            hourRows.Add(row);
            row += 2;
        }

        // Totals: add up only the hours rows (not the times rows underneath them)
        sheet.Cell(row, 1).Value = "Total";
        for (int col = 2; col <= totalCol; col++)
        {
            sheet.Cell(row, col).FormulaA1 = hourRows.Count == 0
                ? "0"
                : $"SUM({string.Join(",", hourRows.Select(r => sheet.Cell(r, col).Address.ToString()))})";
        }
        StyleTotalsRow(sheet, row, totalCol);

        // Weekends shaded so the weeks are easy to see
        for (int d = 0; d < days.Count; d++)
        {
            if (days[d].DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                sheet.Range(HeaderRow + 1, 2 + d, row, 2 + d).Style.Fill.BackgroundColor = WeekendGrey;
            }
        }

        sheet.Range(HeaderRow + 1, 2, row, totalCol).Style.NumberFormat.Format = "General";
        sheet.Range(HeaderRow + 1, 2, row, totalCol).Style.Alignment.Horizontal = XLAlignmentHorizontalValues.Center;
        sheet.Column(totalCol).Style.Font.Bold = true;

        StyleHeader(sheet, totalCol, freezeFirstColumn: true);
        for (int col = 2; col < totalCol; col++)
        {
            sheet.Column(col).Width = 17; // fits "12:30 PM–5:00 PM"
        }
    }

    // ---------- Timesheet ----------

    /// <summary>
    /// Every block of hours, one per row, grouped by person and week, with a total after each week
    /// and each person. Handy for payroll.
    /// </summary>
    private static void AddTimesheetSheet(XLWorkbook workbook, HoursReport report, string groupName)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Timesheet");
        string[] headers = ["Name", "Week of", "Date", "Day", "Start", "End", "Hours", "Repeats weekly"];
        const int hoursCol = 7;
        AddTitle(sheet, report, groupName, "Timesheet", headers.Length);

        for (int i = 0; i < headers.Length; i++)
        {
            sheet.Cell(HeaderRow, i + 1).Value = headers[i];
        }

        int row = HeaderRow + 1;
        var personTotalRows = new List<int>();
        foreach (PersonHours person in report.People)
        {
            List<ShiftOccurrence> theirs = report.Shifts
                .Where(s => s.EmployeeId == person.Employee.Id)
                .OrderBy(s => s.Date).ThenBy(s => s.StartTime)
                .ToList();
            if (theirs.Count == 0)
            {
                continue;
            }

            var weekTotalRows = new List<int>();
            foreach (IGrouping<DateOnly, ShiftOccurrence> week in theirs.GroupBy(s => ScheduleService.WeekStartOf(s.Date)))
            {
                int firstRow = row;
                foreach (ShiftOccurrence s in week)
                {
                    sheet.Cell(row, 1).Value = person.Employee.Name;
                    sheet.Cell(row, 2).Value = week.Key.ToDateTime(TimeOnly.MinValue);
                    sheet.Cell(row, 3).Value = s.Date.ToDateTime(TimeOnly.MinValue);
                    sheet.Cell(row, 4).Value = s.Date.DayOfWeek.ToString();
                    sheet.Cell(row, 5).Value = s.StartTime.ToTimeSpan();
                    sheet.Cell(row, 6).Value = s.EndTime.ToTimeSpan();
                    sheet.Cell(row, hoursCol).Value = s.Hours;
                    sheet.Cell(row, 8).Value = s.IsRecurring ? "Yes" : "";
                    row++;
                }

                // Week subtotal
                sheet.Cell(row, 1).Value = person.Employee.Name;
                sheet.Cell(row, 4).Value = $"Week of {week.Key:MMM d} total";
                sheet.Cell(row, hoursCol).FormulaA1 = $"SUM({sheet.Cell(firstRow, hoursCol).Address}:{sheet.Cell(row - 1, hoursCol).Address})";
                IXLRange sub = sheet.Range(row, 1, row, headers.Length);
                sub.Style.Fill.BackgroundColor = SubtotalFill;
                sub.Style.Font.Italic = true;
                sheet.Cell(row, hoursCol).Style.Font.Bold = true;
                weekTotalRows.Add(row);
                row++;
            }

            // Person total
            sheet.Cell(row, 1).Value = person.Employee.Name;
            sheet.Cell(row, 4).Value = "Total";
            sheet.Cell(row, hoursCol).FormulaA1 =
                $"SUM({string.Join(",", weekTotalRows.Select(r => sheet.Cell(r, hoursCol).Address.ToString()))})";
            IXLRange total = sheet.Range(row, 1, row, headers.Length);
            total.Style.Fill.BackgroundColor = TotalFill;
            total.Style.Font.Bold = true;
            personTotalRows.Add(row);
            row += 2; // a blank row between people
        }

        // Everyone
        if (personTotalRows.Count > 1)
        {
            sheet.Cell(row, 1).Value = "Everyone";
            sheet.Cell(row, 4).Value = "Total";
            sheet.Cell(row, hoursCol).FormulaA1 =
                $"SUM({string.Join(",", personTotalRows.Select(r => sheet.Cell(r, hoursCol).Address.ToString()))})";
            StyleTotalsRow(sheet, row, headers.Length);
        }
        else if (personTotalRows.Count == 0)
        {
            sheet.Cell(row, 1).Value = "No hours in these dates.";
            sheet.Cell(row, 1).Style.Font.FontColor = Muted;
        }

        sheet.Column(2).Style.NumberFormat.Format = "mmm d";
        sheet.Column(3).Style.NumberFormat.Format = "ddd mmm d, yyyy";
        sheet.Column(5).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(6).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(hoursCol).Style.NumberFormat.Format = "General";

        StyleHeader(sheet, headers.Length);
        sheet.SetAutoFilter();
    }

    // ---------- Meetings ----------

    private static void AddMeetingsSheet(XLWorkbook workbook, HoursReport report, string groupName)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Meetings");
        string[] headers = ["Date", "Day", "Start", "End", "Hours", "Title", "Type", "Location", "Invited", "Notes"];
        AddTitle(sheet, report, groupName, "Meetings", headers.Length);

        for (int i = 0; i < headers.Length; i++)
        {
            sheet.Cell(HeaderRow, i + 1).Value = headers[i];
        }

        int row = HeaderRow + 1;
        foreach (Meeting m in report.Meetings)
        {
            sheet.Cell(row, 1).Value = m.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = m.Date.DayOfWeek.ToString();
            sheet.Cell(row, 3).Value = m.StartTime.ToTimeSpan();
            sheet.Cell(row, 4).Value = m.EndTime.ToTimeSpan();
            sheet.Cell(row, 5).Value = (m.EndTime - m.StartTime).TotalHours;
            sheet.Cell(row, 6).Value = m.Title;
            sheet.Cell(row, 7).Value = m.Type.ToString();
            sheet.Cell(row, 8).Value = m.Location ?? "";
            sheet.Cell(row, 9).Value = string.Join(", ", m.Attendees.Select(a => a.Employee?.Name).OfType<string>().OrderBy(n => n));
            sheet.Cell(row, 10).Value = m.Description ?? "";
            row++;
        }

        if (report.Meetings.Count == 0)
        {
            sheet.Cell(row, 1).Value = "No meetings in these dates.";
            sheet.Cell(row, 1).Style.Font.FontColor = Muted;
        }

        sheet.Column(1).Style.NumberFormat.Format = "ddd mmm d, yyyy";
        sheet.Column(3).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(4).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(5).Style.NumberFormat.Format = "General";

        StyleHeader(sheet, headers.Length);
    }

    // ---------- Day reports ----------

    /// <summary>Each day someone worked: whether their day report came in, when, and what it said.</summary>
    private static void AddDayReportsSheet(XLWorkbook workbook, HoursReport report, string groupName)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Day reports");
        string[] headers = ["Date", "Day", "Person", "Hours", "Report", "Sent at", "What they did", "Cards worked on"];
        AddTitle(sheet, report, groupName, "Day reports", headers.Length);

        for (int i = 0; i < headers.Length; i++)
        {
            sheet.Cell(HeaderRow, i + 1).Value = headers[i];
        }

        int row = HeaderRow + 1;
        foreach (DayReportRow r in report.DayReports.OrderBy(r => r.Date).ThenBy(r => r.Employee.Name))
        {
            sheet.Cell(row, 1).Value = r.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = r.Date.DayOfWeek.ToString();
            sheet.Cell(row, 3).Value = r.Employee.Name;
            sheet.Cell(row, 4).Value = r.Hours;
            sheet.Cell(row, 5).Value = r.Status switch
            {
                DayReportStatus.Sent => "Sent",
                DayReportStatus.Missing => "Not sent",
                _ => "Due today"
            };
            if (r.Report != null)
            {
                sheet.Cell(row, 6).Value = r.Report.SubmittedOn.DateTime;
                sheet.Cell(row, 7).Value = string.Join("\n", DayReportService.Lines(r.Report.Text).Select(l => "• " + l));
                sheet.Cell(row, 8).Value = string.Join("\n", r.Report.Cards.Select(c => c.TaskCard?.Title).OfType<string>());
            }

            XLColor? fill = r.Status switch
            {
                DayReportStatus.Missing => XLColor.FromHtml("#FEE2E2"),
                _ => null
            };
            if (fill != null)
            {
                sheet.Cell(row, 5).Style.Fill.BackgroundColor = fill;
            }
            row++;
        }

        if (report.DayReports.Count == 0)
        {
            sheet.Cell(row, 1).Value = "Nobody worked in these dates.";
            sheet.Cell(row, 1).Style.Font.FontColor = Muted;
        }

        sheet.Column(1).Style.NumberFormat.Format = "ddd mmm d, yyyy";
        sheet.Column(4).Style.NumberFormat.Format = "General";
        sheet.Column(6).Style.NumberFormat.Format = "mmm d, h:mm AM/PM";
        sheet.Column(7).Style.Alignment.WrapText = true;
        sheet.Column(8).Style.Alignment.WrapText = true;
        sheet.Rows().Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;

        StyleHeader(sheet, headers.Length);
        sheet.Column(7).Width = 70;
        sheet.Column(8).Width = 40;
        sheet.SetAutoFilter();
    }

    // ---------- shared pieces ----------

    /// <summary>The sheet's title, group and dates above the table.</summary>
    private static void AddTitle(IXLWorksheet sheet, HoursReport report, string groupName, string title, int columns)
    {
        sheet.Cell(1, 1).Value = string.IsNullOrWhiteSpace(groupName) ? title : $"{title} · {groupName}";
        sheet.Cell(1, 1).Style.Font.Bold = true;
        sheet.Cell(1, 1).Style.Font.FontSize = 14;
        sheet.Cell(2, 1).Value = $"{report.From:dddd, MMMM d, yyyy} to {report.To:dddd, MMMM d, yyyy}";
        sheet.Cell(2, 1).Style.Font.FontColor = Muted;
        sheet.Range(1, 1, 1, Math.Max(columns, 1)).Style.Alignment.WrapText = false;
    }

    private static void AddTotalsRow(IXLWorksheet sheet, int row, int firstCol, int lastCol)
    {
        sheet.Cell(row, 1).Value = "Total";
        for (int col = firstCol; col <= lastCol; col++)
        {
            sheet.Cell(row, col).FormulaA1 = row == HeaderRow + 1
                ? "0"
                : $"SUM({sheet.Cell(HeaderRow + 1, col).Address}:{sheet.Cell(row - 1, col).Address})";
        }
        StyleTotalsRow(sheet, row, lastCol);
    }

    private static void StyleTotalsRow(IXLWorksheet sheet, int row, int lastCol)
    {
        IXLRange totals = sheet.Range(row, 1, row, lastCol);
        totals.Style.Font.Bold = true;
        totals.Style.Border.TopBorder = XLBorderStyleValues.Thin;
        totals.Style.Fill.BackgroundColor = TotalFill;
    }

    private static void StyleHeader(IXLWorksheet sheet, int columns, bool freezeFirstColumn = false)
    {
        IXLRange header = sheet.Range(HeaderRow, 1, HeaderRow, columns);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = HeaderBlue;

        sheet.SheetView.Freeze(HeaderRow, freezeFirstColumn ? 1 : 0);
        sheet.Columns(1, columns).AdjustToContents(HeaderRow, HeaderRow + 500);
        sheet.Column(1).Width = Math.Max(sheet.Column(1).Width, 18);
    }

    /// <summary>"9:00 AM–12:00 PM", or "1:00–5:00 PM" when both are in the afternoon.</summary>
    private static string TimeRange(TimeOnly start, TimeOnly end) =>
        (start.Hour < 12) == (end.Hour < 12)
            ? $"{start:h:mm}–{end:h:mm tt}"
            : $"{start:h:mm tt}–{end:h:mm tt}";
}
