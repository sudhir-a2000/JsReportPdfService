# Memory Release Verification Guide

This guide shows you how to verify that the JsReport PDF Service properly releases memory after each PDF generation.

## Quick Verification

### Method 1: Automated Memory Test (Recommended)
```powershell
./test-memory.ps1
```

This script:
- Generates 5 PDFs sequentially
- Monitors memory before, during, and after each generation
- Shows memory release after GC runs
- Provides analysis of memory behavior

**Expected Results:**
- Memory increases during PDF generation (1-3 MiB typically)
- Memory decreases after GC runs (0.2-0.5 MiB released)
- Net memory increase per iteration should be minimal (<5 MiB)

### Method 2: Advanced Profiling
```powershell
./test-memory-advanced.ps1 -Iterations 10
```

This provides:
- Detailed statistics over multiple iterations
- Memory trend analysis
- Response time metrics
- Assessment of memory management effectiveness

### Method 3: Real-Time Monitoring
```powershell
# Terminal 1: Start monitor
./monitor-realtime.ps1

# Terminal 2: Generate PDFs
./test-api.ps1
```

Watch memory usage in real-time as PDFs are generated.

## Manual Verification

### Using Docker Stats
```powershell
# Watch memory in real-time
docker stats jsreport-pdf-service

# Get single snapshot
docker stats jsreport-pdf-service --no-stream
```

### Step-by-Step Process

1. **Check initial memory:**
   ```powershell
   docker stats jsreport-pdf-service --no-stream
   ```
   Note the memory usage (e.g., 240 MiB)

2. **Generate a PDF:**
   ```powershell
   Invoke-WebRequest -Uri "http://localhost:8081/api/pdf/test" -OutFile "test.pdf"
   ```

3. **Check memory immediately after:**
   ```powershell
   docker stats jsreport-pdf-service --no-stream
   ```
   Memory should increase (e.g., to 242-245 MiB)

4. **Wait 3-5 seconds for GC:**
   ```powershell
   Start-Sleep -Seconds 5
   docker stats jsreport-pdf-service --no-stream
   ```
   Memory should decrease slightly (e.g., back to 241-243 MiB)

5. **Repeat steps 2-4 several times**
   - Memory should not continuously grow
   - Each cycle should return to a similar baseline
   - Total growth over 10 iterations should be <50 MiB

## Understanding the Results

### ✅ Good Signs (Memory is Released)
- Memory increases during generation
- Memory decreases after 2-5 seconds (GC runs)
- Net memory growth is <5 MiB per iteration
- Memory stabilizes after 5-10 iterations

### ⚠️ Warning Signs (Needs Attention)
- Memory increases but doesn't decrease
- Continuous growth of 10+ MiB per iteration
- Memory never stabilizes
- After 10 iterations, memory has grown >100 MiB

### 🔍 What's Happening Behind the Scenes

Our implementation ensures memory release through:

1. **Instance-per-Request Pattern:**
   ```csharp
   var rs = new LocalReporting()...Create();
   ```
   Each request gets a fresh jsreport instance

2. **Explicit Cleanup:**
   ```csharp
   finally {
       if (rs != null) {
           await rs.KillAsync();  // Kill jsreport process
       }
       GC.Collect();              // Force garbage collection
       GC.WaitForPendingFinalizers();
       GC.Collect();              // Ensure cleanup
   }
   ```

3. **Stream Disposal:**
   ```csharp
   using var memoryStream = new MemoryStream();
   await report.Content.DisposeAsync();
   ```

## Memory Behavior Explained

### Normal Memory Pattern
```
Generation Cycle:
Baseline (240 MiB) 
  → Generate PDF → Peak (243 MiB) [+3 MiB]
  → Dispose → After Dispose (242.5 MiB) [-0.5 MiB]
  → GC Runs → New Baseline (241 MiB) [-1.5 MiB]
  
Net Result: +1 MiB (acceptable)
```

### Why Some Memory Stays?
- **.NET memory pooling**: Keeps some buffers allocated
- **JIT compilation**: First few requests may increase memory
- **Chrome browser cache**: Some resources cached for performance
- **GC Gen2 objects**: Not all memory is immediately freed

This is normal and expected. The key is:
- **Memory doesn't continuously grow**
- **Growth rate slows down after initial requests**
- **Memory releases happen (even if partial)**

## Stress Testing

To test under load:
```powershell
./test-memory-advanced.ps1 -Iterations 50
```

Monitor for:
- Linear vs exponential growth (linear is good)
- Memory plateaus after ~20-30 iterations (good)
- No Out Of Memory errors (critical)

## Production Monitoring

### Docker Compose (Current Setup)
Memory limits are already configured:
```yaml
deploy:
  resources:
    limits:
      memory: 1G
    reservations:
      memory: 512M
```

### Kubernetes
Use these metrics:
```bash
kubectl top pod <pod-name>
kubectl describe pod <pod-name>
```

### Alerts to Set
- Memory usage >80% for >5 minutes
- Memory growth rate >50 MiB/hour
- Out Of Memory kills

## Troubleshooting

### If Memory Isn't Released

1. **Check GC is running:**
   ```powershell
   docker logs jsreport-pdf-service
   ```
   Look for GC logs

2. **Verify KillAsync is called:**
   Check application logs for disposal messages

3. **Increase GC aggressiveness:**
   Update `docker-compose.yml`:
   ```yaml
   environment:
     - DOTNET_GCConserveMemory=3  # More aggressive (was 5)
   ```

4. **Restart container:**
   ```powershell
   docker-compose restart
   ```

## Benchmarks

**Expected Performance:**
- Initial memory: ~200-250 MiB
- Memory per PDF: +1-3 MiB (temporary)
- Memory released: 0.2-1 MiB per GC cycle
- Steady state after 20 PDFs: ~250-300 MiB
- Maximum with limits: <1 GB

## Files in This Project

- `test-memory.ps1` - Quick 5-iteration memory test
- `test-memory-advanced.ps1` - Detailed profiling with statistics
- `monitor-realtime.ps1` - Live memory monitoring
- `test-api.ps1` - Functional API tests

## Summary

✅ **Memory IS being released** if:
- You see memory decrease after GC runs
- Net growth is minimal (<5 MiB per iteration)
- Memory stabilizes over time

❌ **Memory is NOT being released** if:
- Memory only goes up, never down
- Growth is >10 MiB per iteration consistently
- Container runs out of memory after 10-20 PDFs

Run `./test-memory.ps1` to verify your installation!
