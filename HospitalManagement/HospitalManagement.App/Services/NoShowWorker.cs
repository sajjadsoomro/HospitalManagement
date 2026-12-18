using HospitalManagement.Data.DataManagers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace HospitalManagement.App.Services;

public sealed class NoShowWorker(IServiceScopeFactory scopes, ILogger<NoShowWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var from = DateTime.Today;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var now = DateTime.Now;
                await scope.ServiceProvider.GetRequiredService<INoShowManager>()
                    .MarkMissedAsync(from, now, stoppingToken);
                // Include the end of yesterday on the first successful tick after midnight.
                from = now.Date;
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception)
            {
                logger.LogWarning("Automatic no-show check failed. Retrying on the next interval.");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
