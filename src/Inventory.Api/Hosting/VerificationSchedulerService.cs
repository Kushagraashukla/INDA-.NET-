using Inventory.Application.Modules.Inspections;

namespace Inventory.Api.Hosting;

/// <summary>
/// Creates the inspection occurrences that have fallen due, assigns standing-appointment inspections (e.g. the Armourer's daily inspection),
/// raises exceptions where that is impossible and marks overdue work as escalated. Runs shortly after start and then every hour; the work is
/// idempotent (a schedule's due date is created once), so a restart, a late start or an overlapping manual run never duplicates anything and
/// a missed day is generated on the next run. Failures are logged and retried at the next cycle.
/// </summary>
internal sealed partial class VerificationSchedulerService(IServiceScopeFactory scopes, ILogger<VerificationSchedulerService> logger, TimeProvider time) : BackgroundService
{
    private static readonly TimeSpan FirstDelay = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan Interval = TimeSpan.FromHours(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(FirstDelay, time, stoppingToken).ConfigureAwait(false);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var result = await scope.ServiceProvider.GetRequiredService<VerificationService>().GenerateAllAsync(stoppingToken).ConfigureAwait(false);
                    if (result.Created + result.Exceptions + result.Escalated > 0)
                    {
                        LogGenerated(logger, result.Created, result.AutoAssigned, result.Exceptions, result.Escalated);
                    }
                }
                catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException))
                {
                    LogFailed(logger, exception);
                }

                await Task.Delay(Interval, time, stoppingToken).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // host is stopping
        }
    }

    [LoggerMessage(EventId = 3100, Level = LogLevel.Information, Message = "Inspection schedules: {Created} created, {AutoAssigned} auto-assigned, {Exceptions} exception(s), {Escalated} escalated")]
    private static partial void LogGenerated(ILogger logger, int created, int autoAssigned, int exceptions, int escalated);

    [LoggerMessage(EventId = 3101, Level = LogLevel.Error, Message = "Inspection schedule generation failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
