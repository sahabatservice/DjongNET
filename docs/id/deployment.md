**Bahasa:** [English](../deployment.md) | **Bahasa Indonesia**

# Deployment

Aplikasi DjongNET dikompilasi menjadi biner .NET 9 standar tanpa dependensi NuGet pihak ketiga, sehingga deployment konsisten di Linux, macOS, Windows, kontainer, maupun server *air-gapped*.

## Build Produksi

Publikasikan build Release:

```bash
dotnet publish -c Release -o ./publish
```

Atau jalankan langsung melalui CLI:

```bash
dotnet run --project src/DjongNET.Cli -- start
```

## Konfigurasi dengan `.env`

Muat variabel lingkungan saat startup memakai `DjongEnv.Load()`:

```csharp
var env = DjongEnv.Load(".env", apply: true);
var app = new DjongApp("Production API", secret: env.Get("APP_SECRET"));
app.UseDefaults(rateLimitMax: env.GetInt("RATE_LIMIT", 120), csrf: env.GetBool("CSRF_ENABLED", true));
using var server = app.Listen(env.GetInt("PORT", 8080), host: env.Get("HOST", "localhost")!);
await server.WaitAsync();
```

Buat `APP_SECRET` yang kuat:

```bash
dotnet run --project src/DjongNET.Cli -- secret 32
```

## Reverse Proxy & TLS

`DjongServer` menjalankan HTTP melalui `System.Net.HttpListener`. Di produksi, terminasi TLS di depan DjongNET memakai Nginx, Caddy, atau load balancer cloud:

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

## Health Check & Hosting Dokumentasi

- Arahkan liveness/readiness probe orkestrator ke `GET /__djong/health`.
- Publikasikan dokumentasi dwibahasa ke GitHub Pages memakai `.github/workflows/pages.yml`, yang menjalankan `dotnet run --project src/DjongNET.Cli -- build:docs` dan men-deploy `dist-site/`.

Selanjutnya: [Panduan Migrasi](./migration-guides.md).
