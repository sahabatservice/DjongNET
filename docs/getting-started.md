**Languages:** **English** | [Bahasa Indonesia](./id/getting-started.md)

# Getting Started with DjongNET

`DjongNET` is a zero-NuGet-dependency, batteries-included full-stack .NET 9 framework inspired by the Nusantara *Djong* ship philosophy: self-contained, resilient, and built to last for decades on top of the .NET Base Class Library (BCL).

## Requirements

- .NET 9 SDK (`dotnet --version`)
- No NuGet packages, no external build tools, and no Kestrel configuration required.

## Quick Start

Install the package from [NuGet.org](https://www.nuget.org/packages/DjongNET) or scaffold a new application:

```bash
dotnet add package DjongNET
# or scaffold a new app
npx create-djong net my-app
```

Create a minimal application in `Program.cs`:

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

Run it with `dotnet run`. If port `3000` is busy, `app.Listen(3000)` automatically falls back to the next free port (`3001`, `3002`, ...) up to `maxPortTries`.

## Built-in Endpoints

| Endpoint | Method | Description |
| --- | --- | --- |
| `/__djong/health` | `GET` | JSON health report with uptime, route count, and registered RPC actions |
| `/__djong/rpc/<action>` | `POST` | Zero-API RPC invocation with automatic `DjongSchema` validation |
| `/__djong/mcp` | `POST` | JSON-RPC 2.0 MCP server (`tools/list`, `tools/call`) when `EnableMcp()` is enabled |
| `/__djong/llms.txt` | `GET` | Plain-text discovery index of registered RPC actions |

## CLI Reference

| Command | Description |
| --- | --- |
| `dotnet run --project src/DjongNET.Cli -- create <Name>` | Scaffold a new DjongNET project |
| `dotnet run --project src/DjongNET.Cli -- dev` | Run with `dotnet watch` hot reload |
| `dotnet run --project src/DjongNET.Cli -- start` | Run in Release configuration |
| `dotnet run --project src/DjongNET.Cli -- test` | Run the zero-dependency test suite |
| `dotnet run --project src/DjongNET.Cli -- build:docs` | Compile bilingual docs into `dist-site/` |
| `dotnet run --project src/DjongNET.Cli -- make:route <Name>` | Generate a route mapper |
| `dotnet run --project src/DjongNET.Cli -- make:model <Name>` | Generate a C# record model |
| `dotnet run --project src/DjongNET.Cli -- make:controller <Name>` | Generate a controller |
| `dotnet run --project src/DjongNET.Cli -- make:middleware <Name>` | Generate an onion middleware |
| `dotnet run --project src/DjongNET.Cli -- make:plugin <Name>` | Generate a toggleable plugin |
| `dotnet run --project src/DjongNET.Cli -- make:module <Name>` | Generate a modular feature slice |
| `dotnet run --project src/DjongNET.Cli -- make:view <Name>` | Generate an HTML view helper |
| `dotnet run --project src/DjongNET.Cli -- make:test <Name>` | Generate a test helper |
| `dotnet run --project src/DjongNET.Cli -- secret [bytes]` | Generate a cryptographically secure hex secret |
| `dotnet run --project src/DjongNET.Cli -- doctor` | Verify .NET runtime and zero-dependency health |
| `dotnet run --project src/DjongNET.Cli -- info` | Print version, runtime, and OS details |

Next: [Routing & RPC](./routing-and-rpc.md).

---

## Installation by Operating System

### Windows (PowerShell)
```powershell
winget install Microsoft.DotNet.SDK.9
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

### macOS (Homebrew)
```bash
brew install --cask dotnet-sdk
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```

### Linux (Ubuntu / Debian)
```bash
sudo apt-get update && sudo apt-get install -y dotnet-sdk-9.0 git
git clone https://github.com/sahabatservice/DjongNET.git
cd DjongNET
dotnet run --project src/DjongNET.Cli -- doctor
dotnet run --project tests/DjongNET.Tests
```
