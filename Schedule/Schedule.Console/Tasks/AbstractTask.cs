using System.Threading.Tasks;

namespace Byui.Schedule.Console.Tasks
{
    /// <summary>
    /// Represents some task that needs to run.
    /// </summary>
    public abstract class AbstractTask
    {
        public abstract Task RunAsync();
    }
}
