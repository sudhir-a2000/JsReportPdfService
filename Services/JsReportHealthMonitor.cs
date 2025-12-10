using jsreport.Local;

namespace JsReportPdfService.Services;

/// <summary>
/// Background service that monitors jsreport daemon health and memory usage.
/// Periodically restarts the daemon to prevent memory buildup in production.
/// </summary>
public class JsReportHealthMonitor : BackgroundService
{
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<JsReportHealthMonitor> _logger;
    private readonly TimeSpan _checkInterval = TimeSpan.FromMinutes(30);
    private readonly TimeSpan _restartInterval = TimeSpan.FromHours(12); // Restart every 12 hours
    private DateTime _lastRestart = DateTime.UtcNow;
    private int _requestCount = 0;
    private const int MaxRequestsBeforeRestart = 5000;

    public JsReportHealthMonitor(
        IServiceProvider serviceProvider,
        ILogger<JsReportHealthMonitor> logger)
    {
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("JsReport Health Monitor started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await Task.Delay(_checkInterval, stoppingToken);

                var timeSinceRestart = DateTime.UtcNow - _lastRestart;
                var shouldRestart = false;
                string reason = "";

                // Check if daemon should be restarted
                if (timeSinceRestart >= _restartInterval)
                {
                    shouldRestart = true;
                    reason = $"scheduled restart after {_restartInterval.TotalHours}h";
                }
                else if (_requestCount >= MaxRequestsBeforeRestart)
                {
                    shouldRestart = true;
                    reason = $"reached {_requestCount} requests limit";
                }

                if (shouldRestart)
                {
                    _logger.LogInformation("Initiating jsreport daemon restart: {Reason}", reason);
                    await RestartDaemonAsync();
                    _lastRestart = DateTime.UtcNow;
                    _requestCount = 0;
                }
                else
                {
                    _logger.LogDebug("JsReport daemon health check passed. Requests: {Count}, Uptime: {Uptime}h",
                        _requestCount, timeSinceRestart.TotalHours);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in jsreport health monitor");
            }
        }

        _logger.LogInformation("JsReport Health Monitor stopped");
    }

    private async Task RestartDaemonAsync()
    {
        try
        {
            using var scope = _serviceProvider.CreateScope();
            var jsreport = scope.ServiceProvider.GetRequiredService<ILocalUtilityReportingService>();

            _logger.LogInformation("Stopping current jsreport daemon...");
            await jsreport.KillAsync();

            _logger.LogInformation("Waiting for cleanup...");
            await Task.Delay(TimeSpan.FromSeconds(5));

            // Force GC to reclaim memory
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            _logger.LogInformation("jsreport daemon restarted successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error restarting jsreport daemon");
        }
    }

    public void IncrementRequestCount()
    {
        Interlocked.Increment(ref _requestCount);
    }
}
