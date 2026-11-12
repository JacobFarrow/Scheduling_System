using System;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;

namespace Byui.Schedule.Console.Tasks
{
    public class ExampleTask : AbstractTask
    {
        private readonly ILogger<ExampleTask> _logger;

        /// <summary>
        /// The argument that should trigger this task being executed.
        /// </summary>
        public const string Trigger = "example-task";

        public ExampleTask(ILogger<ExampleTask> logger)
        {
            _logger = logger;
        }

        public override Task RunAsync()
        {
            try
            {
                _logger.LogDebug($"Running the {nameof(ExampleTask)} Task.");
                //await _someClassFromCore.DoSomething();
            }
            catch (Exception e)
            {
                _logger.LogError(e, $"Unable to run the {nameof(ExampleTask)}");
            }

            System.Console.WriteLine("The example task ran successfully.");
            return Task.CompletedTask; // TODO remove this
        }
    }
}
