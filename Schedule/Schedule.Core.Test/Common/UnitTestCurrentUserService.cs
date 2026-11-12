using Schedule.Core.Common;

namespace Schedule.Core.Test.Common
{
    public class UnitTestCurrentUserService : ICurrentUserService
    {
        public string UserId { get; }
        public string Name { get; set; }

        public UnitTestCurrentUserService(string userId = "unit-test-user", string name = "Core Unit Tests")
        {
            UserId = userId;
            Name = name;
        }
    }
}
