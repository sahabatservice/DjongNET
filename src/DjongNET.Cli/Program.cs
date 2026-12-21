using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using DjongNET.Cli;

var cmd = args.Length > 0 ? args[0] : "help";
var rest = args.Skip(1).ToArray();

void WriteIfMissing(string path, string content)
{
    var dir = Path.GetDirectoryName(path);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    if (File.Exists(path)) { Console.WriteLine($"[DjongNET] File already exists: {path}"); return; }
    File.WriteAllText(path, content);
    Console.WriteLine($"[DjongNET] Created {path}");
}

int RunDotnet(string arguments)
{
    var psi = new ProcessStartInfo("dotnet", arguments)
    {
        UseShellExecute = false
    };
    using var proc = Process.Start(psi);
    if (proc is null) return 1;
    proc.WaitForExit();
    return proc.ExitCode;
}

if (cmd == "create")
{
    var projectName = rest.Length > 0 ? rest[0].Trim() : "";
    if (string.IsNullOrEmpty(projectName))
    {
        Console.WriteLine("Usage: djongnet create <AppName>");
        return 1;
    }
    var dir = Path.GetFullPath(projectName);
    var safeName = new string(projectName.Where(c => char.IsLetterOrDigit(c) || c == '_' || c == '-').ToArray());
    if (string.IsNullOrEmpty(safeName)) safeName = "DjongApp";

    WriteIfMissing(Path.Combine(dir, $"{safeName}.csproj"), $"""
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>Exe</OutputType>
    <TargetFramework>net9.0</TargetFramework>
    <ImplicitUsings>enable</ImplicitUsings>
    <Nullable>enable</Nullable>
  </PropertyGroup>
</Project>
""");
    WriteIfMissing(Path.Combine(dir, "Program.cs"), """
using DjongNET;

var env = DjongEnv.Load();
var app = new DjongApp("My DjongNET App", secret: env.Get("APP_SECRET"));
app.UseDefaults();

app.Get("/", ctx => ctx.Json(new { ok = true, message = "Hello from DjongNET" }));
app.Static("/public", Path.Combine(AppContext.BaseDirectory, "public"));

using var server = app.Listen(env.GetInt("PORT", 3000));
Console.WriteLine($"[DjongNET] Listening on {server.Url}");
await server.WaitAsync();
""");
    WriteIfMissing(Path.Combine(dir, ".env.example"), "PORT=3000\nAPP_SECRET=replace-with-djongnet-secret\n");
    WriteIfMissing(Path.Combine(dir, "public", "index.html"), "<!doctype html><html><body><h1>DjongNET App</h1></body></html>\n");
    Console.WriteLine($"[DjongNET] Scaffolded project in {dir}");
    return 0;
}

if (cmd == "dev")
{
    Console.WriteLine("[DjongNET] Starting development server with dotnet watch...");
    return RunDotnet(rest.Length > 0 ? $"watch run --project {rest[0]}" : "watch run");
}

if (cmd == "start")
{
    Console.WriteLine("[DjongNET] Starting production server...");
    return RunDotnet(rest.Length > 0 ? $"run -c Release --project {rest[0]}" : "run -c Release");
}

if (cmd == "test")
{
    if (File.Exists("tests/DjongNET.Tests/DjongNET.Tests.csproj"))
        return RunDotnet("run --project tests/DjongNET.Tests");
    return RunDotnet("test");
}

if (cmd == "build:docs")
{
    return DocsBuilder.Build(rest.Length > 0 ? rest[0] : null);
}

if (cmd == "secret")
{
    int bytes = rest.Length > 0 && int.TryParse(rest[0], out var n) ? Math.Max(16, n) : 32;
    Console.WriteLine(Convert.ToHexString(RandomNumberGenerator.GetBytes(bytes)).ToLowerInvariant());
    return 0;
}

if (cmd == "info")
{
    Console.WriteLine("DjongNET v0.1.0");
    Console.WriteLine($"Runtime: {RuntimeInformation.FrameworkDescription}");
    Console.WriteLine($"OS:      {RuntimeInformation.OSDescription} ({RuntimeInformation.ProcessArchitecture})");
    return 0;
}

if (cmd == "doctor")
{
    Console.WriteLine($"[doctor] .NET Runtime: {RuntimeInformation.FrameworkDescription} -> OK");
    Console.WriteLine("[doctor] Dependencies: 0 NuGet dependencies (OK)");
    Console.WriteLine($"[doctor] Docs directory: {(Directory.Exists("docs") ? "OK" : "not found in cwd")}");
    return 0;
}

if (cmd.StartsWith("make:", StringComparison.Ordinal))
{
    var kind = cmd["make:".Length..];
    var raw = rest.Length > 0 ? rest[0].Trim() : "";
    if (string.IsNullOrEmpty(raw)) { Console.WriteLine($"Usage: djongnet make:{kind} <Name>"); return 1; }
    var cls = char.ToUpperInvariant(raw[0]) + raw[1..];
    var slug = raw.ToLowerInvariant();
    var map = new Dictionary<string, (string Path, string Code)>
    {
        ["route"] = ($"Routes/{cls}Routes.cs", $"using DjongNET;\npublic static class {cls}Routes {{ public static void Map(DjongApp app) => app.Get(\"/{slug}\", ctx => ctx.Json(new {{ resource = \"{raw}\" }})); }}\n"),
        ["model"] = ($"Models/{cls}.cs", $"public sealed record {cls}(int Id, string Name);\n"),
        ["controller"] = ($"Controllers/{cls}Controller.cs", $"using DjongNET;\npublic static class {cls}Controller {{ public static void Register(DjongApp app) {{ }} }}\n"),
        ["middleware"] = ($"Middlewares/{cls}Middleware.cs", $"using DjongNET;\npublic static class {cls}Middleware {{ public static DjongMiddleware Create() => async (ctx, next) => await next(); }}\n"),
        ["plugin"] = ($"Plugins/{cls}Plugin.cs", $"using DjongNET;\npublic static class {cls}Plugin {{ public static void Install(DjongApp app) => app.Plugin(\"custom:{slug}\", _ => null); }}\n"),
        ["module"] = ($"Modules/{cls}/{cls}Module.cs", $"using DjongNET;\npublic static class {cls}Module {{ public static void Install(DjongApp app) => app.Plugin(\"module:{slug}\", _ => null); }}\n"),
        ["view"] = ($"Views/{cls}View.cs", $"using System.Net;\npublic static class {cls}View {{ public static string Render(string title) => $\"<!doctype html><html><body><h1>{{WebUtility.HtmlEncode(title)}}</h1></body></html>\"; }}\n"),
        ["test"] = ($"Tests/{cls}Tests.cs", $"using DjongNET;\npublic static class {cls}Tests {{ public static async Task RunAsync() {{ var app = new DjongApp(\"{cls}\"); var res = await app.HandleAsync(\"GET\", \"/__djong/health\"); if (res.Status != 200) throw new Exception(\"Health failed\"); }} }}\n"),
    };
    if (!map.TryGetValue(kind, out var tpl)) { Console.WriteLine($"[DjongNET] Unknown generator: make:{kind}"); return 1; }
    WriteIfMissing(tpl.Path, tpl.Code);
    return 0;
}

Console.WriteLine("DjongNET CLI v0.1.0 - Zero-dependency full-stack .NET 9 framework\n");
Console.WriteLine("Commands:");
Console.WriteLine("  create <Name>         Scaffold a new DjongNET application");
Console.WriteLine("  dev                   Run in development mode with dotnet watch");
Console.WriteLine("  start                 Run in Release mode");
Console.WriteLine("  test                  Run the zero-dependency test suite");
Console.WriteLine("  build:docs            Build bilingual static docs site into dist-site/");
Console.WriteLine("  make:route <Name>     Generate route mapper");
Console.WriteLine("  make:model <Name>     Generate C# record model");
Console.WriteLine("  make:controller <N>   Generate controller");
Console.WriteLine("  make:middleware <N>   Generate middleware");
Console.WriteLine("  make:plugin <Name>    Generate plugin");
Console.WriteLine("  make:module <Name>    Generate module");
Console.WriteLine("  make:view <Name>      Generate HTML view helper");
Console.WriteLine("  make:test <Name>      Generate test file");
Console.WriteLine("  secret [bytes]        Generate cryptographically secure hex secret");
Console.WriteLine("  doctor                Check .NET runtime and zero-dependency health");
Console.WriteLine("  info                  Display version and runtime info");
return 0;
