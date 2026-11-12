using System;
using System.Threading.Tasks;
using Byui.Schedule.Core.Common;
using Byui.Schedule.Core.Entities.Common;
using Byui.Schedule.Infrastructure.Persistence;
using Byui.Schedule.Core.Entities;
using Byui.Schedule.Core.Test.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Byui.Schedule.Core.Test.Common
{
    public class InMemoryDbContextFixture
    {
        public ICurrentUserService GetCurrentUserService()
        {
            return new UnitTestCurrentUserService();
        }

        /// <summary>
        /// Gets an in-memory IApplicationDbContext
        /// </summary>
        /// <param name="clock"></param>
        /// <returns></returns>
        public IApplicationDbContext GetInMemoryDbContext(IClock clock = null)
        {
            // use a new Guid so that we get a new DB each time

            var dbOptions = new DbContextOptionsBuilder<ApplicationDbContext>()
                .EnableSensitiveDataLogging()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .ConfigureWarnings(builder => builder.Ignore(InMemoryEventId.TransactionIgnoredWarning))
                .Options;

            var clockForDbContext = clock ?? new UnitTestClock();

            return new ApplicationDbContext(dbOptions, clockForDbContext, GetCurrentUserService());
        }

        public async Task<IApplicationDbContext> GetInMemoryDbContextWithSeededLookupsAsync(IClock clock = null)
        {
            IApplicationDbContext dbContext = GetInMemoryDbContext(clock);
            await SeedEnumLookupsAsync(dbContext);

            return dbContext;
        }

        /// <summary>
        /// Seeds all of the enum lookups into the database.
        /// </summary>
        /// <param name="dbContext"></param>
        internal static async Task SeedEnumLookupsAsync(IApplicationDbContext dbContext)
        {
            // TODO seed in your enumerations lookup tables
            //Array enumValues = Enum.GetValues(typeof(SomeEnumId));
            //foreach (var value in enumValues)
            //{
            //    dbContext.SomeEnums.Add(new SomeEnum()
            //    {
            //        Active = true,
            //        Description = value.ToString(),
            //        SomeEnumId = (SomeEnumId)value
            //    });
            //}

            await dbContext.SaveChangesAsync();
        }
    }
}
