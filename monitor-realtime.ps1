# Real-time Memory Monitor
# Monitors Docker container memory while you generate PDFs

param(
    [int]$RefreshSeconds = 2
)

$containerName = "jsreport-pdf-service"

Write-Host "=== Real-Time Memory Monitor ===" -ForegroundColor Cyan
Write-Host "Container: $containerName" -ForegroundColor Gray
Write-Host "Refresh Rate: $RefreshSeconds seconds" -ForegroundColor Gray
Write-Host "Press Ctrl+C to stop" -ForegroundColor Yellow
Write-Host ""

if (-not (docker ps --filter name=$containerName --format "{{.Status}}" 2>$null)) {
    Write-Host "✗ Container not running!" -ForegroundColor Red
    exit 1
}

$previousMem = 0
$startTime = Get-Date
$readings = @()

try {
    while ($true) {
        $stats = docker stats $containerName --no-stream --format "{{.MemUsage}},{{.MemPerc}},{{.CPUPerc}}" 2>$null
        
        if ($stats) {
            $parts = $stats -split ','
            $memUsage = $parts[0]
            $memPerc = $parts[1]
            $cpuPerc = $parts[2]
            
            # Extract numeric value
            $currentMem = [decimal]($memUsage -split ' / ')[0] -replace '[MiB|GiB]', ''
            
            $timestamp = (Get-Date).ToString("HH:mm:ss")
            $runtime = [math]::Round(((Get-Date) - $startTime).TotalMinutes, 1)
            
            # Calculate change
            $change = if ($previousMem -gt 0) {
                $delta = $currentMem - $previousMem
                if ($delta -gt 0) { "+$([math]::Round($delta, 1))" } 
                elseif ($delta -lt 0) { "$([math]::Round($delta, 1))" }
                else { "0" }
            } else { "0" }
            
            # Color based on trend
            $color = if ($change -match '^\+' -and [math]::Abs([decimal]$change) -gt 5) { "Red" }
                     elseif ($change -match '^\-') { "Green" }
                     else { "White" }
            
            # Store reading
            $readings += [PSCustomObject]@{
                Time = $timestamp
                Memory = $currentMem
                Change = $change
            }
            
            # Keep only last 20 readings
            if ($readings.Count -gt 20) {
                $readings = $readings[-20..-1]
            }
            
            Clear-Host
            Write-Host "=== Real-Time Memory Monitor ===" -ForegroundColor Cyan
            Write-Host "Container: $containerName | Runtime: $runtime min | Updated: $timestamp" -ForegroundColor Gray
            Write-Host ""
            
            Write-Host "Current Status:" -ForegroundColor Yellow
            Write-Host "  Memory: $memUsage ($memPerc)" -ForegroundColor $color
            Write-Host "  CPU: $cpuPerc" -ForegroundColor White
            Write-Host "  Change: $change MiB" -ForegroundColor $color
            Write-Host ""
            
            Write-Host "Recent History:" -ForegroundColor Yellow
            $readings | Format-Table -AutoSize
            
            Write-Host ""
            Write-Host "Monitoring... (Press Ctrl+C to stop)" -ForegroundColor Gray
            
            $previousMem = $currentMem
        }
        
        Start-Sleep -Seconds $RefreshSeconds
    }
} catch {
    Write-Host ""
    Write-Host "Monitoring stopped." -ForegroundColor Yellow
}
