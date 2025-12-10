using Microsoft.AspNetCore.Mvc;
using System.Diagnostics;

namespace JsReportPdfService.Controllers;

[ApiController]
[Route("api/[controller]")]
public class MetricsController : ControllerBase
{
    [HttpGet]
    public IActionResult GetMetrics()
    {
        var process = Process.GetCurrentProcess();
        
        return Ok(new
        {
            timestamp = DateTime.UtcNow,
            memory = new
            {
                workingSet = process.WorkingSet64 / 1024 / 1024, // MB
                privateMemory = process.PrivateMemorySize64 / 1024 / 1024, // MB
                gcTotalMemory = GC.GetTotalMemory(false) / 1024 / 1024 // MB
            },
            gc = new
            {
                gen0Collections = GC.CollectionCount(0),
                gen1Collections = GC.CollectionCount(1),
                gen2Collections = GC.CollectionCount(2)
            },
            process = new
            {
                threadCount = process.Threads.Count,
                handleCount = process.HandleCount
            }
        });
    }
}
