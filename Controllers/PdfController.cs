using Microsoft.AspNetCore.Mvc;
using JsReportPdfService.Models;
using JsReportPdfService.Services;

namespace JsReportPdfService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class PdfController : ControllerBase
{
    private readonly IPdfGenerationService _pdfService;
    private readonly ILogger<PdfController> _logger;

    public PdfController(IPdfGenerationService pdfService, ILogger<PdfController> logger)
    {
        _pdfService = pdfService;
        _logger = logger;
    }

    /// <summary>
    /// Generate PDF from HTML content
    /// </summary>
    [HttpPost("generate")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GeneratePdf([FromBody] PdfRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.HtmlContent))
            {
                return BadRequest(new { error = "HtmlContent is required" });
            }

            _logger.LogInformation("Received PDF generation request");

            var pdfBytes = await _pdfService.GeneratePdfFromHtmlAsync(
                request.HtmlContent, 
                request.Options);

            _logger.LogInformation("Returning PDF with size: {Size} bytes", pdfBytes.Length);

            return File(pdfBytes, "application/pdf", $"document_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF");
            return StatusCode(500, new { error = "Failed to generate PDF", details = ex.Message });
        }
    }

    /// <summary>
    /// Generate PDF from Handlebars template
    /// </summary>
    [HttpPost("generate-from-template")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GeneratePdfFromTemplate([FromBody] PdfRequest request)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(request.HtmlContent))
            {
                return BadRequest(new { error = "HtmlContent (template) is required" });
            }

            _logger.LogInformation("Received PDF generation request from template");

            var pdfBytes = await _pdfService.GeneratePdfFromTemplateAsync(
                request.HtmlContent,
                request.Data,
                request.Options);

            _logger.LogInformation("Returning PDF with size: {Size} bytes", pdfBytes.Length);

            return File(pdfBytes, "application/pdf", $"document_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating PDF from template");
            return StatusCode(500, new { error = "Failed to generate PDF from template", details = ex.Message });
        }
    }

    /// <summary>
    /// Simple endpoint to test PDF generation
    /// </summary>
    [HttpGet("test")]
    public async Task<IActionResult> TestPdfGeneration()
    {
        try
        {
            var htmlContent = @"
                <html>
                <head>
                    <style>
                        body { font-family: Arial, sans-serif; padding: 20px; }
                        h1 { color: #333; }
                        .content { margin-top: 20px; }
                    </style>
                </head>
                <body>
                    <h1>Test PDF Document</h1>
                    <div class='content'>
                        <p>This is a test PDF generated at: " + DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss UTC") + @"</p>
                        <p>If you can see this, the PDF generation is working correctly!</p>
                    </div>
                </body>
                </html>";

            var pdfBytes = await _pdfService.GeneratePdfFromHtmlAsync(htmlContent);

            return File(pdfBytes, "application/pdf", $"test_{DateTime.UtcNow:yyyyMMddHHmmss}.pdf");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in test PDF generation");
            return StatusCode(500, new { error = "Failed to generate test PDF", details = ex.Message });
        }
    }
}
