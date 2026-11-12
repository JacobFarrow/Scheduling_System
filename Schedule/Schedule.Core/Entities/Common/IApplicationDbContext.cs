using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Byui.Schedule.Core.Entities.Common
{
    /// <summary>
    /// This interface provides access to our database using Entity Framework Core.  It's a half abstraction on your database, allowing you to use
    /// EF for what it is (Unit of Work & Repository pattern implementation) without being coupled to a provider.
    /// </summary>
    public interface IApplicationDbContext
    {
        DbSet<Employee> Employees { get; }
        DbSet<DefaultShift> DefaultShifts { get; }
        DbSet<DayOverride> DayOverrides { get; }
        DbSet<DayOverrideBlock> DayOverrideBlocks { get; }
        DbSet<Meeting> Meetings { get; }
        DbSet<MeetingAttendee> MeetingAttendees { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken());
    }
}
