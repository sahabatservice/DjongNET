**Languages:** **English** | [Bahasa Indonesia](./id/deployment.md)

# Deployment

DjongNET applications compile to standard .NET 9 binaries with zero third-party NuGet dependencies, making deployment predictable across Linux, macOS, Windows, containers, and air-gapped servers.

## Production Build

Publish a self-contained or framework-dependent Release build:

```bash
dotnet publish -c Release -o ./publish
```

Or run directly via the CLI:

```bash
dotnet run --project src/DjongNET.Cli -- start
```

## Configuration with `.env`

Load environment variables at startup with `DjongEnv.Load()`:

```csharp
var env = DjongEnv.Load(".env", apply: true);
var app = new DjongApp("Production API", secret: env.Get("APP_SECRET"));
app.UseDefaults(rateLimitMax: env.GetInt("RATE_LIMIT", 120), csrf: env.GetBool("CSRF_ENABLED", true));
using var server = app.Listen(env.GetInt("PORT", 8080), host: env.Get("HOST", "localhost")!);
await server.WaitAsync();
```

Generate a strong `APP_SECRET`:

```bash
dotnet run --project src/DjongNET.Cli -- secret 32
```

## Reverse Proxy & TLS

`DjongServer` binds HTTP via `System.Net.HttpListener`. In production, terminate TLS in front of DjongNET using Nginx, Caddy, or a cloud load balancer:

```nginx
server {
    listen 443 ssl http2;
    server_name api.example.com;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_set_header Host $host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

## Health Checks & Documentation Hosting

- Configure orchestrator liveness/readiness probes against `GET /__djong/health`.
- Publish bilingual project documentation to GitHub Pages using `.github/workflows/pages.yml`, which executes `dotnet run --project src/DjongNET.Cli -- build:docs` and deploys `dist-site/`.

## Production Docker & Compose

The repository includes a multi-stage, zero-dependency `Dockerfile` and `docker-compose.yml`:

- **Zero-dependency multi-stage build**: Publishes with `mcr.microsoft.com/dotnet/sdk:9.0` and copies only the Release output into `mcr.microsoft.com/dotnet/runtime:9.0` (zero external NuGet packages).
- **Non-root execution**: Runs as the unprivileged .NET runtime user (`USER $APP_UID`).
- **Production environment**: Sets `DJONG_ENV=production`, `DOTNET_ENVIRONMENT=Production`, and `PORT=5000`.
- **Built-in healthcheck**: Checks `GET /__djong/health` on `127.0.0.1:5000` every 30 seconds.

Build and run with Docker Compose:

```bash
docker compose up --build -d
```

Inspect container status and logs:

```bash
docker compose ps
docker compose logs -f
```

Next: [Migration Guides](./migration-guides.md).
