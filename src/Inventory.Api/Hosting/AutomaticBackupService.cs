using Inventory.Application.Installation;
using Inventory.Application.Modules.Administration;

namespace Inventory.Api.Hosting;

/// <summary>
/// Takes an AUTOMATIC backup every <c>BACKUP_INTERVAL_HOURS</c> while the host runs and keeps the
/// newest <c>BACKUP_RETENTION_COUNT</c> automatic backups (manual ones are never pruned). The
/// settings are re-read each cycle; failures are logged and retried at the next cycle.
/// </summary>
internal sealed partial class AutomaticBackupService(IServiceScopeFactory scopes, ILogger<AutomaticBackupService> logger, TimeProvider time) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var hours = 24;
            try
            {
                using var scope = scopes.CreateScope();
                var settings = scope.ServiceProvider.GetRequiredService<IAdministrationReader>();
                hours = Math.Max(1, await settings.GetIntegerAsync(SettingKeys.BackupIntervalHours, 24, stoppingToken).ConfigureAwait(false));
                var keep = await settings.GetIntegerAsync(SettingKeys.BackupRetentionCount, 30, stoppingToken).ConfigureAwait(false);
                await Task.Delay(TimeSpan.FromHours(hours), time, stoppingToken).ConfigureAwait(false);
                using var work = scopes.CreateScope();
                var manifest = await work.ServiceProvider.GetRequiredService<BackupService>().CreateSystemBackupAsync(BackupKinds.Automatic, keep, stoppingToken).ConfigureAwait(false);
                LogCreated(logger, manifest.FileName);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception) when (exception is not OutOfMemoryException)
            {
                LogFailed(logger, exception);
                await Task.Delay(TimeSpan.FromHours(1), time, stoppingToken).ConfigureAwait(false);
            }
        }
    }

    [LoggerMessage(EventId = 3000, Level = LogLevel.Information, Message = "Automatic backup {FileName} created")]
    private static partial void LogCreated(ILogger logger, string fileName);

    [LoggerMessage(EventId = 3001, Level = LogLevel.Error, Message = "Automatic backup failed")]
    private static partial void LogFailed(ILogger logger, Exception exception);
}
