using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Schedule.Core.Common;
using Schedule.Core.Entities;
using Schedule.Core.Entities.Common;
using Schedule.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Schedule.Infrastructure.Persistence
{
    /// <summary>
    /// The database: our schedule tables (from the Core project) plus the sign-in account tables
    /// that ASP.NET Core Identity needs (users, roles, ...).
    /// </summary>
    public class ApplicationDbContext : IdentityDbContext<AppUser>, IApplicationDbContext
    {
        private readonly IClock _clock;
        private readonly ICurrentUserService _currentUserService;

        public DbSet<Group> Groups { get; set; }
        public DbSet<Employee> Employees { get; set; }
        public DbSet<Shift> Shifts { get; set; }
        public DbSet<ShiftSkip> ShiftSkips { get; set; }
        public DbSet<Meeting> Meetings { get; set; }
        public DbSet<MeetingAttendee> MeetingAttendees { get; set; }
        public DbSet<MeetingLocation> MeetingLocations { get; set; }
        public DbSet<Announcement> Announcements { get; set; }
        public DbSet<SpiritualThought> SpiritualThoughts { get; set; }
        public DbSet<ThoughtResponse> ThoughtResponses { get; set; }
        public DbSet<Notification> Notifications { get; set; }
        public DbSet<Holiday> Holidays { get; set; }
        public DbSet<DayReport> DayReports { get; set; }
        public DbSet<DayReportCard> DayReportCards { get; set; }
        public DbSet<TaskCard> TaskCards { get; set; }
        public DbSet<TaskCardPerson> TaskCardPeople { get; set; }
        public DbSet<TaskChecklistItem> TaskChecklistItems { get; set; }
        public DbSet<TaskComment> TaskComments { get; set; }
        public DbSet<TaskEvent> TaskEvents { get; set; }
        public DbSet<TaskAttachment> TaskAttachments { get; set; }
        public DbSet<TaskProject> TaskProjects { get; set; }
        public DbSet<Doc> Docs { get; set; }
        public DbSet<DocVersion> DocVersions { get; set; }
        public DbSet<DocFolder> DocFolders { get; set; }
        public DbSet<DocFeedback> DocFeedback { get; set; }
        public DbSet<WorkTeam> WorkTeams { get; set; }

        public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options, IClock clock, ICurrentUserService currentUserService)
            : this((DbContextOptions)options, clock, currentUserService)
        {
        }

        /// <summary>
        /// Used by <see cref="SqliteApplicationDbContext"/> and <see cref="SqlServerApplicationDbContext"/>, which each keep
        /// their own set of migrations (the database setup steps differ between SQLite and SQL Server).
        /// </summary>
        protected ApplicationDbContext(DbContextOptions options, IClock clock, ICurrentUserService currentUserService)
            : base(options)
        {
            _clock = clock;
            _currentUserService = currentUserService;
        }

        /// <summary>
        /// Before saving, fills in who created/changed each row and when.
        /// </summary>
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken())
        {
            // Nobody is notified about what they did themselves
            foreach (var entry in ChangeTracker.Entries<Notification>().Where(e => e.State == EntityState.Added).ToList())
            {
                if (!string.IsNullOrEmpty(_currentUserService.UserId) && entry.Entity.RecipientUserId == _currentUserService.UserId)
                {
                    entry.State = EntityState.Detached;
                }
            }

            foreach (var entry in ChangeTracker.Entries<AuditableTimestampEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.CreatedOn = _clock.Now;
                        break;
                    case EntityState.Modified:
                        entry.Entity.LastUpdatedOn = _clock.Now;
                        break;
                }
            }

            foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.CreatedById = _currentUserService.UserId;
                        entry.Entity.CreatedByName = _currentUserService.Name;
                        break;
                    case EntityState.Modified:
                        entry.Entity.LastUpdatedById = _currentUserService.UserId;
                        entry.Entity.LastUpdatedByName = _currentUserService.Name;
                        break;
                }
            }

            return base.SaveChangesAsync(cancellationToken);
        }

        protected override void OnModelCreating(ModelBuilder builder)
        {
            // Identity's tables first, then ours
            base.OnModelCreating(builder);

            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

            RemoveGlobalCascadeDeleteBehavior(builder);
        }

        /// <summary>
        /// Turns off "delete the children too" on our own tables (so deleting something never silently
        /// wipes related data), except where we want it. Identity's own tables are left as they are.
        /// </summary>
        private static void RemoveGlobalCascadeDeleteBehavior(ModelBuilder builder)
        {
            var entitiesThatAllowCascadeDelete = new List<IMutableEntityType>()
            {
                // Deleting a shift also deletes its "skip this week" entries
                builder.Model.FindEntityType(typeof(ShiftSkip)),
                // Deleting a meeting also removes its attendee list
                builder.Model.FindEntityType(typeof(MeetingAttendee))
            };

            var cascadeDeleteForeignKeys = builder.Model.GetEntityTypes()
                .Where(t => t.ClrType.Namespace?.StartsWith("Schedule.Core") == true)
                .Except(entitiesThatAllowCascadeDelete)
                .SelectMany(t => t.GetForeignKeys())
                .Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade)
                .ToList();

            cascadeDeleteForeignKeys.ForEach(fk => fk.DeleteBehavior = DeleteBehavior.Restrict);
        }
    }
}
