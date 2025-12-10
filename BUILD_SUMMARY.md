# JsReport PDF Service - Build & Deployment Summary

## Problem Solved

The application was failing to build in Docker with compilation errors:
1. **Initial Error**: `'LocalReporting' does not contain a definition for 'Render' and 'RenderAsync'`
2. **Root Cause**: Incorrect usage of jsreport.Local API and missing Chrome sandbox configuration for Docker

## Fixes Applied

### 1. Code Fixes (PdfGenerationService.cs)
- **Fixed API Usage**: Changed from singleton `LocalReporting` injection to creating instances per request
- **Correct Method**: Using `RenderAsync` on `ILocalUtilityReportingService` (returned by `.Create()`)
- **Memory Management**: 
  - Creating new jsreport instance per request
  - Properly disposing with `KillAsync()` in finally block
  - Explicit GC calls to release memory immediately
  - Stream disposal with `DisposeAsync()`

### 2. Docker Configuration (Dockerfile)
- **Chrome Sandbox Fix**: Added environment variable for Chrome args:
  ```dockerfile
  ENV chrome_launchOptions_args="--no-sandbox,--disable-setuid-sandbox,--disable-dev-shm-usage,--disable-gpu"
  ```
- **Memory Optimization**: Environment variables for .NET GC tuning
- **Security**: Running as non-root user

### 3. Service Registration (Program.cs)
- **Simplified**: Removed singleton jsreport registration
- **Scoped Service**: Using scoped `PdfGenerationService` for proper disposal

## Memory Management Strategy

The application implements comprehensive memory release:

### Per-Request Cleanup
```csharp
finally
{
    // Kill jsreport instance
    if (rs != null)
    {
        await rs.KillAsync();
    }
    // Force GC
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
}
```

### Docker Resource Limits (docker-compose.yml)
- **Memory**: 1GB limit, 512MB reservation
- **CPU**: 2.0 CPUs limit, 0.5 CPU reservation

### .NET GC Configuration
```
DOTNET_gcServer=1
DOTNET_GCHeapCount=2
DOTNET_GCConserveMemory=5
```

## Testing Results

All tests passed successfully:

```
✓ Health check passed
✓ PDF generated from HTML (28,377 bytes)
✓ PDF generated from template (21,037 bytes)
✓ Simple test PDF (21,291 bytes)
```

## How to Use

### Build and Run
```powershell
# Build the Docker image
docker-compose build

# Start the service
docker-compose up -d

# Check logs
docker logs jsreport-pdf-service

# Test the service
./test-api.ps1
```

### API Endpoints

1. **Health Check**: GET `/health`
2. **Generate from HTML**: POST `/api/pdf/generate`
3. **Generate from Template**: POST `/api/pdf/generate-from-template`
4. **Simple Test**: GET `/api/pdf/test`
5. **Swagger UI**: GET `/swagger`

### Access
- **Service URL**: http://localhost:8081
- **Swagger**: http://localhost:8081/swagger

## Key Features

✅ **Memory-Optimized**: Properly releases memory after each PDF generation
✅ **Docker-Ready**: Configured for Linux containers with Chrome
✅ **Production-Ready**: Resource limits, health checks, logging
✅ **.NET 8**: Latest framework with performance improvements
✅ **API First**: RESTful with Swagger documentation

## Architecture Benefits

1. **Scoped Services**: Each request gets clean resources
2. **Explicit Cleanup**: No reliance on automatic GC
3. **Process Isolation**: jsreport process killed after each use
4. **Container Optimized**: Chrome configured for Docker/Kubernetes
5. **Resource Limits**: Prevents memory/CPU overconsumption

## Production Deployment

For Kubernetes:
- Use the included `k8s-deployment.yaml`
- Configure Horizontal Pod Autoscaler based on memory usage
- Set appropriate resource requests/limits
- Monitor memory usage and adjust GC settings if needed

## Notes

- The `--no-sandbox` flag is required for Chrome in Docker
- Each PDF generation creates a new jsreport instance for memory isolation
- GC is called explicitly after each generation to ensure timely cleanup
- The service is designed for containerized environments
