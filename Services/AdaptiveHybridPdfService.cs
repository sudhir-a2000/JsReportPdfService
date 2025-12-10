using jsreport.Types;
using jsreport.Local;
using System.IO;
using System.Diagnostics;
using System.Collections.Concurrent;

namespace JsReportPdfService.Services;

/// <summary>
/// Adaptive hybrid PDF service that switches between utility and daemon modes based on load.
/// - LOW LOAD: Utility mode (kills Chrome after each PDF, ~250 MiB memory)
/// - HIGH LOAD: Daemon mode (reuses Chrome, ~480 MiB memory, 20x faster)
/// </summary>
public class AdaptiveHybridPdfService : IPdfGenerationService, IDisposable
{
    private readonly ILogger<AdaptiveHybridPdfService> _logger;
    private readonly SemaphoreSlim _semaphore = new SemaphoreSlim(3, 3);
    private readonly SemaphoreSlim _modeSwitchLock = new SemaphoreSlim(1, 1);
    private int _activePdfGenerations = 0; // Track active PDF generations
    
    // Mode tracking
    private ILocalUtilityReportingService? _daemonInstance;
    private bool _isDaemonMode = false;
    private int _daemonRequestCount = 0;
    private readonly int _maxDaemonRequests = 100; // Restart daemon after 100 requests
    
    // Load tracking
    private readonly ConcurrentQueue<DateTime> _recentRequests = new();
    private readonly TimeSpan _loadWindow = TimeSpan.FromMinutes(5);
    private DateTime _lastModeSwitch = DateTime.UtcNow;
    private readonly TimeSpan _minTimeBetweenSwitches = TimeSpan.FromMinutes(2);
    
    // Thresholds
    private readonly int _highLoadThreshold = 20; // 20 requests in 5 minutes = switch to daemon
    private readonly int _lowLoadThreshold = 5;   // <5 requests in 5 minutes = switch to utility
    
    private bool _disposed = false;

    public AdaptiveHybridPdfService(ILogger<AdaptiveHybridPdfService> logger)
    {
        _logger = logger;
        _logger.LogInformation("Adaptive Hybrid Service initialized. Starting in UTILITY mode (memory-safe).");
    }

    private void CleanupOldRequests()
    {
        var cutoff = DateTime.UtcNow - _loadWindow;
        while (_recentRequests.TryPeek(out var oldest) && oldest < cutoff)
        {
            _recentRequests.TryDequeue(out _);
        }
    }

    private int GetCurrentLoad()
    {
        CleanupOldRequests();
        return _recentRequests.Count;
    }

    private async Task EvaluateAndSwitchMode()
    {
        var timeSinceLastSwitch = DateTime.UtcNow - _lastModeSwitch;
        if (timeSinceLastSwitch < _minTimeBetweenSwitches)
            return; // Avoid thrashing

        var currentLoad = GetCurrentLoad();
        
        // Switch to DAEMON mode if load is high
        if (!_isDaemonMode && currentLoad >= _highLoadThreshold)
        {
            await _modeSwitchLock.WaitAsync();
            try
            {
                // Double-check after lock
                if (_isDaemonMode) return;
                
                _logger.LogWarning("HIGH LOAD DETECTED ({Load} requests in {Window} min). Switching to DAEMON mode for performance.", 
                    currentLoad, _loadWindow.TotalMinutes);
                
                _daemonInstance = new LocalReporting()
                    .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                    .AsUtility()
                    .Create();
                
                _isDaemonMode = true;
                _daemonRequestCount = 0;
                _lastModeSwitch = DateTime.UtcNow;
                
                _logger.LogInformation("✓ DAEMON mode activated. Memory: ~480 MiB, Speed: 0.9s/PDF");
            }
            finally
            {
                _modeSwitchLock.Release();
            }
        }
        // Switch to UTILITY mode if load is low
        else if (_isDaemonMode && currentLoad <= _lowLoadThreshold)
        {
            await _modeSwitchLock.WaitAsync();
            try
            {
                // Double-check after lock
                if (!_isDaemonMode) return;
                
                // CRITICAL: Wait for all active PDF generations to complete
                while (Interlocked.CompareExchange(ref _activePdfGenerations, 0, 0) > 0)
                {
                    _logger.LogInformation("Waiting for {Count} active PDF generations to complete before switching to UTILITY mode...", 
                        _activePdfGenerations);
                    await Task.Delay(100); // Check every 100ms
                }
                
                _logger.LogWarning("LOW LOAD DETECTED ({Load} requests in {Window} min). Switching to UTILITY mode to release memory.", 
                    currentLoad, _loadWindow.TotalMinutes);
                
                if (_daemonInstance != null)
                {
                    await _daemonInstance.KillAsync();
                    _daemonInstance = null;
                }
                
                // Force GC to release memory
                GC.Collect(2, GCCollectionMode.Forced, true);
                GC.WaitForPendingFinalizers();
                GC.Collect(2, GCCollectionMode.Forced, true);
                
                _isDaemonMode = false;
                _lastModeSwitch = DateTime.UtcNow;
                
                _logger.LogInformation("✓ UTILITY mode activated. Memory will release to ~250 MiB, Speed: 10-15s/PDF");
            }
            finally
            {
                _modeSwitchLock.Release();
            }
        }
    }

    private async Task RestartDaemonIfNeeded()
    {
        if (!_isDaemonMode || _daemonRequestCount < _maxDaemonRequests)
            return;

        await _modeSwitchLock.WaitAsync();
        try
        {
            if (_daemonRequestCount < _maxDaemonRequests)
                return;

            // CRITICAL: Wait for all active PDF generations to complete
            while (Interlocked.CompareExchange(ref _activePdfGenerations, 0, 0) > 0)
            {
                _logger.LogInformation("Waiting for {Count} active PDF generations to complete before restarting daemon...", 
                    _activePdfGenerations);
                await Task.Delay(100);
            }

            _logger.LogWarning("Daemon request limit reached ({Count}/{Max}). Restarting to release memory...", 
                _daemonRequestCount, _maxDaemonRequests);

            if (_daemonInstance != null)
            {
                await _daemonInstance.KillAsync();
            }

            GC.Collect(2, GCCollectionMode.Forced, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true);

            await Task.Delay(1000); // Let Chrome processes die

            _daemonInstance = new LocalReporting()
                .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                .AsUtility()
                .Create();
            
            _daemonRequestCount = 0;
            
            _logger.LogInformation("✓ Daemon restarted successfully.");
        }
        finally
        {
            _modeSwitchLock.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromHtmlAsync(string htmlContent, Models.PdfOptions? options = null)
    {
        // Track request for load monitoring
        _recentRequests.Enqueue(DateTime.UtcNow);
        
        // Evaluate if mode switch needed (async, don't block request)
        _ = Task.Run(async () => await EvaluateAndSwitchMode());
        
        await _semaphore.WaitAsync();
        Interlocked.Increment(ref _activePdfGenerations); // Mark as active
        ILocalUtilityReportingService? utilityInstance = null;
        
        try
        {
            options ??= new Models.PdfOptions();
            
            ILocalUtilityReportingService rs;
            
            if (_isDaemonMode)
            {
                // DAEMON MODE: Reuse instance
                await RestartDaemonIfNeeded();
                
                if (_daemonInstance == null)
                    throw new InvalidOperationException("Daemon instance not initialized");
                
                rs = _daemonInstance;
                _daemonRequestCount++;
                
                _logger.LogDebug("Using DAEMON mode (Request #{Count})", _daemonRequestCount);
            }
            else
            {
                // UTILITY MODE: Create fresh instance
                utilityInstance = new LocalReporting()
                    .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                    .AsUtility()
                    .Create();
                
                rs = utilityInstance;
                
                _logger.LogDebug("Using UTILITY mode (Chrome will be killed after PDF)");
            }

            var report = await rs.RenderAsync(new RenderRequest
            {
                Template = new Template
                {
                    Recipe = Recipe.ChromePdf,
                    Engine = Engine.None,
                    Content = htmlContent,
                    Chrome = new Chrome
                    {
                        Format = options.Format,
                        Landscape = options.Orientation.Equals("landscape", StringComparison.OrdinalIgnoreCase),
                        MarginTop = options.Margin,
                        MarginRight = options.Margin,
                        MarginBottom = options.Margin,
                        MarginLeft = options.Margin,
                        DisplayHeaderFooter = options.DisplayHeaderFooter,
                        HeaderTemplate = options.HeaderTemplate,
                        FooterTemplate = options.FooterTemplate
                    }
                }
            });

            using var memoryStream = new MemoryStream();
            await report.Content.CopyToAsync(memoryStream);
            var pdfBytes = memoryStream.ToArray();

            _logger.LogInformation("PDF generated ({Mode} mode). Size: {Size} bytes, Load: {Load} req/5min", 
                _isDaemonMode ? "DAEMON" : "UTILITY", pdfBytes.Length, GetCurrentLoad());

            await report.Content.DisposeAsync();

            return pdfBytes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF from HTML");
            throw;
        }
        finally
        {
            // Only kill if utility mode
            if (!_isDaemonMode && utilityInstance != null)
            {
                try
                {
                    await utilityInstance.KillAsync();
                    GC.Collect(2, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(2, GCCollectionMode.Forced, true);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error killing utility instance");
                }
            }
            
            Interlocked.Decrement(ref _activePdfGenerations); // Mark as complete
            _semaphore.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromTemplateAsync(string templateHtml, object? data, Models.PdfOptions? options = null)
    {
        _recentRequests.Enqueue(DateTime.UtcNow);
        _ = Task.Run(async () => await EvaluateAndSwitchMode());
        
        await _semaphore.WaitAsync();
        Interlocked.Increment(ref _activePdfGenerations); // Mark as active
        ILocalUtilityReportingService? utilityInstance = null;
        
        try
        {
            options ??= new Models.PdfOptions();
            
            ILocalUtilityReportingService rs;
            
            if (_isDaemonMode)
            {
                await RestartDaemonIfNeeded();
                
                if (_daemonInstance == null)
                    throw new InvalidOperationException("Daemon instance not initialized");
                
                rs = _daemonInstance;
                _daemonRequestCount++;
                
                _logger.LogDebug("Using DAEMON mode (Request #{Count})", _daemonRequestCount);
            }
            else
            {
                utilityInstance = new LocalReporting()
                    .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                    .AsUtility()
                    .Create();
                
                rs = utilityInstance;
                
                _logger.LogDebug("Using UTILITY mode (Chrome will be killed after PDF)");
            }

            var report = await rs.RenderAsync(new RenderRequest
            {
                Template = new Template
                {
                    Recipe = Recipe.ChromePdf,
                    Engine = Engine.Handlebars,
                    Content = templateHtml,
                    Chrome = new Chrome
                    {
                        Format = options.Format,
                        Landscape = options.Orientation.Equals("landscape", StringComparison.OrdinalIgnoreCase),
                        MarginTop = options.Margin,
                        MarginRight = options.Margin,
                        MarginBottom = options.Margin,
                        MarginLeft = options.Margin,
                        DisplayHeaderFooter = options.DisplayHeaderFooter,
                        HeaderTemplate = options.HeaderTemplate,
                        FooterTemplate = options.FooterTemplate
                    }
                },
                Data = data
            });

            using var memoryStream = new MemoryStream();
            await report.Content.CopyToAsync(memoryStream);
            var pdfBytes = memoryStream.ToArray();

            _logger.LogInformation("PDF from template generated ({Mode} mode). Size: {Size} bytes, Load: {Load} req/5min", 
                _isDaemonMode ? "DAEMON" : "UTILITY", pdfBytes.Length, GetCurrentLoad());

            await report.Content.DisposeAsync();

            return pdfBytes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF from template");
            throw;
        }
        finally
        {
            if (!_isDaemonMode && utilityInstance != null)
            {
                try
                {
                    await utilityInstance.KillAsync();
                    GC.Collect(2, GCCollectionMode.Forced, true);
                    GC.WaitForPendingFinalizers();
                    GC.Collect(2, GCCollectionMode.Forced, true);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error killing utility instance");
                }
            }
            
            Interlocked.Decrement(ref _activePdfGenerations); // Mark as complete
            _semaphore.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _logger.LogInformation("Disposing AdaptiveHybridPdfService...");

        try
        {
            if (_daemonInstance != null)
            {
                _daemonInstance.KillAsync().GetAwaiter().GetResult();
                _daemonInstance = null;
            }

            _semaphore?.Dispose();
            _modeSwitchLock?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during disposal");
        }

        _disposed = true;
        _logger.LogInformation("AdaptiveHybridPdfService disposed successfully");
    }
}
