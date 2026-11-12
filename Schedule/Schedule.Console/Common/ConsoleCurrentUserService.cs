using System.Security.Claims;
using Byui.Schedule.Core.Common;

namespace Byui.Schedule.Console.Common
{
    public class ConsoleCurrentUserService : ICurrentUserService
    {
        public string Inumber => null;
        public string Name => "System";
    }
}