using jsreport.Types;
using jsreport.Local;
using System.IO;

namespace JsReportPdfService.Services;

public class PdfGenerationService : IPdfGenerationService
{
    private readonly ILogger<PdfGenerationService> _logger;
    private static readonly SemaphoreSlim _semaphore = new SemaphoreSlim(2, 2); // Limit to 2 concurrent renders to control memory

    public PdfGenerationService(ILogger<PdfGenerationService> logger)
    {
        _logger = logger;
    }

    public async Task<byte[]> GeneratePdfFromHtmlAsync(string htmlContent, Models.PdfOptions? options = null)
    {
        // Use semaphore to limit concurrent Chrome instances
        await _semaphore.WaitAsync();
        ILocalUtilityReportingService? rs = null;
        
        try
        {
            _logger.LogInformation("Starting PDF generation from HTML");
            
            options ??= new Models.PdfOptions();

            // Create fresh instance - will be killed after use to release Chrome
            rs = new LocalReporting()
                .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                .AsUtility()
                .Create();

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

            _logger.LogInformation("PDF generated successfully. Size: {Size} bytes", pdfBytes.Length);

            // Explicitly dispose the report content stream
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
            // Kill jsreport instance to release Chrome processes and memory
            if (rs != null)
            {
                try
                {
                    await rs.KillAsync();
                    _logger.LogDebug("jsreport instance killed and Chrome processes terminated");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error killing jsreport instance");
                }
            }
            
            // Force garbage collection to release memory immediately
            GC.Collect(2, GCCollectionMode.Forced, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true);
            
            // Release semaphore
            _semaphore.Release();
        }
    }

    public async Task<byte[]> GeneratePdfFromTemplateAsync(string templateContent, object? data = null, Models.PdfOptions? options = null)
    {
        // Use semaphore to limit concurrent Chrome instances
        await _semaphore.WaitAsync();
        ILocalUtilityReportingService? rs = null;
        
        try
        {
            _logger.LogInformation("Starting PDF generation from template");
            
            options ??= new Models.PdfOptions();

            // Create fresh instance - will be killed after use to release Chrome
            rs = new LocalReporting()
                .UseBinary(jsreport.Binary.Linux.JsReportBinary.GetBinary())
                .AsUtility()
                .Create();

            var report = await rs.RenderAsync(new RenderRequest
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

            // Explicitly dispose the report content stream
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
            // Kill jsreport instance to release Chrome processes and memory
            if (rs != null)
            {
                try
                {
                    await rs.KillAsync();
                    _logger.LogDebug("jsreport instance killed and Chrome processes terminated");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Error killing jsreport instance");
                }
            }
            
            // Force garbage collection to release memory immediately
            GC.Collect(2, GCCollectionMode.Forced, true);
            GC.WaitForPendingFinalizers();
            GC.Collect(2, GCCollectionMode.Forced, true);
            
            // Release semaphore
            _semaphore.Release();
        }
    }
}
