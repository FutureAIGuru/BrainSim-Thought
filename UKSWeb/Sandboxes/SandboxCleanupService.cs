// Discards idle sandboxes in the background.
namespace UKSWeb;

/// <summary>
/// Checks for idle sandboxes every half idle timeout (between 1 and 60 seconds). The check uses the
/// monotonic clock, so wall-clock adjustments don't affect it, and it never counts as activity.
/// </summary>
public sealed class SandboxCleanupService(SandboxRegistry sandboxes, SandboxSettings settings,
    ILogger<SandboxCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Clamp(settings.IdleTimeout.TotalSeconds / 2, 1, 60)));
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                int removed = sandboxes.RemoveIdle();
                if (removed > 0) logger.LogInformation("Discarded {Count} idle sandboxes", removed);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
    }
}
