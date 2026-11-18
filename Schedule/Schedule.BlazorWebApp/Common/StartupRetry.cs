namespace Schedule.BlazorWebApp.Common;

/// <summary>
/// Right after a restart on Azure the database sometimes isn't ready to accept sign-ins yet, which used to crash
/// the app on startup. This tries again a few times (waiting a little longer each time) before giving up.
/// </summary>
public static class StartupRetry
{
    public static async Task RunAsync(Func<Task> work, ILogger logger, int attempts = 6)
    {
        for (int attempt = 1; ; attempt++)
        {
            try
            {
                await work();
                return;
            }
            catch (Exception ex) when (attempt < attempts)
            {
                TimeSpan wait = TimeSpan.FromSeconds(5 * attempt); // 5s, 10s, 15s ... about 75s in total
                logger.LogWarning(ex, "Couldn't reach the database at startup (try {Attempt} of {Attempts}). Trying again in {Seconds}s",
                    attempt, attempts, wait.TotalSeconds);
                await Task.Delay(wait);
            }
        }
    }
}
