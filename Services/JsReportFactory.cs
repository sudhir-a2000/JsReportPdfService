using jsreport.Local;
using jsreport.Binary.Linux;

namespace JsReportPdfService.Services;

/// <summary>
/// Factory for creating and configuring jsreport instances.
/// Provides different strategies for production vs development.
/// </summary>
public static class JsReportFactory
{
    /// <summary>
    /// Creates a long-running jsreport server (RECOMMENDED FOR PRODUCTION)
    /// - Starts once and keeps running
    /// - Much faster response times (no startup overhead)
    /// - Better resource utilization
    /// - Handles memory cleanup internally
    /// </summary>
    public static ILocalUtilityReportingService CreateDaemonInstance()
    {
        var workingDir = Path.Combine(Path.GetTempPath(), "jsreport");
        Directory.CreateDirectory(workingDir);
        
        return new LocalReporting()
            .UseBinary(JsReportBinary.GetBinary())
            .RunInDirectory(workingDir)
            .AsUtility()
            .Create();
    }

    /// <summary>
    /// Creates a utility instance (CURRENT APPROACH - TESTING/LOW VOLUME)
    /// - Creates new process per request
    /// - Slow but isolated
    /// - Good for testing or very low traffic
    /// </summary>
    public static ILocalUtilityReportingService CreateUtilityInstance()
    {
        return new LocalReporting()
            .UseBinary(JsReportBinary.GetBinary())
            .AsUtility()
            .Create();
    }
}
