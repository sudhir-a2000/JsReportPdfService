namespace JsReportPdfService.Services;

public interface IPdfGenerationService
{
    Task<byte[]> GeneratePdfFromHtmlAsync(string htmlContent, Models.PdfOptions? options = null);
    Task<byte[]> GeneratePdfFromTemplateAsync(string templateContent, object? data = null, Models.PdfOptions? options = null);
}
