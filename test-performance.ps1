# Performance Comparison: Current vs Optimized Strategy
# This helps you decide if you need to upgrade for production

param(
    [int]$TestIterations = 10
)

Write-Host "=== JsReport Strategy Performance Test ===" -ForegroundColor Cyan
Write-Host ""

$baseUrl = "http://localhost:8081"

# Test current implementation
Write-Host "Testing Current Implementation (Utility Mode)..." -ForegroundColor Yellow
Write-Host "Each request creates a new jsreport process" -ForegroundColor Gray
Write-Host ""

$results = @()
$stopwatch = [System.Diagnostics.Stopwatch]::StartNew()

for ($i = 1; $i -le $TestIterations; $i++) {
    Write-Host "  [$i/$TestIterations] " -NoNewline
    
    $iterStart = [DateTime]::Now
    
    try {
        $response = Invoke-WebRequest `
            -Uri "$baseUrl/api/pdf/test" `
            -Method Get `
            -TimeoutSec 30 `
            -ErrorAction Stop | Out-Null
        
        $duration = ([DateTime]::Now - $iterStart).TotalMilliseconds
        $results += $duration
        
        Write-Host "$([math]::Round($duration, 0)) ms" -ForegroundColor $(if ($duration -lt 1000) { "Green" } elseif ($duration -lt 3000) { "Yellow" } else { "Red" })
    }
    catch {
        Write-Host "Failed" -ForegroundColor Red
    }
}

$stopwatch.Stop()

Write-Host ""
Write-Host "=== Results Summary ===" -ForegroundColor Cyan
Write-Host ""

$stats = $results | Measure-Object -Average -Minimum -Maximum

Write-Host "Total Time: $([math]::Round($stopwatch.Elapsed.TotalSeconds, 2)) seconds" -ForegroundColor White
Write-Host "Average: $([math]::Round($stats.Average, 0)) ms" -ForegroundColor White
Write-Host "Fastest: $([math]::Round($stats.Minimum, 0)) ms" -ForegroundColor Green
Write-Host "Slowest: $([math]::Round($stats.Maximum, 0)) ms" -ForegroundColor Red
Write-Host "Throughput: $([math]::Round(60000 / $stats.Average, 1)) PDFs/minute" -ForegroundColor Yellow

Write-Host ""
Write-Host "=== Performance Assessment ===" -ForegroundColor Cyan

$avgTime = $stats.Average
$throughputPerHour = [math]::Round(3600000 / $avgTime, 0)

Write-Host "Expected throughput: ~$throughputPerHour PDFs/hour" -ForegroundColor White
Write-Host ""

if ($avgTime -lt 1000) {
    Write-Host "✓ EXCELLENT performance!" -ForegroundColor Green
    Write-Host "  Current strategy is well-suited for production" -ForegroundColor Gray
    Write-Host "  Can handle high traffic loads" -ForegroundColor Gray
}
elseif ($avgTime -lt 2000) {
    Write-Host "✓ GOOD performance" -ForegroundColor Green
    Write-Host "  Suitable for production with moderate traffic" -ForegroundColor Gray
    Write-Host "  Consider daemon mode for >500 PDFs/hour" -ForegroundColor Yellow
}
elseif ($avgTime -lt 4000) {
    Write-Host "⚠ ACCEPTABLE performance" -ForegroundColor Yellow
    Write-Host "  Works for low-traffic production (<100 PDFs/hour)" -ForegroundColor Gray
    Write-Host "  ⚡ RECOMMEND daemon mode for better performance" -ForegroundColor Yellow
}
else {
    Write-Host "⚠ SLOW performance" -ForegroundColor Red
    Write-Host "  Not recommended for production" -ForegroundColor Gray
    Write-Host "  ⚡ STRONGLY RECOMMEND daemon mode upgrade" -ForegroundColor Red
}

Write-Host ""
Write-Host "=== Traffic Suitability ===" -ForegroundColor Cyan

$scenarios = @(
    @{ Name = "Low Traffic"; Rate = 50; Color = "Green" }
    @{ Name = "Medium Traffic"; Rate = 200; Color = "Yellow" }
    @{ Name = "High Traffic"; Rate = 500; Color = "Yellow" }
    @{ Name = "Very High Traffic"; Rate = 1000; Color = "Red" }
)

foreach ($scenario in $scenarios) {
    $requestsPerHour = $scenario.Rate
    $avgTimeNeeded = $avgTime / 1000  # Convert to seconds
    $canHandle = $throughputPerHour -ge $requestsPerHour
    
    Write-Host "  $($scenario.Name) ($requestsPerHour PDFs/hour): " -NoNewline
    
    if ($canHandle) {
        Write-Host "✓ Can handle" -ForegroundColor Green
    }
    else {
        Write-Host "✗ Too slow (would need $([math]::Ceiling($requestsPerHour / $throughputPerHour)) instances)" -ForegroundColor $scenario.Color
    }
}

Write-Host ""
Write-Host "=== Recommendations ===" -ForegroundColor Cyan

if ($throughputPerHour -lt 100) {
    Write-Host "🚀 UPGRADE TO DAEMON MODE" -ForegroundColor Yellow
    Write-Host "   Expected improvement: 5-10x faster" -ForegroundColor Gray
    Write-Host "   Response time: 200-800ms (vs current $([math]::Round($avgTime, 0))ms)" -ForegroundColor Gray
    Write-Host ""
    Write-Host "   See PRODUCTION_STRATEGY_ANALYSIS.md for details" -ForegroundColor Cyan
}
elseif ($throughputPerHour -lt 300) {
    Write-Host "💡 CONSIDER DAEMON MODE for higher traffic" -ForegroundColor Yellow
    Write-Host "   Current performance is acceptable for <200 PDFs/hour" -ForegroundColor Gray
    Write-Host "   Daemon mode would provide 5x improvement if needed" -ForegroundColor Gray
}
else {
    Write-Host "✓ Current strategy is performing well!" -ForegroundColor Green
    Write-Host "   No immediate need to change" -ForegroundColor Gray
    Write-Host "   (But daemon mode would still be faster)" -ForegroundColor Gray
}

Write-Host ""
Write-Host "For detailed analysis, see: PRODUCTION_STRATEGY_ANALYSIS.md" -ForegroundColor Cyan
