namespace JsReportPdfService.Models;

public class PdfRequest
{
    public string? HtmlContent { get; set; }
    public string? TemplateUrl { get; set; }
    public Dictionary<string, object>? Data { get; set; }
    public PdfOptions Options { get; set; } = new();
}

public class PdfOptions
{
    public string Format { get; set; } = "A4";
    public string Orientation { get; set; } = "portrait";
    public string Margin { get; set; } = "1cm";
    public bool DisplayHeaderFooter { get; set; } = false;
    public string? HeaderTemplate { get; set; }
    public string? FooterTemplate { get; set; }
}
