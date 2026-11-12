using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Entities.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Byui.Schedule.Infrastructure.Persistence
{
    /// <summary>
    /// Implementation for our DbContext for our Entities defined in the Core project.
    /// </summary>
    public class ApplicationDbContext : DbContext, IApplicationDbContext
    {
        private readonly IClock _clock;
        private readonly ICurrentUserService _currentUserService;

        public DbSet<Employee> Employees { get; set; }
        public DbSet<DefaultShift> DefaultShifts { get; set; }
        public DbSet<DayOverride> DayOverrides { get; set; }
        public DbSet<DayOverrideBlock> DayOverrideBlocks { get; set; }
        public DbSet<Meeting> Meetings { get; set; }
        public DbSet<MeetingAttendee> MeetingAttendees { get; set; }

        public ApplicationDbContext(DbContextOptions options, IClock clock, ICurrentUserService currentUserService) : base(options)
        {
            _clock = clock;
            _currentUserService = currentUserService;
        }

        /// <summary>
        /// Overrides EF's SaveChanges so that we can update created & updated fields on AuditableEntities.  Then calls to the base method.
        /// </summary>
        /// <param name="cancellationToken"></param>
        /// <returns></returns>
        public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken())
        {
            foreach (var entry in ChangeTracker.Entries<AuditableTimestampEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.CreatedOn = _clock.RexburgNow;
                        break;
                    case EntityState.Modified:
                        entry.Entity.LastUpdatedOn = _clock.RexburgNow;
                        break;
                }
            }

            foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
            {
                switch (entry.State)
                {
                    case EntityState.Added:
                        entry.Entity.CreatedByInumber = _currentUserService.Inumber;
                        entry.Entity.CreatedByName = _currentUserService.Name;
                        break;
                    case EntityState.Modified:
                        entry.Entity.LastUpdatedByInumber = _currentUserService.Inumber;
                        entry.Entity.LastUpdatedByName = _currentUserService.Name;
                        break;
                }
            }

            return base.SaveChangesAsync(cancellationToken);
        }

        /// <summary>
        /// Hook in our configurations to the creation of the EF model.
        /// </summary>
        /// <param name="builder"></param>
        protected override void OnModelCreating(ModelBuilder builder)
        {
            builder.ApplyConfigurationsFromAssembly(Assembly.GetExecutingAssembly());

            RemoveGlobalCascadeDeleteBehavior(builder);

            base.OnModelCreating(builder);
        }

        /// <summary>
        /// Removes the default Cascade Delete behavior on foreign keys, except on specific ones that you don't want it removed on.
        /// </summary>
        /// <param name="builder"></param>
        private void RemoveGlobalCascadeDeleteBehavior(ModelBuilder builder)
        {
            // if you want to allow cascade delete from an entity to its foreign key relationships, add them here
            var entitiesThatAllowCascadeDelete = new List<IMutableEntityType>()
            {
                // Deleting a day override also deletes its blocks
                builder.Model.FindEntityType(typeof(DayOverrideBlock)),
                // Deleting a meeting also removes its attendee list
                builder.Model.FindEntityType(typeof(MeetingAttendee))
            };

            // Remove Cascade Delete behavior on all entities EXCEPT those we allow it on
            var cascadeDeleteForeignKeys = builder.Model.GetEntityTypes()
                .Except(entitiesThatAllowCascadeDelete)
                .SelectMany(t => t.GetForeignKeys())
                .Where(fk => !fk.IsOwnership && fk.DeleteBehavior == DeleteBehavior.Cascade)
                .ToList();

            cascadeDeleteForeignKeys.ForEach(fk => fk.DeleteBehavior = DeleteBehavior.Restrict);
        }
    }
}
