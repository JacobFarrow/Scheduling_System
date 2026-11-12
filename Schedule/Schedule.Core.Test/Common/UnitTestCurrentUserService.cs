using System.Security.Claims;
using Byui.Schedule.Core.Common;

namespace Byui.Schedule.Core.Test.Common
{
    public class UnitTestCurrentUserService : ICurrentUserService
    {
        public string Inumber { get; }
        public string Name { get; set; }

        public UnitTestCurrentUserService(string iNumber = "Core Unit Tests I#", string name = "Core Unit Tests")
        {
            Inumber = iNumber;
            Name = name;
        }
    }
}
