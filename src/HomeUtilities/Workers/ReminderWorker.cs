using HomeUtilities.Logic;
using HomeUtilities.Service;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HomeUtilities.Workers;

/// <summary>The monthly reminder (docs/PLAN-v0.1.md, 2e), after the pattern of the base's BinPurgeWorker: a round every 15 minutes; <see cref="RunOnceAsync"/> is public so a test runs one round at a chosen time.</summary>
public sealed class ReminderWorker(ReminderSender sender, TimeProvider clock, ILogger<ReminderWorker> log) : BackgroundService
{
    /// <summary>One round at <paramref name="now"/>: how many people were told (0 outside the window or when the month was sent already).</summary>
    public Task<int> RunOnceAsync(DateTimeOffset now, CancellationToken ct) =>
        ReminderRule.Due(now) ? sender.SendMonthAsync(now, ct) : Task.FromResult(0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(15), clock);
        try
        {
            do
            {
                try { await RunOnceAsync(clock.GetUtcNow(), stoppingToken); }
                catch (Exception e) when (e is not OperationCanceledException) { log.LogWarning(e, "The monthly reminder failed; it is tried again in 15 minutes."); }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) { /* the server stops */ }
    }
}
