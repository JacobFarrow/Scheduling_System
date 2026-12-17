using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Entities.Common
{
    /// <summary>
    /// The database, through Entity Framework Core, without tying the services to SQLite or SQL Server.
    /// Get one from <see cref="IApplicationDbContextFactory"/> for each job and dispose it when the job is done.
    /// </summary>
    public interface IApplicationDbContext : IDisposable, IAsyncDisposable
    {
        DbSet<Group> Groups { get; }
        DbSet<Employee> Employees { get; }
        DbSet<Shift> Shifts { get; }
        DbSet<ShiftSkip> ShiftSkips { get; }
        DbSet<Meeting> Meetings { get; }
        DbSet<MeetingAttendee> MeetingAttendees { get; }
        DbSet<MeetingLocation> MeetingLocations { get; }
        DbSet<Announcement> Announcements { get; }
        DbSet<SpiritualThought> SpiritualThoughts { get; }
        DbSet<ThoughtResponse> ThoughtResponses { get; }
        DbSet<Notification> Notifications { get; }
        DbSet<Holiday> Holidays { get; }
        DbSet<DayReport> DayReports { get; }
        DbSet<DayReportCard> DayReportCards { get; }
        DbSet<TaskCard> TaskCards { get; }
        DbSet<TaskCardPerson> TaskCardPeople { get; }
        DbSet<TaskChecklistItem> TaskChecklistItems { get; }
        DbSet<TaskComment> TaskComments { get; }
        DbSet<TaskEvent> TaskEvents { get; }
        DbSet<TaskAttachment> TaskAttachments { get; }
        DbSet<TaskProject> TaskProjects { get; }
        DbSet<Doc> Docs { get; }
        DbSet<DocVersion> DocVersions { get; }
        DbSet<DocFolder> DocFolders { get; }
        DbSet<DocFeedback> DocFeedback { get; }
        DbSet<WorkTeam> WorkTeams { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken());

        /// <summary>Lets a service run several changes as one all-or-nothing transaction.</summary>
        Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }
    }
}
