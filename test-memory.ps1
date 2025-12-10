# Memory Monitoring Script for JsReport PDF Service
# This script monitors memory usage before, during, and after PDF generation

Write-Host "=== Memory Monitoring Test ===" -ForegroundColor Cyan
Write-Host ""

$containerName = "jsreport-pdf-service"
$baseUrl = "http://localhost:8081"

# Function to get container memory usage
function Get-ContainerMemory {
    $stats = docker stats $containerName --no-stream --format "{{.MemUsage}}" 2>$null
    if ($stats) {
        # Parse memory usage (e.g., "123.4MiB / 1GiB" -> 123.4)
        $usage = ($stats -split '/')[0].Trim() -replace '[MiB|GiB]', ''
        return [decimal]$usage
    }
    return 0
}

# Function to generate multiple PDFs and monitor memory
function Test-MemoryRelease {
    param (
        [int]$iterations = 5
    )
    
    Write-Host "Monitoring memory for $iterations PDF generations..." -ForegroundColor Yellow
    Write-Host ""
    
    $memoryReadings = @()
    
    # Initial memory reading
    Start-Sleep -Seconds 2
    $initialMemory = Get-ContainerMemory
    Write-Host "Initial Memory: $initialMemory MiB" -ForegroundColor Gray
    Write-Host ""
    
    for ($i = 1; $i -le $iterations; $i++) {
        Write-Host "[$i/$iterations] Generating PDF..." -ForegroundColor Cyan
        
        # Memory before generation
        $memBefore = Get-ContainerMemory
        
        # Generate PDF
        $htmlRequest = @{
            htmlContent = @"
<html>
<head>
    <style>
        body { font-family: Arial; padding: 40px; }
        h1 { color: #2c3e50; }
        .large-content { height: 2000px; }
    </style>
</head>
<body>
    <h1>Memory Test Document #$i</h1>
    <p>Generated at: $(Get-Date -Format "yyyy-MM-dd HH:mm:ss")</p>
    <div class="large-content">
        <p>This is test iteration $i with some content to consume memory.</p>
    </div>
</body>
</html>
"@
            options = @{
                format = "A4"
                orientation = "portrait"
                margin = "1cm"
            }
        } | ConvertTo-Json -Depth 10
        
        try {
            $response = Invoke-WebRequest -Uri "$baseUrl/api/pdf/generate" `
                -Method Post `
                -ContentType "application/json" `
                -Body $htmlRequest `
                -OutFile "mem-test-$i.pdf" -ErrorAction Stop
            
            # Memory immediately after generation
            Start-Sleep -Milliseconds 500
            $memAfter = Get-ContainerMemory
            
            # Wait for GC to run
            Start-Sleep -Seconds 3
            $memAfterGC = Get-ContainerMemory
            
            $memoryReadings += [PSCustomObject]@{
                Iteration = $i
                Before = $memBefore
                After = $memAfter
                AfterGC = $memAfterGC
                Increase = [math]::Round($memAfter - $memBefore, 2)
                Released = [math]::Round($memAfter - $memAfterGC, 2)
                NetChange = [math]::Round($memAfterGC - $memBefore, 2)
            }
            
            Write-Host "  Before:  $memBefore MiB" -ForegroundColor Gray
            Write-Host "  After:   $memAfter MiB (+$([math]::Round($memAfter - $memBefore, 2)) MiB)" -ForegroundColor $(if ($memAfter - $memBefore -gt 50) { "Red" } else { "Yellow" })
            Write-Host "  After GC: $memAfterGC MiB (-$([math]::Round($memAfter - $memAfterGC, 2)) MiB)" -ForegroundColor $(if ($memAfter - $memAfterGC -gt 0) { "Green" } else { "Gray" })
            Write-Host "  Net: $([math]::Round($memAfterGC - $memBefore, 2)) MiB" -ForegroundColor $(if ($memAfterGC - $memBefore -lt 10) { "Green" } else { "Yellow" })
            Write-Host ""
            
        } catch {
            Write-Host "  ✗ Failed: $_" -ForegroundColor Red
        }
    }
    
    Write-Host ""
    Write-Host "=== Memory Usage Summary ===" -ForegroundColor Cyan
    $memoryReadings | Format-Table -AutoSize
    
    Write-Host ""
    Write-Host "=== Analysis ===" -ForegroundColor Cyan
    $avgIncrease = ($memoryReadings | Measure-Object -Property Increase -Average).Average
    $avgReleased = ($memoryReadings | Measure-Object -Property Released -Average).Average
    $avgNetChange = ($memoryReadings | Measure-Object -Property NetChange -Average).Average
    
    Write-Host "Average Memory Increase: $([math]::Round($avgIncrease, 2)) MiB" -ForegroundColor Yellow
    Write-Host "Average Memory Released: $([math]::Round($avgReleased, 2)) MiB" -ForegroundColor Green
    Write-Host "Average Net Change: $([math]::Round($avgNetChange, 2)) MiB" -ForegroundColor $(if ($avgNetChange -lt 5) { "Green" } else { "Yellow" })
    
    Write-Host ""
    if ($avgReleased -gt 0 -and $avgNetChange -lt 10) {
        Write-Host "✓ Memory is being released properly!" -ForegroundColor Green
        Write-Host "  - Memory increases during generation" -ForegroundColor Gray
        Write-Host "  - Memory is released after GC" -ForegroundColor Gray
        Write-Host "  - Net memory increase is minimal" -ForegroundColor Gray
    } elseif ($avgReleased -gt 0) {
        Write-Host "⚠ Memory is being released, but net increase is noticeable" -ForegroundColor Yellow
        Write-Host "  - Consider reducing generation frequency" -ForegroundColor Gray
    } else {
        Write-Host "✗ Memory may not be releasing properly" -ForegroundColor Red
        Write-Host "  - Check GC configuration" -ForegroundColor Gray
        Write-Host "  - Verify dispose calls are working" -ForegroundColor Gray
    }
    
    # Clean up test files
    Write-Host ""
    Write-Host "Cleaning up test files..." -ForegroundColor Gray
    Remove-Item "mem-test-*.pdf" -ErrorAction SilentlyContinue
}

# Check if container is running
$containerStatus = docker ps --filter name=$containerName --format "{{.Status}}" 2>$null
if (-not $containerStatus) {
    Write-Host "✗ Container '$containerName' is not running!" -ForegroundColor Red
    Write-Host "  Start it with: docker-compose up -d" -ForegroundColor Yellow
    exit 1
}

Write-Host "Container Status: $containerStatus" -ForegroundColor Green
Write-Host ""

# Run the test
Test-MemoryRelease -iterations 5

Write-Host ""
Write-Host "=== Continuous Monitoring ===" -ForegroundColor Cyan
Write-Host "To monitor memory in real-time, run:" -ForegroundColor Yellow
Write-Host "  docker stats $containerName" -ForegroundColor White
Write-Host ""
Write-Host "To see detailed container metrics:" -ForegroundColor Yellow
Write-Host "  docker stats $containerName --no-stream" -ForegroundColor White
