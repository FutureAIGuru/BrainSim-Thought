// Discards idle sandboxes in the background, or auto-saves in SingleInstance mode when enabled.
namespace UKSWeb;

/// <summary>
/// In multi-user mode, checks for idle sandboxes every half idle timeout (between 1 and 60 seconds).
/// In SingleInstance mode, periodically saves dirty changes and flushes on shutdown when AutoSaveSeconds &gt; 0.
/// </summary>
public sealed class SandboxCleanupService(
    SandboxRegistry sandboxes,
    SandboxSettings settings,
    IHostApplicationLifetime lifetime,
    ILogger<SandboxCleanupService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (settings.SingleInstance)
        {
            sandboxes.GetOrCreatePersistent();
            if (!settings.HasAutoSave) return;
            using var reg = lifetime.ApplicationStopping.Register(() => sandboxes.TrySavePersistent(force: true, out _));
            using var saveTimer = new PeriodicTimer(settings.AutoSaveInterval);
            try
            {
                while (await saveTimer.WaitForNextTickAsync(stoppingToken))
                    sandboxes.TrySavePersistent(force: false, out _);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { }
            return;
        }

        if (!settings.HasIdleTimeout) return;
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(Math.Clamp(settings.IdleTimeout.TotalSeconds / 2, 1, 60)));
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