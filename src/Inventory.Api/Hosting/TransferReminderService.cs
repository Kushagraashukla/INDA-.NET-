using Inventory.Application.Modules.Demands;

namespace Inventory.Api.Hosting;

/// <summary>
/// W6: once an hour, opens the missing-item discrepancy for transfers that have had no acknowledgement within the set days. It does nothing unless
/// TRANSFER_ACK_DAYS is set and TRANSFER_ACK_AUTO_DISCREPANCY is "true" (both are off by default). Failures are logged and retried at the next cycle.
/// </summary>
internal sealed partial class TransferReminderService(IServiceScopeFactory scopes, ILogger<TransferReminderService> logger, TimeProvider time) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(TimeSpan.FromHours(1), time, stoppingToken).ConfigureAwait(false);
                using var scope = scopes.CreateScope();
                var raised = await scope.ServiceProvider.GetRequiredService<TransferService>().SweepAcknowledgementsAsync(stoppingToken).ConfigureAwait(false);
                if (raised > 0)
                {
                    LogRaised(logger, raised);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogFailed(logger, exception);
            }
        }
    }

    [LoggerMessage(EventId = 3010, Level = LogLevel.Information, Message = "Acknowledgement sweep opened discrepancies for {Count} transfer(s)")]
    private static partial void LogRaised(ILogger logger, int count);

    [LoggerMessage(EventId = 3011, Level = LogLevel.Error, Message = "Transfer acknowledgement sweep failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
