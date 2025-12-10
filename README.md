# JsReport PDF Service

A .NET 8 Web API application for generating PDFs using jsreport with optimized memory management for containerized environments.

## Features

- ✅ PDF generation from HTML content
- ✅ PDF generation from Handlebars templates
- ✅ Optimized for Docker/Kubernetes deployments
- ✅ Memory-efficient with proper resource cleanup
- ✅ Chrome-based PDF rendering
- ✅ RESTful API with Swagger documentation
- ✅ Health check endpoint
- ✅ Configurable resource limits

## Memory Management Strategy

This application implements several strategies to ensure proper memory release:

### 1. **Scoped Service Lifetime**
- PDF service is registered as `Scoped`, ensuring disposal after each request
- Automatic cleanup of resources when request completes

### 2. **Explicit Resource Disposal**
- Stream disposal using `using` statements
- Explicit `DisposeAsync()` calls on report content
- Forced garbage collection after PDF generation

### 3. **Chrome Process Optimization**
```csharp
Args = new[]
{
    "--no-sandbox",
    "--disable-setuid-sandbox",
    "--disable-dev-shm-usage",      // Use /tmp instead of /dev/shm
    "--disable-gpu",
    "--single-process"               // Single process mode for better memory control
}
```

### 4. **Container Resource Limits**
- Memory limits in docker-compose (1GB limit, 512MB reservation)
- CPU limits (2.0 CPUs limit, 0.5 CPU reservation)
- .NET GC optimization environment variables

### 5. **Kubernetes Pod Auto-scaling**
When deploying to Kubernetes, use Horizontal Pod Autoscaler (HPA) based on memory:
```yaml
apiVersion: autoscaling/v2
kind: HorizontalPodAutoscaler
metadata:
  name: jsreport-pdf-hpa
spec:
  scaleTargetRef:
    apiVersion: apps/v1
    kind: Deployment
    name: jsreport-pdf-service
  minReplicas: 2
  maxReplicas: 10
  metrics:
  - type: Resource
    resource:
      name: memory
      target:
        type: Utilization
        averageUtilization: 70
```

## Getting Started

### Prerequisites

- .NET 8 SDK
- Docker Desktop
- PowerShell (for Windows)

### Local Development (Without Docker)

1. **Restore packages:**
```powershell
dotnet restore
```

2. **Run the application:**
```powershell
dotnet run
```

3. **Access Swagger UI:**
```
http://localhost:5000/swagger
```

### Docker Deployment

#### Build and Run with Docker

```powershell
# Build the Docker image
docker build -t jsreport-pdf-service .

# Run the container
docker run -d -p 8080:8080 --name jsreport-pdf `
  -e DOTNET_gcServer=1 `
  -e DOTNET_GCHeapCount=2 `
  -e DOTNET_GCConserveMemory=5 `
  --memory=1g `
  --cpus=2 `
  jsreport-pdf-service
```

#### Using Docker Compose

```powershell
# Production mode
docker-compose up -d

# Development mode
docker-compose -f docker-compose.dev.yml up

# View logs
docker-compose logs -f

# Stop services
docker-compose down
```

#### Scaling with Docker Compose

For multiple instances:

```powershell
docker-compose up -d --scale jsreport-pdf-service=3
```

## API Endpoints

### 1. Health Check
```http
GET /health
```

**Response:**
```json
{
  "status": "healthy",
  "timestamp": "2025-12-05T10:30:00Z"
}
```

### 2. Test PDF Generation
```http
GET /api/pdf/test
```

Returns a test PDF file.

### 3. Generate PDF from HTML
```http
POST /api/pdf/generate
Content-Type: application/json
```

**Request Body:**
```json
{
  "htmlContent": "<html><body><h1>Hello World</h1></body></html>",
  "options": {
    "format": "A4",
    "orientation": "portrait",
    "margin": "1cm",
    "displayHeaderFooter": false
  }
}
```

**Response:** PDF file (application/pdf)

### 4. Generate PDF from Handlebars Template
```http
POST /api/pdf/generate-from-template
Content-Type: application/json
```

**Request Body:**
```json
{
  "htmlContent": "<html><body><h1>Invoice #{{invoiceNumber}}</h1><p>Total: {{total}}</p></body></html>",
  "data": {
    "invoiceNumber": "12345",
    "total": "$1,500.00"
  },
  "options": {
    "format": "A4",
    "orientation": "portrait",
    "margin": "2cm"
  }
}
```

**Response:** PDF file (application/pdf)

## Testing with cURL

### Windows PowerShell

```powershell
# Test endpoint
Invoke-WebRequest -Uri "http://localhost:8080/api/pdf/test" -OutFile "test.pdf"

# Generate PDF from HTML
$body = @{
    htmlContent = "<html><body><h1>Test PDF</h1><p>Generated at $(Get-Date)</p></body></html>"
    options = @{
        format = "A4"
        orientation = "portrait"
    }
} | ConvertTo-Json

Invoke-RestMethod -Uri "http://localhost:8080/api/pdf/generate" `
  -Method POST `
  -ContentType "application/json" `
  -Body $body `
  -OutFile "output.pdf"
```

### Linux/Mac (curl)

```bash
# Test endpoint
curl -o test.pdf http://localhost:8080/api/pdf/test

# Generate PDF from HTML
curl -X POST http://localhost:8080/api/pdf/generate \
  -H "Content-Type: application/json" \
  -d '{
    "htmlContent": "<html><body><h1>Test PDF</h1></body></html>",
    "options": {
      "format": "A4",
      "orientation": "portrait"
    }
  }' \
  -o output.pdf
```

## Kubernetes Deployment

### Deployment YAML

Create `k8s-deployment.yaml`:

```yaml
apiVersion: apps/v1
kind: Deployment
metadata:
  name: jsreport-pdf-service
spec:
  replicas: 3
  selector:
    matchLabels:
      app: jsreport-pdf-service
  template:
    metadata:
      labels:
        app: jsreport-pdf-service
    spec:
      containers:
      - name: jsreport-pdf-service
        image: jsreport-pdf-service:latest
        ports:
        - containerPort: 8080
        env:
        - name: ASPNETCORE_ENVIRONMENT
          value: "Production"
        - name: DOTNET_gcServer
          value: "1"
        - name: DOTNET_GCHeapCount
          value: "2"
        - name: DOTNET_GCConserveMemory
          value: "5"
        resources:
          requests:
            memory: "512Mi"
            cpu: "500m"
          limits:
            memory: "1Gi"
            cpu: "2000m"
        livenessProbe:
          httpGet:
            path: /health
            port: 8080
          initialDelaySeconds: 30
          periodSeconds: 10
        readinessProbe:
          httpGet:
            path: /health
            port: 8080
          initialDelaySeconds: 20
          periodSeconds: 5
---
apiVersion: v1
kind: Service
metadata:
  name: jsreport-pdf-service
spec:
  selector:
    app: jsreport-pdf-service
  ports:
  - protocol: TCP
    port: 80
    targetPort: 8080
  type: LoadBalancer
---
apiVersion: autoscaling/v2
kind: HorizontalPodAutoscaler
metadata:
  name: jsreport-pdf-hpa
spec:
  scaleTargetRef:
    apiVersion: apps/v1
    kind: Deployment
    name: jsreport-pdf-service
  minReplicas: 2
  maxReplicas: 10
  metrics:
  - type: Resource
    resource:
      name: memory
      target:
        type: Utilization
        averageUtilization: 70
  - type: Resource
    resource:
      name: cpu
      target:
        type: Utilization
        averageUtilization: 80
```

### Deploy to Kubernetes

```powershell
# Apply deployment
kubectl apply -f k8s-deployment.yaml

# Check pods
kubectl get pods

# Check HPA status
kubectl get hpa

# View logs
kubectl logs -f deployment/jsreport-pdf-service

# Scale manually if needed
kubectl scale deployment jsreport-pdf-service --replicas=5
```

## Monitoring Memory Usage

### Docker Stats

```powershell
docker stats jsreport-pdf
```

### Kubernetes Metrics

```powershell
# Install metrics-server if not already installed
kubectl apply -f https://github.com/kubernetes-sigs/metrics-server/releases/latest/download/components.yaml

# View pod metrics
kubectl top pods

# View node metrics
kubectl top nodes
```

## Performance Tuning

### Environment Variables

| Variable | Description | Default | Recommended |
|----------|-------------|---------|-------------|
| `DOTNET_gcServer` | Enable server GC | 1 | 1 |
| `DOTNET_GCHeapCount` | Number of heaps | 2 | 2-4 |
| `DOTNET_GCConserveMemory` | Memory conservation (0-9) | 5 | 5-7 |
| `COMPlus_gcServer` | Legacy server GC | 1 | 1 |

### Memory Limits by Load

- **Low traffic** (< 10 PDFs/min): 512MB-1GB
- **Medium traffic** (10-50 PDFs/min): 1GB-2GB
- **High traffic** (> 50 PDFs/min): 2GB-4GB + auto-scaling

## Troubleshooting

### Out of Memory Errors

1. Increase container memory limits
2. Reduce concurrent requests
3. Check for memory leaks in custom code
4. Enable verbose GC logging:
```powershell
docker run -e DOTNET_GCLogFile=/tmp/gc.log -e DOTNET_GCLogFileSize=50000000 ...
```

### Slow PDF Generation

1. Check Chrome process limits
2. Increase CPU allocation
3. Use simpler HTML/CSS
4. Enable caching if using templates

### Container Crashes

1. Check logs: `docker logs jsreport-pdf`
2. Verify Chrome dependencies are installed
3. Check disk space for /tmp directory
4. Increase `--shm-size` if needed:
```powershell
docker run --shm-size=2g ...
```

## License

MIT License

## Contributing

Contributions are welcome! Please open an issue or submit a pull request.

## Support

For issues and questions:
- Check the [jsreport documentation](https://jsreport.net/learn)
- Review Docker best practices
- Check Kubernetes HPA documentation
