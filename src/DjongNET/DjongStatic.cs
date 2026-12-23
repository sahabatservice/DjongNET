using System.Net;
using System.Text;

namespace DjongNET;

/// <summary>Static file helpers with a path traversal guard.</summary>
public static class DjongStatic
{
    private static readonly Dictionary<string, string> Mime = new(StringComparer.OrdinalIgnoreCase)
    {
        [".html"] = "text/html; charset=utf-8", [".htm"] = "text/html; charset=utf-8",
        [".css"] = "text/css; charset=utf-8", [".js"] = "text/javascript; charset=utf-8",
        [".json"] = "application/json; charset=utf-8", [".txt"] = "text/plain; charset=utf-8",
        [".md"] = "text/markdown; charset=utf-8", [".svg"] = "image/svg+xml", [".png"] = "image/png",
        [".jpg"] = "image/jpeg", [".jpeg"] = "image/jpeg", [".gif"] = "image/gif", [".webp"] = "image/webp",
        [".ico"] = "image/x-icon", [".woff2"] = "font/woff2", [".wasm"] = "application/wasm",
    };

    /// <summary>Returns the MIME type for a file name (falls back to application/octet-stream).</summary>
    public static string ContentType(string file) =>
        Mime.TryGetValue(Path.GetExtension(file), out var m) ? m : "application/octet-stream";

    /// <summary>
    /// Resolves a request-relative path inside <paramref name="root"/>. Returns null when the path escapes the root
    /// (dot-dot segments, encoded variants, backslashes, absolute paths or NUL bytes).
    /// </summary>
    public static string? Resolve(string root, string relative)
    {
        if (relative.AsSpan().IndexOfAny('\0', '\r', '\n') >= 0) return null;
        string decoded;
        try { decoded = Uri.UnescapeDataString(relative); }
        catch { return null; }
        if (decoded.AsSpan().IndexOfAny("\0\r\n:") >= 0) return null;
        decoded = decoded.Replace('\\', '/').TrimStart('/');
        if (decoded.Split('/').Any(s => s == "..")) return null;
        var rootFull = Path.GetFullPath(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        string full;
        try { full = Path.GetFullPath(Path.Combine(rootFull, decoded)); }
        catch { return null; }
        // Final defense: the canonical result must stay inside the canonical root.
        var inside = full.Equals(rootFull, StringComparison.OrdinalIgnoreCase)
            || full.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        return inside ? full : null;
    }
}

/// <summary>Static file serving helpers on <see cref="DjongApp"/>.</summary>
public sealed partial class DjongApp
{
    /// <summary>
    /// Serves files from <paramref name="directory"/> under the URL prefix. Directory requests serve <c>index.html</c>.
    /// Traversal attempts receive 403. Register this after your other routes when using the root prefix, because it captures every GET.
    /// </summary>
    public DjongApp Static(string urlPrefix, string directory)
    {
        var prefix = urlPrefix == "/" ? "" : "/" + urlPrefix.Trim('/');
        var cut = prefix.Length;
        Route("ALL", prefix + "/*", ctx =>
        {
            if (ctx.Method is not ("GET" or "HEAD")) { ctx.Json(new { ok = false, error = "Method not allowed" }, 405); return Task.CompletedTask; }
            var rel = ctx.Path.Length > cut ? ctx.Path[cut..] : "";
            var file = DjongStatic.Resolve(directory, rel);
            if (file is null) { ctx.Json(new { ok = false, error = "Forbidden" }, 403); return Task.CompletedTask; }
            if (Directory.Exists(file)) file = Path.Combine(file, "index.html");
            if (!File.Exists(file)) { ctx.Json(new { ok = false, error = "Not found" }, 404); return Task.CompletedTask; }
            ctx.Bytes(File.ReadAllBytes(file), DjongStatic.ContentType(file));
            return Task.CompletedTask;
        });
        return this;
    }
}
