using jsreport.Types;
using jsreport.Local;
using System.IO;

namespace JsReportPdfService.Services;

/// <summary>
/// Hybrid PDF generation service that uses daemon mode for performance
/// but periodically restarts to release memory.
/// </summary>
public class HybridPdfGenerationService : IPdfGenerationService, IDisposable
{
    private readonly ILogger<HybridPdfGenerationService> _logger;
    private readonly SemaphoreSlim _semaphore = new SemaphoreSlim(3, 3); // Allow 3 concurrent renders
    private readonly SemaphoreSlim _restartSemaphore = new SemaphoreSlim(1, 1); // Ensure only one restart at a time
    private ILocalUtilityReportingService? _reportingService;
    private int _requestCount = 0;
    private readonly int _maxRequestsBeforeRestart = 100; // Restart every 100 PDFs
    private bool _disposed = false;

    public HybridPdfGenerationService(ILogger<HybridPdfGenerationService> logger)
    {
        _logger = logger;
        InitializeReportingService();
    }

    private void InitializeReportingService()
    {
        try
        {
            _logger.LogInformation("Initializing jsreport daemon instance...");
            _reportingService = new LocalReporting()
                .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                .AsUtility()
                .Create();
            _requestCount = 0;
            _logger.LogInformation("jsreport daemon instance initialized successfully");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to initialize jsreport daemon");
            throw;
        }
    }

    private async Task RestartDaemonIfNeeded()
    {
        if (_requestCount < _maxRequestsBeforeRestart)
            return;

        await _restartSemaphore.WaitAsync();
        try
        {
            // Double-check after acquiring lock
            if (_requestCount < _maxRequestsBeforeRestart)
                return;

            _logger.LogInformation("Request limit reached ({Count}/{Max}). Restarting daemon to release memory...", 
                _requestCount, _maxRequestsBeforeRestart);

            // Kill old instance
            if (_reportingService != null)
            {
                try
                {
                    await _reportingService.KillAsync();
                    _logger.LogInformation("Old daemon instance killed successfully");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error killing old daemon instance");
                }
                _reportingService = null;
            }

            // Force garbage collection to release memory
            GC.Collect(2, GCCollectionMode.Forced, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true);

            // Small delay to ensure Chrome processes are fully terminated
            await Task.Delay(1000);

            // Create new instance
            InitializeReportingService();
            
            _logger.LogInformation("Daemon restarted successfully. Memory released.");
        }
        finally
        {
            _restartSemaphore.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromHtmlAsync(string htmlContent, Models.PdfOptions? options = null)
    {
        await _semaphore.WaitAsync();
        
        try
        {
            // Check if restart needed before processing
            await RestartDaemonIfNeeded();

            _logger.LogInformation("Starting PDF generation from HTML (Request #{Count})", _requestCount + 1);
            
            options ??= new Models.PdfOptions();

            if (_reportingService == null)
            {
                throw new InvalidOperationException("Reporting service is not initialized");
            }

            var report = await _reportingService.RenderAsync(new RenderRequest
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

            _logger.LogInformation("PDF generated successfully. Size: {Size} bytes", pdfBytes.Length);

            await report.Content.DisposeAsync();

            // Increment request counter
            Interlocked.Increment(ref _requestCount);

            return pdfBytes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF from HTML");
            throw;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromTemplateAsync(string templateHtml, object data, Models.PdfOptions? options = null)
    {
        await _semaphore.WaitAsync();
        
        try
        {
            await RestartDaemonIfNeeded();

            _logger.LogInformation("Starting PDF generation from Handlebars template (Request #{Count})", _requestCount + 1);
            
            options ??= new Models.PdfOptions();

            if (_reportingService == null)
            {
                throw new InvalidOperationException("Reporting service is not initialized");
            }

            var report = await _reportingService.RenderAsync(new RenderRequest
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

            _logger.LogInformation("PDF from template generated successfully. Size: {Size} bytes", pdfBytes.Length);

            await report.Content.DisposeAsync();

            Interlocked.Increment(ref _requestCount);

            return pdfBytes;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF from template");
            throw;
        }
        finally
        {
            _semaphore.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _logger.LogInformation("Disposing HybridPdfGenerationService...");

        try
        {
            if (_reportingService != null)
            {
                _reportingService.KillAsync().GetAwaiter().GetResult();
                _reportingService = null;
            }

            _semaphore?.Dispose();
            _restartSemaphore?.Dispose();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during disposal");
        }

        _disposed = true;
        _logger.LogInformation("HybridPdfGenerationService disposed successfully");
    }
}
