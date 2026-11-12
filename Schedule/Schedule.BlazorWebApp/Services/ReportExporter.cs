using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Services;
using ClosedXML.Excel;

namespace Byui.Schedule.BlazorWebApp.Services;

/// <summary>
/// Turns an <see cref="HoursReport"/> into an Excel file with three sheets: Hours, Shifts and Meetings.
/// </summary>
public class ReportExporter
{
    private static readonly XLColor HeaderBlue = XLColor.FromHtml("#006EB6");

    public byte[] ToExcel(HoursReport report)
    {
        using var workbook = new XLWorkbook();

        AddHoursSheet(workbook, report);
        AddShiftsSheet(workbook, report);
        AddMeetingsSheet(workbook, report);

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return stream.ToArray();
    }

    public static string FileName(HoursReport report) =>
        $"Schedule hours {report.From:yyyy-MM-dd} to {report.To:yyyy-MM-dd}.xlsx";

    /// <summary>One row per person, one column per week, plus totals.</summary>
    private static void AddHoursSheet(XLWorkbook workbook, HoursReport report)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Hours");

        sheet.Cell(1, 1).Value = "Name";
        sheet.Cell(1, 2).Value = "I-Number";
        for (int w = 0; w < report.Weeks.Count; w++)
        {
            sheet.Cell(1, 3 + w).Value = $"Week of {report.Weeks[w]:MMM d}";
        }
        int totalCol = 3 + report.Weeks.Count;
        sheet.Cell(1, totalCol).Value = "Total";

        int row = 2;
        foreach (PersonHours person in report.People)
        {
            sheet.Cell(row, 1).Value = person.Employee.Name;
            sheet.Cell(row, 2).Value = person.Employee.INumber;
            for (int w = 0; w < report.Weeks.Count; w++)
            {
                sheet.Cell(row, 3 + w).Value = person.HoursByWeek.GetValueOrDefault(report.Weeks[w]);
            }
            sheet.Cell(row, totalCol).Value = person.Total;
            row++;
        }

        // Totals row
        sheet.Cell(row, 1).Value = "Total";
        for (int col = 3; col <= totalCol; col++)
        {
            sheet.Cell(row, col).FormulaA1 = $"SUM({sheet.Cell(2, col).Address}:{sheet.Cell(row - 1, col).Address})";
        }
        sheet.Row(row).Style.Font.Bold = true;
        sheet.Range(row, 1, row, totalCol).Style.Border.TopBorder = XLBorderStyleValues.Thin;

        sheet.Range(2, 3, row, totalCol).Style.NumberFormat.Format = "0.##";
        sheet.Column(totalCol).Style.Font.Bold = true;

        StyleHeader(sheet, totalCol);
    }

    /// <summary>Every block of hours, one per row (handy for payroll).</summary>
    private static void AddShiftsSheet(XLWorkbook workbook, HoursReport report)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Shifts");
        string[] headers = ["Name", "Date", "Day", "Start", "End", "Hours", "Repeats weekly"];
        for (int i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
        }

        Dictionary<int, string> names = report.People.ToDictionary(p => p.Employee.Id, p => p.Employee.Name);

        int row = 2;
        foreach (ShiftOccurrence s in report.Shifts.OrderBy(s => names.GetValueOrDefault(s.EmployeeId)).ThenBy(s => s.Date).ThenBy(s => s.StartTime))
        {
            sheet.Cell(row, 1).Value = names.GetValueOrDefault(s.EmployeeId, "");
            sheet.Cell(row, 2).Value = s.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 3).Value = s.Date.DayOfWeek.ToString();
            sheet.Cell(row, 4).Value = s.StartTime.ToTimeSpan();
            sheet.Cell(row, 5).Value = s.EndTime.ToTimeSpan();
            sheet.Cell(row, 6).Value = s.Hours;
            sheet.Cell(row, 7).Value = s.IsRecurring ? "Yes" : "";
            row++;
        }

        sheet.Column(2).Style.NumberFormat.Format = "yyyy-mm-dd";
        sheet.Column(4).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(5).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(6).Style.NumberFormat.Format = "0.##";

        StyleHeader(sheet, headers.Length);
    }

    private static void AddMeetingsSheet(XLWorkbook workbook, HoursReport report)
    {
        IXLWorksheet sheet = workbook.Worksheets.Add("Meetings");
        string[] headers = ["Date", "Start", "End", "Title", "Type", "Location", "Invited", "Notes"];
        for (int i = 0; i < headers.Length; i++)
        {
            sheet.Cell(1, i + 1).Value = headers[i];
        }

        int row = 2;
        foreach (Meeting m in report.Meetings)
        {
            sheet.Cell(row, 1).Value = m.Date.ToDateTime(TimeOnly.MinValue);
            sheet.Cell(row, 2).Value = m.StartTime.ToTimeSpan();
            sheet.Cell(row, 3).Value = m.EndTime.ToTimeSpan();
            sheet.Cell(row, 4).Value = m.Title;
            sheet.Cell(row, 5).Value = m.Type.ToString();
            sheet.Cell(row, 6).Value = m.Location ?? "";
            sheet.Cell(row, 7).Value = string.Join(", ", m.Attendees.Select(a => a.Employee?.Name).OfType<string>().OrderBy(n => n));
            sheet.Cell(row, 8).Value = m.Description ?? "";
            row++;
        }

        sheet.Column(1).Style.NumberFormat.Format = "yyyy-mm-dd";
        sheet.Column(2).Style.NumberFormat.Format = "h:mm AM/PM";
        sheet.Column(3).Style.NumberFormat.Format = "h:mm AM/PM";

        StyleHeader(sheet, headers.Length);
    }

    private static void StyleHeader(IXLWorksheet sheet, int columns)
    {
        IXLRange header = sheet.Range(1, 1, 1, columns);
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = HeaderBlue;

        sheet.SheetView.FreezeRows(1);
        sheet.Columns(1, columns).AdjustToContents();
    }
}
