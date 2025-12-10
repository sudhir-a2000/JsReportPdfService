using jsreport.Types;
using jsreport.Local;
using System.IO;

namespace JsReportPdfService.Services;

/// <summary>
/// Production-optimized PDF generation service using jsreport in daemon mode.
/// This maintains a long-running jsreport server instead of creating/destroying
/// instances per request, significantly improving performance and reducing overhead.
/// </summary>
public class PdfGenerationServiceOptimized : IPdfGenerationService
{
    private readonly ILocalUtilityReportingService _jsReportService;
    private readonly ILogger<PdfGenerationServiceOptimized> _logger;
    private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(3); // Limit concurrent renders

    public PdfGenerationServiceOptimized(
        ILocalUtilityReportingService jsReportService,
        ILogger<PdfGenerationServiceOptimized> logger)
    {
        _jsReportService = jsReportService;
        _logger = logger;
    }

    public async Task<byte[]> GeneratePdfFromHtmlAsync(string htmlContent, Models.PdfOptions? options = null)
    {
        // Use semaphore to limit concurrent Chrome instances
        await _semaphore.WaitAsync();
        
        try
        {
            _logger.LogInformation("Starting PDF generation from HTML");
            
            options ??= new Models.PdfOptions();

            var report = await _jsReportService.RenderAsync(new RenderRequest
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

            // Dispose the report content stream to release memory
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
            _semaphore.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromTemplateAsync(string templateContent, object? data = null, Models.PdfOptions? options = null)
    {
        await _semaphore.WaitAsync();
        
        try
        {
            _logger.LogInformation("Starting PDF generation from template");
            
            options ??= new Models.PdfOptions();

            var report = await _jsReportService.RenderAsync(new RenderRequest
            {
                Template = new Template
                {
                    Recipe = Recipe.ChromePdf,
                    Engine = Engine.Handlebars,
                    Content = templateContent,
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

            _logger.LogInformation("PDF generated successfully from template. Size: {Size} bytes", pdfBytes.Length);

            // Dispose the report content stream to release memory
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
            _semaphore.Release();
        }
    }
}
