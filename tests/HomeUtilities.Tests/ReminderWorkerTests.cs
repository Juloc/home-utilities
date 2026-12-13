using HomeUtilities.Workers;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeUtilities.Tests;

/// <summary>The worker's loop (no database): one failed round never ends it.</summary>
public class ReminderWorkerTests
{
    [Fact]
    public async Task A_round_that_throws_a_stray_cancellation_does_not_end_the_loop()
    {
        var worker = new ReminderWorker(null!, TimeProvider.System, NullLogger<ReminderWorker>.Instance);
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        var rounds = 0;
        var loop = worker.LoopAsync(ct =>
        {
            if (++rounds == 1) throw new OperationCanceledException("not the stopping token's");
            if (rounds == 3) stop.Cancel();   // the server stops after the third round
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(10), stop.Token);
        await loop;   // ends by itself on the stop, without an exception
        Assert.Equal(3, rounds);
    }
}
