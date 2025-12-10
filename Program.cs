using JsReportPdfService.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

// Register Adaptive Hybrid PDF service as singleton
// Intelligently switches between modes based on load:
// - LOW LOAD (<5 req/5min): UTILITY mode - kills Chrome, releases memory to ~250 MiB
// - HIGH LOAD (≥20 req/5min): DAEMON mode - reuses Chrome, ~480 MiB, 20x faster
builder.Services.AddSingleton<IPdfGenerationService, AdaptiveHybridPdfService>();

// Configure memory limits
builder.WebHost.ConfigureKestrel(serverOptions =>
{
    serverOptions.Limits.MaxRequestBodySize = 50 * 1024 * 1024; // 50 MB
});

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseAuthorization();

app.MapControllers();

// Health check endpoint
app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTime.UtcNow }));

// Graceful shutdown for hybrid service
var lifetime = app.Services.GetRequiredService<IHostApplicationLifetime>();
lifetime.ApplicationStopping.Register(() =>
{
    var pdfService = app.Services.GetService<IPdfGenerationService>();
    if (pdfService is IDisposable disposable)
    {
        disposable.Dispose();
    }
});

app.Run();
