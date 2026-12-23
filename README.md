**Languages:** **English** | [Bahasa Indonesia](./README.id.md)

<div align="center">

<img src="./assets/djongnet-logo.svg" alt="DjongNET Logo" width="280" />

# DjongNET

**Zero-Dependency, Batteries-Included Full-Stack .NET 9 Framework**

[![NuGet](https://img.shields.io/nuget/v/DjongNET?style=flat-square&color=004880)](https://www.nuget.org/packages/DjongNET)
[![CI](https://img.shields.io/github/actions/workflow/status/sahabatservice/DjongNET/ci.yml?branch=main&label=CI)](https://github.com/sahabatservice/DjongNET/actions/workflows/ci.yml)
[![Docs Pages](https://img.shields.io/github/actions/workflow/status/sahabatservice/DjongNET/pages.yml?branch=main&label=Docs%20Pages)](https://github.com/sahabatservice/DjongNET/actions/workflows/pages.yml)
[![Dependencies](https://img.shields.io/badge/Dependencies-0-16a34a)](./src/DjongNET/DjongNET.csproj)
[![License](https://img.shields.io/badge/License-MIT-2563eb)](./LICENSE)
[![.NET](https://img.shields.io/badge/.NET-9.0-512bd4)](https://dotnet.microsoft.com/)

[NuGet](https://www.nuget.org/packages/DjongNET) · [Docs](https://sahabatservice.github.io/DjongNET/) · [Playground](https://sahabatservice.github.io/DjongLang/playground.html) · [Examples](#quick-start) · [Djong Ecosystem Portal](https://sahabatservice.github.io/)

</div>

---

## Overview & Philosophy

`DjongNET` is a self-contained full-stack web framework for C# and .NET 9 built strictly on the .NET Base Class Library (BCL) with **0 NuGet dependencies**.

Named after the Nusantara *Djong* ocean-going vessels engineered for long-distance structural durability without iron fasteners, `DjongNET` eliminates third-party package trees and transitive supply-chain exposure. All backend batteries (`Db`, `Cache`, `Jobs`, `I18n`, `Events`, `Rbac`) are lazily initialized on first access, keeping startup fast and memory usage bounded across Windows, macOS, and Linux.

---

## Quick Start

Install `DjongNET` from [NuGet.org](https://www.nuget.org/packages/DjongNET) or scaffold a new project:

```bash
dotnet add package DjongNET
# or scaffold a new app
npx create-djong net my-app
```

Create a minimal `Program.cs` using `DjongApp`, `DjongSchema`, and the built-in MCP endpoint:

```csharp
using DjongNET;

var app = new DjongApp("My DjongNET App");
app.UseDefaults();

app.Get("/", ctx => ctx.Json(new { ok = true, message = "Welcome to DjongNET" }));

app.Action("greet", DjongSchema.Object(new()
{
    ["name"] = DjongSchema.String().Min(1).Describe("Person to greet")
}).Describe("Return a greeting"), (input, _) => new
{
    greeting = $"Hello, {input!["name"]!.GetValue<string>()}!"
});

app.EnableMcp();

using var server = app.Listen(3000);
Console.WriteLine($"Listening on {server.Url}");
await server.WaitAsync();
```

Run the test suite or scaffold a new application via the built-in CLI:

```bash
dotnet run --project tests/DjongNET.Tests
dotnet run --project src/DjongNET.Cli -- create MyApp
dotnet run --project src/DjongNET.Cli -- doctor
```

---

## Built-in Capabilities

| Category | Capabilities |
| --- | --- |
| **Core & Routing** | Segment router (`:param`, `*`), onion middleware pipeline, auto-port fallback HTTP listener, in-memory `HandleAsync` test dispatch |
| **Zero-API RPC & Validation** | Typed RPC endpoints (`/__djong/rpc/<action>`) with fluent `DjongSchema` validation and JSON Schema generation |
| **AI & Agent Discovery** | Built-in JSON-RPC 2.0 MCP server (`/__djong/mcp`), `/__djong/llms.txt` action manifest, `/__djong/health` probe |
| **Enterprise Security (5 Controls)** | 1. SSRF URL guard (`DjongSecurity.IsSafeExternalUrl`) blocking localhost, RFC1918, link-local, and IPv4-mapped IPv6<br>2. Token revocation (`jti`) and brute-force login lockout (`DjongAuth`)<br>3. Recursive secret redaction (`DjongSecurity.RedactSecrets`) for logs and payloads<br>4. CSP nonce generation and HSTS headers (`djong:security`)<br>5. Signed HMAC-SHA256 webhooks with replay-window validation and SSRF guard (`DjongWebhooks`) |
| **Auth, Access & Data Safety** | PBKDF2-SHA256 password hashing (100,000 iterations), HMAC-SHA256 tokens, RFC 6238 TOTP (`DjongTotp`), wildcard RBAC (`DjongRbac`), CSRF, CORS, rate limiting, path-traversal static guard, CSV formula-injection guard, NDJSON streaming |
| **Backend Batteries** | Lazy-initialized `DjongDB`, bounded TTL `DjongCache`, priority `DjongJobs` with retries/DLQ, wildcard `DjongEvents`, `DjongI18n`, `.env` loader (`DjongEnv`), toggleable plugin lifecycle (`Plugin`, `DisablePlugin`, `EnablePlugin`, `Unplug`) |
| **Benchmark (`ubuntu-latest`)** | **239,673 req/s** in-process dispatch throughput (pure .NET 9 BCL, 0 NuGet packages) |

---

## Installation (Windows / macOS / Linux)

**NuGet Package (Recommended):**

```bash
dotnet add package DjongNET
npx create-djong net my-app
```

**Windows (PowerShell):**

```powershell
winget install Microsoft.DotNet.SDK.9
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

**macOS (Homebrew):**

```bash
brew install --cask dotnet-sdk
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

**Linux (Ubuntu / Debian):**

```bash
sudo apt-get update && sudo apt-get install -y dotnet-sdk-9.0 git
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

---

## Documentation & Examples

- **Hosted Documentation:** [sahabatservice.github.io/DjongNET](https://sahabatservice.github.io/DjongNET/)
- **CLI Scaffolding:** `dotnet run --project src/DjongNET.Cli -- create MyApp`
- **Reference Chapters (`docs/`):**
  1. [Getting Started](./docs/getting-started.md)
  2. [Routing & Zero-API RPC](./docs/routing-and-rpc.md)
  3. [UI, Static Assets & Offline Patterns](./docs/ui-and-offline.md)
  4. [Backend Batteries](./docs/batteries-backend.md)
  5. [Security & 20-Year Longevity](./docs/security-and-longevity.md)
  6. [Plugins & Extending](./docs/plugins-and-extending.md)
  7. [API Reference](./docs/api-reference.md)
  8. [Deployment](./docs/deployment.md)
  9. [Migration Guides](./docs/migration-guides.md)
  10. [Architecture](./docs/architecture.md)

---

## Djong Ecosystem

Explore the full zero-dependency multi-language ecosystem at the **[Djong Ecosystem Portal](https://sahabatservice.github.io/)**:

| Project | Runtime | Summary | Links |
| --- | --- | --- | --- |
| **DjongJS** | Node.js 22+ | Full-stack reactive framework (Signals, Zero-API RPC, SQLite, MCP) | [Repo](https://github.com/sahabatservice/DjongJS) · [Docs](https://sahabatservice.github.io/DjongJS/) |
| **DjongPY** | Python 3.11+ | Full-stack framework with ASGI 3.0, SQLite, Auth, and MCP | [Repo](https://github.com/sahabatservice/DjongPY) · [Docs](https://sahabatservice.github.io/DjongPY/) |
| **DjongPHP** | PHP 8.1+ | Zero-Composer framework with PSR-4 autoloader, SQLite, and MCP | [Repo](https://github.com/sahabatservice/DjongPHP) · [Docs](https://sahabatservice.github.io/DjongPHP/) |
| **DjongNET** | .NET 9 | Zero-NuGet C# framework on .NET BCL (239,673 req/s) | [Repo](https://github.com/sahabatservice/DjongNET) · [Docs](https://sahabatservice.github.io/DjongNET/) |
| **DjongGO** | Go 1.22+ | Single-binary `http.Handler` framework on Go stdlib (288,983 req/s) | [Repo](https://github.com/sahabatservice/DjongGO) · [Docs](https://sahabatservice.github.io/DjongGO/) |
| **DjongRS** | Rust 1.70+ | Pure-`std` memory-safe framework with zero crates (2,228,849 req/s) | [Repo](https://github.com/sahabatservice/DjongRS) · [Docs](https://sahabatservice.github.io/DjongRS/) |
| **DjongLang** | Python 3.11+ | Immutable-by-default `.djong` language with JS/Python/C11 transpiler | [Repo](https://github.com/sahabatservice/DjongLang) · [Docs](https://sahabatservice.github.io/DjongLang/) |

---

## License

[MIT](./LICENSE)
