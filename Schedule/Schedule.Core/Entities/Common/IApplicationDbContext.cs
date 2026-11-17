using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Schedule.Core.Entities.Common
{
    /// <summary>
    /// This interface provides access to our database using Entity Framework Core.  It's a half abstraction on your database, allowing you to use
    /// EF for what it is (Unit of Work & Repository pattern implementation) without being coupled to a provider.
    /// </summary>
    public interface IApplicationDbContext
    {
        DbSet<Group> Groups { get; }
        DbSet<Employee> Employees { get; }
        DbSet<Shift> Shifts { get; }
        DbSet<ShiftSkip> ShiftSkips { get; }
        DbSet<Meeting> Meetings { get; }
        DbSet<MeetingAttendee> MeetingAttendees { get; }
        DbSet<MeetingLocation> MeetingLocations { get; }

        Task<int> SaveChangesAsync(CancellationToken cancellationToken = new CancellationToken());

        /// <summary>Lets a service run several changes as one all-or-nothing transaction.</summary>
        Microsoft.EntityFrameworkCore.Infrastructure.DatabaseFacade Database { get; }
    }
}
