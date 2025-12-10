# Advanced Memory Profiling Script
# This script provides detailed insights into memory behavior

param(
    [int]$Iterations = 10,
    [int]$ConcurrentRequests = 1,
    [switch]$StressTest
)

$containerName = "jsreport-pdf-service"
$baseUrl = "http://localhost:8081"

Write-Host "=== Advanced Memory Profiling ===" -ForegroundColor Cyan
Write-Host "Iterations: $Iterations" -ForegroundColor Gray
Write-Host "Concurrent Requests: $ConcurrentRequests" -ForegroundColor Gray
Write-Host ""

# Check container
if (-not (docker ps --filter name=$containerName --format "{{.Status}}" 2>$null)) {
    Write-Host "✗ Container not running!" -ForegroundColor Red
    exit 1
}

# Function to get detailed stats
function Get-DetailedStats {
    $stats = docker stats $containerName --no-stream --format "json" 2>$null | ConvertFrom-Json
    return $stats
}

# Function to get container processes
function Get-ContainerProcesses {
    $processes = docker exec $containerName ps aux 2>$null
    return $processes
}

Write-Host "Initial State:" -ForegroundColor Yellow
Write-Host "-------------" -ForegroundColor Gray
$initialStats = Get-DetailedStats
Write-Host "Memory Usage: $($initialStats.MemUsage)" -ForegroundColor White
Write-Host "Memory %: $($initialStats.MemPerc)" -ForegroundColor White
Write-Host "CPU %: $($initialStats.CPUPerc)" -ForegroundColor White
Write-Host ""

# Run load test
Write-Host "Running Load Test..." -ForegroundColor Yellow
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

$results = @()
for ($i = 1; $i -le $Iterations; $i++) {
    $iterStart = [DateTime]::Now
    
    Write-Host "[$i/$Iterations] " -NoNewline -ForegroundColor Cyan
    
    # Get stats before
    $statsBefore = Get-DetailedStats
    $memBefore = $statsBefore.MemUsage -replace ' / .*', '' -replace 'MiB', '' -replace 'GiB', ''
    
    # Generate PDF
    $htmlRequest = @{
        htmlContent = "<html><body><h1>Test #$i - $(Get-Date)</h1><p>$('x' * 1000)</p></body></html>"
        options = @{ format = "A4" }
    } | ConvertTo-Json -Compress
    
    try {
        $pdfResponse = Invoke-WebRequest -Uri "$baseUrl/api/pdf/generate" `
            -Method Post `
            -ContentType "application/json" `
            -Body $htmlRequest `
            -TimeoutSec 30 -ErrorAction Stop
        
        $pdfSize = $pdfResponse.Content.Length
        
        # Get stats after
        Start-Sleep -Milliseconds 200
        $statsAfter = Get-DetailedStats
        $memAfter = $statsAfter.MemUsage -replace ' / .*', '' -replace 'MiB', '' -replace 'GiB', ''
        
        # Wait for GC
        Start-Sleep -Seconds 2
        $statsGC = Get-DetailedStats
        $memGC = $statsGC.MemUsage -replace ' / .*', '' -replace 'MiB', '' -replace 'GiB', ''
        
        $duration = ([DateTime]::Now - $iterStart).TotalMilliseconds
        
        $results += [PSCustomObject]@{
            Iteration = $i
            Duration = [math]::Round($duration, 0)
            PdfSize = $pdfSize
            MemBefore = [decimal]$memBefore
            MemAfter = [decimal]$memAfter
            MemGC = [decimal]$memGC
            Delta = [math]::Round([decimal]$memAfter - [decimal]$memBefore, 2)
            Released = [math]::Round([decimal]$memAfter - [decimal]$memGC, 2)
        }
        
        Write-Host "✓ ${duration}ms | PDF: ${pdfSize}B | Mem: $memBefore→$memAfter→$memGC MiB" -ForegroundColor Green
        
    } catch {
        Write-Host "✗ Failed: $($_.Exception.Message)" -ForegroundColor Red
    }
}

$stopwatch.Stop()

Write-Host ""
Write-Host "=== Results ===" -ForegroundColor Cyan
$results | Format-Table -AutoSize

Write-Host ""
Write-Host "=== Statistics ===" -ForegroundColor Cyan
Write-Host "Total Time: $($stopwatch.Elapsed.TotalSeconds) seconds" -ForegroundColor White
Write-Host "Average Response Time: $([math]::Round(($results | Measure-Object -Property Duration -Average).Average, 0)) ms" -ForegroundColor White
Write-Host "Average PDF Size: $(($results | Measure-Object -Property PdfSize -Average).Average) bytes" -ForegroundColor White
Write-Host ""

$memStats = $results | Measure-Object -Property Delta, Released -Average -Maximum -Minimum
Write-Host "Memory Delta (increase during generation):" -ForegroundColor Yellow
Write-Host "  Average: $([math]::Round($memStats[0].Average, 2)) MiB" -ForegroundColor White
Write-Host "  Max: $([math]::Round($memStats[0].Maximum, 2)) MiB" -ForegroundColor White
Write-Host "  Min: $([math]::Round($memStats[0].Minimum, 2)) MiB" -ForegroundColor White
Write-Host ""
Write-Host "Memory Released (after GC):" -ForegroundColor Yellow
Write-Host "  Average: $([math]::Round($memStats[1].Average, 2)) MiB" -ForegroundColor White
Write-Host "  Max: $([math]::Round($memStats[1].Maximum, 2)) MiB" -ForegroundColor White
Write-Host "  Min: $([math]::Round($memStats[1].Minimum, 2)) MiB" -ForegroundColor White
Write-Host ""

# Memory trend analysis
$initialMem = $results[0].MemBefore
$finalMem = $results[-1].MemGC
$totalMemGrowth = $finalMem - $initialMem

Write-Host "=== Memory Trend ===" -ForegroundColor Cyan
Write-Host "Initial Memory: $initialMem MiB" -ForegroundColor White
Write-Host "Final Memory: $finalMem MiB" -ForegroundColor White
Write-Host "Total Growth: $([math]::Round($totalMemGrowth, 2)) MiB over $Iterations iterations" -ForegroundColor $(if ($totalMemGrowth -lt 20) { "Green" } elseif ($totalMemGrowth -lt 50) { "Yellow" } else { "Red" })
Write-Host "Growth per Iteration: $([math]::Round($totalMemGrowth / $Iterations, 2)) MiB" -ForegroundColor White
Write-Host ""

# Assessment
Write-Host "=== Assessment ===" -ForegroundColor Cyan
$avgRelease = $memStats[1].Average
$avgGrowth = $totalMemGrowth / $Iterations

if ($avgRelease -gt 0 -and $avgGrowth -lt 5) {
    Write-Host "✓ EXCELLENT: Memory is being released effectively" -ForegroundColor Green
    Write-Host "  The application shows minimal memory growth over time" -ForegroundColor Gray
} elseif ($avgRelease -gt 0 -and $avgGrowth -lt 10) {
    Write-Host "✓ GOOD: Memory is being released, with minor growth" -ForegroundColor Green
    Write-Host "  Growth rate is acceptable for production use" -ForegroundColor Gray
} elseif ($avgRelease -gt 0) {
    Write-Host "⚠ WARNING: Memory is released but showing moderate growth" -ForegroundColor Yellow
    Write-Host "  Monitor in production and consider tuning GC settings" -ForegroundColor Gray
} else {
    Write-Host "✗ CONCERN: Limited memory release detected" -ForegroundColor Red
    Write-Host "  Review dispose patterns and GC configuration" -ForegroundColor Gray
}

Write-Host ""
Write-Host "For real-time monitoring, run:" -ForegroundColor Cyan
Write-Host "  docker stats $containerName" -ForegroundColor White
