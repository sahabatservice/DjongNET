using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace DjongNET.Cli;

/// <summary>Zero-dependency static documentation site builder for GitHub Pages (<c>dist-site/</c>).</summary>
internal static class DocsBuilder
{
    private const string SiteBaseUrl = "https://sahabatservice.github.io/DjongNET";

    /// <summary>Metadata for a bilingual documentation chapter.</summary>
    private sealed record DocChapter(string Slug, string Title, string TitleId);

    /// <summary>Metadata for a sibling framework in the Djong ecosystem.</summary>
    private sealed record EcosystemProject(string Name, string BaseUrl, string Tagline);

    private static readonly EcosystemProject[] Ecosystem =
    [
        new("DjongJS", "https://sahabatservice.github.io/DjongJS/", "Node.js 22+ & Signals"),
        new("DjongPY", "https://sahabatservice.github.io/DjongPY/", "Python 3.11+ & ASGI 3.0"),
        new("DjongPHP", "https://sahabatservice.github.io/DjongPHP/", "PHP 8.1+ & 0 Composer"),
        new("DjongNET", "https://sahabatservice.github.io/DjongNET/", ".NET 9 & 0 NuGet"),
        new("DjongGO", "https://sahabatservice.github.io/DjongGO/", "Go & Single Binary"),
        new("DjongRS", "https://sahabatservice.github.io/DjongRS/", "Rust & Pure std"),
    ];

    private static readonly DocChapter[] Chapters =
    [
        new("getting-started", "Getting Started", "Memulai"),
        new("routing-and-rpc", "Routing & RPC", "Routing & RPC"),
        new("ui-and-offline", "UI & Offline", "UI & Offline"),
        new("batteries-backend", "Batteries Backend", "Backend Batteries"),
        new("security-and-longevity", "Security & 20-Year Longevity", "Keamanan & 20 Tahun"),
        new("plugins-and-extending", "Plugins & Extending", "Plugin & Ekstensi"),
        new("api-reference", "API Reference", "Referensi API"),
        new("deployment", "Deployment", "Deployment"),
        new("migration-guides", "Migration Guides", "Panduan Migrasi"),
        new("architecture", "Architecture", "Arsitektur"),
    ];

    /// <summary>Builds bilingual HTML documentation from <c>docs/</c> and <c>docs/id/</c> into <c>dist-site/</c>.</summary>
    public static int Build(string? rootDir = null)
    {
        var root = FindRepoRoot(rootDir ?? Directory.GetCurrentDirectory());
        var docsDir = Path.Combine(root, "docs");
        var docsIdDir = Path.Combine(docsDir, "id");
        var assetsDir = Path.Combine(root, "assets");
        var outDir = Path.Combine(root, "dist-site");

        if (!Directory.Exists(docsDir))
        {
            Console.Error.WriteLine($"[DjongNET] docs/ directory not found under {root}");
            return 1;
        }

        if (Directory.Exists(outDir)) Directory.Delete(outDir, recursive: true);
        Directory.CreateDirectory(Path.Combine(outDir, "id"));
        Directory.CreateDirectory(Path.Combine(outDir, "assets"));

        foreach (var asset in new[] { "djongnet-logo.svg", "favicon.svg" })
        {
            var src = Path.Combine(assetsDir, asset);
            if (File.Exists(src))
            {
                File.Copy(src, Path.Combine(outDir, "assets", asset), overwrite: true);
            }
        }

        foreach (var ch in Chapters)
        {
            var enPath = Path.Combine(docsDir, $"{ch.Slug}.md");
            var idPath = Path.Combine(docsIdDir, $"{ch.Slug}.md");
            if (!File.Exists(enPath))
            {
                Console.Error.WriteLine($"[DjongNET] Missing English chapter: {enPath}");
                return 1;
            }
            if (!File.Exists(idPath))
            {
                Console.Error.WriteLine($"[DjongNET] Missing Indonesian chapter: {idPath}");
                return 1;
            }

            var enHtml = RenderMarkdown(File.ReadAllText(enPath));
            var idHtml = RenderMarkdown(File.ReadAllText(idPath));

            File.WriteAllText(
                Path.Combine(outDir, $"{ch.Slug}.html"),
                PageShell(ch.Title, "en", ch.Slug, enHtml, "./"),
                Encoding.UTF8);

            File.WriteAllText(
                Path.Combine(outDir, "id", $"{ch.Slug}.html"),
                PageShell(ch.TitleId, "id", ch.Slug, idHtml, "../"),
                Encoding.UTF8);
        }

        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
        File.Copy(Path.Combine(outDir, "getting-started.html"), Path.Combine(outDir, "index.html"), overwrite: true);
        File.Copy(Path.Combine(outDir, "id", "getting-started.html"), Path.Combine(outDir, "id", "index.html"), overwrite: true);
        File.WriteAllText(Path.Combine(outDir, "playground.html"), PlaygroundPage(), utf8NoBom);
        File.WriteAllText(Path.Combine(outDir, "robots.txt"), BuildRobotsTxt(), utf8NoBom);
        File.WriteAllText(Path.Combine(outDir, "sitemap.xml"), BuildSitemapXml(), utf8NoBom);
        File.WriteAllText(Path.Combine(outDir, "llms.txt"), BuildLlmsTxt(), utf8NoBom);

        Console.WriteLine($"[DjongNET] Built {Chapters.Length * 2} bilingual documentation pages + playground.html + SEO/GEO files in {outDir}");
        return 0;
    }

    /// <summary>Walks parent directories from <paramref name="start"/> until a <c>docs/</c> directory is found.</summary>
    private static string FindRepoRoot(string start)
    {
        var dir = new DirectoryInfo(Path.GetFullPath(start));
        while (dir is not null)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "docs"))) return dir.FullName;
            dir = dir.Parent;
        }
        return Path.GetFullPath(start);
    }

    /// <summary>HTML-encodes text for safe embedding in generated markup.</summary>
    private static string Esc(string s) => WebUtility.HtmlEncode(s);

    /// <summary>Escapes characters for safe inclusion inside JSON-LD string literals.</summary>
    private static string JsonEsc(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (var c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                case '<': sb.Append("\\u003c"); break;
                case '>': sb.Append("\\u003e"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    /// <summary>Renders canonical, hreflang, Open Graph, Twitter Card, and JSON-LD head tags for a chapter page.</summary>
    private static string RenderSeoHead(string title, string lang, string activeSlug)
    {
        var isId = lang == "id";
        var enUrl = $"{SiteBaseUrl}/{activeSlug}.html";
        var idUrl = $"{SiteBaseUrl}/id/{activeSlug}.html";
        var canonicalUrl = isId ? idUrl : enUrl;
        var fullTitle = $"{title} - DjongNET";
        var description = isId
            ? $"Dokumentasi DjongNET: {title}. Framework web full-stack .NET 9 tanpa dependensi NuGet dengan Zero-API RPC, reactive signals, SSE, MCP, dan keamanan bawaan."
            : $"DjongNET documentation: {title}. Zero-dependency .NET 9 full-stack web framework with Zero-API RPC, reactive signals, SSE, MCP, and built-in security.";

        var jsonLd =
            "{\"@context\":\"https://schema.org\",\"@graph\":[" +
            "{\"@type\":\"SoftwareApplication\"," +
            "\"name\":\"DjongNET\"," +
            "\"applicationCategory\":\"DeveloperApplication\"," +
            "\"operatingSystem\":\"Cross-platform (.NET 9+)\"," +
            "\"softwareVersion\":\"0.1.0\"," +
            "\"programmingLanguage\":\"C#\"," +
            "\"license\":\"https://opensource.org/licenses/MIT\"," +
            $"\"url\":\"{SiteBaseUrl}/\"," +
            "\"codeRepository\":\"https://github.com/sahabatservice/DjongNET\"," +
            "\"description\":\"Zero-dependency full-stack .NET 9 web framework with Zero-API RPC, reactive signals, SSE realtime, MCP server, and built-in security.\"}," +
            "{\"@type\":\"TechArticle\"," +
            $"\"headline\":\"{JsonEsc(fullTitle)}\"," +
            $"\"description\":\"{JsonEsc(description)}\"," +
            $"\"inLanguage\":\"{JsonEsc(lang)}\"," +
            $"\"url\":\"{JsonEsc(canonicalUrl)}\"," +
            "\"isPartOf\":{\"@type\":\"WebSite\",\"name\":\"DjongNET Documentation\",\"url\":\"" + SiteBaseUrl + "/\"}}" +
            "]}";

        return $"""
  <meta name="description" content="{Esc(description)}" />
  <link rel="canonical" href="{Esc(canonicalUrl)}" />
  <link rel="alternate" hreflang="en" href="{Esc(enUrl)}" />
  <link rel="alternate" hreflang="id" href="{Esc(idUrl)}" />
  <link rel="alternate" hreflang="x-default" href="{Esc(enUrl)}" />
  <meta property="og:type" content="article" />
  <meta property="og:title" content="{Esc(fullTitle)}" />
  <meta property="og:description" content="{Esc(description)}" />
  <meta property="og:url" content="{Esc(canonicalUrl)}" />
  <meta property="og:site_name" content="DjongNET" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="{Esc(fullTitle)}" />
  <meta name="twitter:description" content="{Esc(description)}" />
  <script type="application/ld+json">{jsonLd}</script>
""";
    }

    /// <summary>Generates the <c>robots.txt</c> file allowing search engines and AI crawlers.</summary>
    private static string BuildRobotsTxt() =>
        $"""
User-agent: *
Allow: /

User-agent: GPTBot
Allow: /

User-agent: OAI-SearchBot
Allow: /

User-agent: ClaudeBot
Allow: /

User-agent: PerplexityBot
Allow: /

User-agent: Google-Extended
Allow: /

Sitemap: {SiteBaseUrl}/sitemap.xml
""";

    /// <summary>Generates the XML sitemap listing all English, Indonesian, and playground pages.</summary>
    private static string BuildSitemapXml()
    {
        var sb = new StringBuilder();
        sb.AppendLine("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        sb.AppendLine("<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        sb.AppendLine($"  <url><loc>{SiteBaseUrl}/</loc></url>");
        sb.AppendLine($"  <url><loc>{SiteBaseUrl}/id/</loc></url>");
        foreach (var ch in Chapters)
        {
            sb.AppendLine($"  <url><loc>{SiteBaseUrl}/{ch.Slug}.html</loc></url>");
        }
        foreach (var ch in Chapters)
        {
            sb.AppendLine($"  <url><loc>{SiteBaseUrl}/id/{ch.Slug}.html</loc></url>");
        }
        sb.AppendLine($"  <url><loc>{SiteBaseUrl}/playground.html</loc></url>");
        sb.AppendLine("</urlset>");
        return sb.ToString();
    }

    /// <summary>Generates the <c>llms.txt</c> overview manifest for AI assistants.</summary>
    private static string BuildLlmsTxt()
    {
        var sb = new StringBuilder();
        sb.AppendLine("# DjongNET");
        sb.AppendLine();
        sb.AppendLine("> Zero-dependency full-stack .NET 9 web framework (0 NuGet dependencies) built on the .NET BCL for 20-year longevity.");
        sb.AppendLine();
        sb.AppendLine("## Overview");
        sb.AppendLine("- Runtime: .NET 9+ (C#, pure BCL, 0 external NuGet packages)");
        sb.AppendLine("- Core Capabilities: HTTP/1.1 router & middleware, Zero-API RPC (`/__djong/rpc/*`) with schema validation, reactive signals micro-client (`/__djong/client.js`), SSE realtime pub/sub (`/__djong/live`), native MCP server (`/__djong/mcp`), SSR templates, zero-SDK AI client, SQLite/storage & backend batteries, Prometheus metrics, and built-in security (CSRF, SSRF guard, HMAC sessions, CSP, rate limiting).");
        sb.AppendLine("- Repository: https://github.com/sahabatservice/DjongNET");
        sb.AppendLine("- Djong Ecosystem Portal: https://sahabatservice.github.io/");
        sb.AppendLine();
        sb.AppendLine("## Documentation (English)");
        foreach (var ch in Chapters)
        {
            sb.AppendLine($"- [{ch.Title}]({SiteBaseUrl}/{ch.Slug}.html)");
        }
        sb.AppendLine($"- [Live Playground]({SiteBaseUrl}/playground.html)");
        sb.AppendLine();
        sb.AppendLine("## Documentation (Bahasa Indonesia)");
        foreach (var ch in Chapters)
        {
            sb.AppendLine($"- [{ch.TitleId}]({SiteBaseUrl}/id/{ch.Slug}.html)");
        }
        sb.AppendLine();
        sb.AppendLine("## Djong Ecosystem");
        sb.AppendLine("- [Djong Ecosystem Hub](https://sahabatservice.github.io/)");
        foreach (var item in Ecosystem)
        {
            sb.AppendLine($"- [{item.Name}]({item.BaseUrl}) - {item.Tagline}");
        }
        return sb.ToString();
    }

    /// <summary>Converts heading text into a lowercase hyphenated HTML anchor slug.</summary>
    private static string Slugify(string text)
    {
        var cleaned = Regex.Replace(text.ToLowerInvariant(), @"[^a-z0-9\s-]", "").Trim();
        return Regex.Replace(cleaned, @"\s+", "-");
    }

    /// <summary>Sanitizes link URLs and rewrites relative <c>.md</c> references to <c>.html</c>.</summary>
    private static string NormalizeHref(string href)
    {
        var trimmed = href.Trim();
        if (Regex.IsMatch(trimmed, @"^(javascript|data|vbscript):", RegexOptions.IgnoreCase)) return "#";
        if (Regex.IsMatch(trimmed, @"^https?://", RegexOptions.IgnoreCase) || trimmed.StartsWith('#')) return trimmed;
        return Regex.Replace(trimmed, @"\.md(#.*)?$", ".html$1", RegexOptions.IgnoreCase);
    }

    /// <summary>Renders inline Markdown syntax (code spans, links, bold, and italic) on already HTML-escaped text.</summary>
    private static string RenderInline(string escapedText)
    {
        var codeTokens = new List<string>();
        var text = Regex.Replace(escapedText, @"`([^`]+)`", m =>
        {
            var idx = codeTokens.Count;
            codeTokens.Add($"<code>{m.Groups[1].Value}</code>");
            return $"@@CODE_{idx}@@";
        });

        text = Regex.Replace(text, @"\[([^\]]+)\]\(([^)]+)\)", m =>
        {
            var label = m.Groups[1].Value;
            var safeHref = NormalizeHref(WebUtility.HtmlDecode(m.Groups[2].Value));
            var isExternal = Regex.IsMatch(safeHref, @"^https?://", RegexOptions.IgnoreCase);
            var attrs = isExternal ? " target=\"_blank\" rel=\"noopener noreferrer\"" : "";
            return $"<a href=\"{Esc(safeHref)}\"{attrs}>{label}</a>";
        });

        text = Regex.Replace(text, @"\*\*([^*]+)\*\*", "<strong>$1</strong>");
        text = Regex.Replace(text, @"(^|[\s(])\*([^*]+)\*(?=[\s).,;:!?]|$)", "$1<em>$2</em>");

        for (int i = 0; i < codeTokens.Count; i++)
            text = text.Replace($"@@CODE_{i}@@", codeTokens[i]);

        return text;
    }

    /// <summary>Splits a pipe-delimited Markdown table row into trimmed cell strings.</summary>
    private static string[] ParseTableCells(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.StartsWith('|')) trimmed = trimmed[1..];
        if (trimmed.EndsWith('|')) trimmed = trimmed[..^1];
        return trimmed.Split('|').Select(c => c.Trim()).ToArray();
    }

    /// <summary>Returns <see langword="true"/> when <paramref name="line"/> is a valid GFM table header separator row.</summary>
    private static bool IsTableSeparator(string line)
    {
        var trimmed = line.Trim();
        if (!trimmed.Contains('|') || !trimmed.Contains('-')) return false;
        var cells = ParseTableCells(trimmed);
        return cells.Length > 0 && cells.All(c => Regex.IsMatch(c, @"^:?-{3,}:?$"));
    }

    /// <summary>Converts a Markdown document into HTML blocks (headings, code fences, tables, lists, blockquotes, and paragraphs).</summary>
    private static string RenderMarkdown(string md)
    {
        var rawLines = md.Replace("\r\n", "\n").Split('\n');
        var outBlocks = new List<string>();
        int i = 0;

        while (i < rawLines.Length)
        {
            var line = rawLines[i];
            var trimmed = line.Trim();

            if (trimmed.Length == 0) { i++; continue; }

            // Fenced code blocks
            var fence = Regex.Match(trimmed, @"^```([a-zA-Z0-9_+-]*)$");
            if (fence.Success)
            {
                var lang = string.IsNullOrEmpty(fence.Groups[1].Value) ? "text" : fence.Groups[1].Value;
                var codeLines = new List<string>();
                i++;
                while (i < rawLines.Length && !rawLines[i].Trim().StartsWith("```", StringComparison.Ordinal))
                {
                    codeLines.Add(rawLines[i]);
                    i++;
                }
                if (i < rawLines.Length) i++;
                var escapedCode = Esc(string.Join('\n', codeLines));
                outBlocks.Add(
                    $"<div class=\"code-block\">" +
                    $"<div class=\"code-head\"><span>{Esc(lang)}</span><button type=\"button\" class=\"copy-btn\" onclick=\"copyCode(this)\">Copy</button></div>" +
                    $"<pre><code>{escapedCode}</code></pre></div>");
                continue;
            }

            // Headings (h1 - h4)
            var heading = Regex.Match(trimmed, @"^(#{1,4})\s+(.+)$");
            if (heading.Success)
            {
                var level = heading.Groups[1].Value.Length;
                var rawTitle = heading.Groups[2].Value.Trim();
                outBlocks.Add($"<h{level} id=\"{Slugify(rawTitle)}\">{RenderInline(Esc(rawTitle))}</h{level}>");
                i++;
                continue;
            }

            // Horizontal rule
            if (Regex.IsMatch(trimmed, @"^(-{3,}|\*{3,}|_{3,})$"))
            {
                outBlocks.Add("<hr />");
                i++;
                continue;
            }

            // GFM table
            if (trimmed.Contains('|') && i + 1 < rawLines.Length && IsTableSeparator(rawLines[i + 1]))
            {
                var headers = ParseTableCells(trimmed);
                i += 2;
                var rows = new List<string[]>();
                while (i < rawLines.Length && rawLines[i].Trim().Contains('|') && rawLines[i].Trim().Length > 0)
                {
                    rows.Add(ParseTableCells(rawLines[i]));
                    i++;
                }
                var thead = "<thead><tr>" + string.Join("", headers.Select(h => $"<th>{RenderInline(Esc(h))}</th>")) + "</tr></thead>";
                var tbody = "<tbody>" + string.Join("", rows.Select(r =>
                    "<tr>" + string.Join("", headers.Select((_, idx) => $"<td>{RenderInline(Esc(idx < r.Length ? r[idx] : ""))}</td>")) + "</tr>")) + "</tbody>";
                outBlocks.Add($"<div class=\"table-wrap\"><table>{thead}{tbody}</table></div>");
                continue;
            }

            // Blockquote
            if (trimmed.StartsWith('>'))
            {
                var q = new List<string>();
                while (i < rawLines.Length && rawLines[i].Trim().StartsWith('>'))
                {
                    q.Add(Regex.Replace(rawLines[i].Trim(), @"^>\s?", ""));
                    i++;
                }
                outBlocks.Add($"<blockquote><p>{RenderInline(Esc(string.Join(' ', q)))}</p></blockquote>");
                continue;
            }

            // Unordered list
            if (Regex.IsMatch(trimmed, @"^[-*]\s+"))
            {
                var items = new List<string>();
                while (i < rawLines.Length && Regex.IsMatch(rawLines[i].Trim(), @"^[-*]\s+"))
                {
                    items.Add($"<li>{RenderInline(Esc(Regex.Replace(rawLines[i].Trim(), @"^[-*]\s+", "")))}</li>");
                    i++;
                }
                outBlocks.Add($"<ul>{string.Join("", items)}</ul>");
                continue;
            }

            // Ordered list
            if (Regex.IsMatch(trimmed, @"^\d+\.\s+"))
            {
                var items = new List<string>();
                while (i < rawLines.Length && Regex.IsMatch(rawLines[i].Trim(), @"^\d+\.\s+"))
                {
                    items.Add($"<li>{RenderInline(Esc(Regex.Replace(rawLines[i].Trim(), @"^\d+\.\s+", "")))}</li>");
                    i++;
                }
                outBlocks.Add($"<ol>{string.Join("", items)}</ol>");
                continue;
            }

            // Paragraph
            var para = new List<string>();
            while (i < rawLines.Length)
            {
                var t = rawLines[i].Trim();
                if (t.Length == 0) break;
                if (Regex.IsMatch(t, @"^(#{1,4}\s+|```|[-*]\s+|\d+\.\s+|>|(-{3,}|\*{3,}|_{3,})$)")) break;
                if (t.Contains('|') && i + 1 < rawLines.Length && IsTableSeparator(rawLines[i + 1])) break;
                para.Add(t);
                i++;
            }
            outBlocks.Add($"<p>{RenderInline(Esc(string.Join(' ', para)))}</p>");
        }

        return string.Join('\n', outBlocks);
    }

    /// <summary>Renders the sidebar pill switcher linking to all sibling Djong ecosystem sites.</summary>
    private static string RenderEcosystemSwitcher(bool isId)
    {
        var suffix = isId ? "id/" : "";
        var heading = isId ? "Ekosistem Djong" : "Djong Ecosystem";
        var sb = new StringBuilder();
        sb.Append($"<div class=\"eco-switch\"><div class=\"nav-label\">{Esc(heading)}</div><div class=\"eco-pills\">");
        foreach (var item in Ecosystem)
        {
            var href = item.BaseUrl + suffix;
            if (item.Name == "DjongNET")
            {
                sb.Append($"<a class=\"eco-pill active\" href=\"{Esc(href)}\" aria-current=\"page\">{Esc(item.Name)}</a>");
            }
            else
            {
                sb.Append($"<a class=\"eco-pill\" href=\"{Esc(href)}\" target=\"_blank\" rel=\"noopener noreferrer\">{Esc(item.Name)}</a>");
            }
        }
        sb.Append("</div></div>");
        return sb.ToString();
    }

    /// <summary>Renders the footer promo grid showcasing sibling frameworks in the Djong ecosystem.</summary>
    private static string RenderEcosystemPromo(bool isId)
    {
        var suffix = isId ? "id/" : "";
        var heading = isId ? "Ekosistem Djong — Bahasa Lain" : "Djong Ecosystem — Other Languages";
        var sb = new StringBuilder();
        sb.Append($"<section class=\"eco-promo\" aria-label=\"{Esc(heading)}\"><h2>{Esc(heading)}</h2><div class=\"eco-grid\">");
        foreach (var item in Ecosystem)
        {
            if (item.Name == "DjongNET") continue;
            var href = item.BaseUrl + suffix;
            sb.Append($"<a class=\"eco-card\" href=\"{Esc(href)}\" target=\"_blank\" rel=\"noopener noreferrer\">");
            sb.Append($"<span class=\"eco-card-name\">{Esc(item.Name)}</span>");
            sb.Append($"<span class=\"eco-card-tag\">{Esc(item.Tagline)}</span>");
            sb.Append("</a>");
        }
        sb.Append("</div></section>");
        return sb.ToString();
    }

    /// <summary>Wraps rendered chapter HTML in the full responsive documentation layout shell.</summary>
    private static string PageShell(string title, string lang, string activeSlug, string bodyHtml, string rootPrefix)
    {
        var isId = lang == "id";
        var navSb = new StringBuilder();
        int activeIdx = -1;

        for (int idx = 0; idx < Chapters.Length; idx++)
        {
            var ch = Chapters[idx];
            if (ch.Slug == activeSlug) activeIdx = idx;
            var href = $"{rootPrefix}{(isId ? "id/" : "")}{ch.Slug}.html";
            var label = isId ? ch.TitleId : ch.Title;
            var cls = ch.Slug == activeSlug ? " class=\"active\"" : "";
            navSb.Append($"<li><a href=\"{href}\"{cls}>{Esc(label)}</a></li>");
        }

        var prev = activeIdx > 0 ? Chapters[activeIdx - 1] : null;
        var next = activeIdx >= 0 && activeIdx < Chapters.Length - 1 ? Chapters[activeIdx + 1] : null;
        var prevCard = prev is not null
            ? $"<a class=\"pager-card\" href=\"{rootPrefix}{(isId ? "id/" : "")}{prev.Slug}.html\"><span class=\"pager-label\">{(isId ? "Sebelumnya" : "Previous")}</span><span class=\"pager-title\">{Esc(isId ? prev.TitleId : prev.Title)}</span></a>"
            : "<span></span>";
        var nextCard = next is not null
            ? $"<a class=\"pager-card pager-next\" href=\"{rootPrefix}{(isId ? "id/" : "")}{next.Slug}.html\"><span class=\"pager-label\">{(isId ? "Selanjutnya" : "Next")}</span><span class=\"pager-title\">{Esc(isId ? next.TitleId : next.Title)}</span></a>"
            : "<span></span>";

        var enHref = $"{rootPrefix}{activeSlug}.html";
        var idHref = $"{rootPrefix}id/{activeSlug}.html";
        var ecoSwitchHtml = RenderEcosystemSwitcher(isId);
        var ecoPromoHtml = RenderEcosystemPromo(isId);
        var seoHead = RenderSeoHead(title, lang, activeSlug);

        return $$"""
<!doctype html>
<html lang="{{lang}}">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <link rel="icon" type="image/svg+xml" href="{{rootPrefix}}assets/favicon.svg" />
  <title>{{Esc(title)}} - DjongNET</title>
{{seoHead}}
  <style>
    :root { --bg: #0b1120; --surface: #0f172a; --surface-2: #111827; --border: #1e293b; --text: #e2e8f0; --muted: #94a3b8; --heading: #f8fafc; --accent: #38bdf8; --accent-soft: rgba(56, 189, 248, 0.12); }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; background: var(--bg); color: var(--text); display: grid; grid-template-columns: 276px minmax(0, 1fr); min-height: 100vh; line-height: 1.65; }
    aside { position: sticky; top: 0; height: 100vh; overflow-y: auto; background: var(--surface); border-right: 1px solid var(--border); padding: 22px 18px; display: flex; flex-direction: column; }
    .brand { display: block; padding: 4px 4px 18px; margin-bottom: 14px; border-bottom: 1px solid var(--border); }
    .brand img { display: block; width: 220px; max-width: 100%; height: auto; }
    .nav-label { font-size: 11px; font-weight: 700; letter-spacing: 0.08em; text-transform: uppercase; color: #64748b; padding: 0 10px 8px; }
    aside ul { list-style: none; padding: 0; margin: 0; }
    aside li { margin: 2px 0; }
    aside li a { display: block; padding: 8px 12px; border-radius: 8px; color: var(--muted); text-decoration: none; font-size: 14px; }
    aside li a:hover { background: rgba(148, 163, 184, 0.08); color: var(--heading); }
    aside li a.active { background: var(--accent-soft); color: var(--accent); font-weight: 600; }
    .sidebar-footer { margin-top: auto; padding-top: 16px; border-top: 1px solid var(--border); display: flex; flex-direction: column; gap: 6px; }
    .sidebar-footer a { color: var(--muted); text-decoration: none; font-size: 13px; padding: 6px 10px; border-radius: 6px; }
    .sidebar-footer a:hover { color: var(--accent); background: rgba(148, 163, 184, 0.08); }
    main { padding: 24px 48px 64px; max-width: 960px; width: 100%; }
    .topbar { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; padding-bottom: 16px; margin-bottom: 28px; border-bottom: 1px solid var(--border); }
    .topbar-title { font-size: 13px; color: var(--muted); font-weight: 600; }
    .topbar-actions { display: flex; align-items: center; gap: 8px; flex-wrap: wrap; }
    .pill { display: inline-flex; align-items: center; padding: 6px 12px; border-radius: 999px; font-size: 13px; font-weight: 500; text-decoration: none; color: var(--muted); border: 1px solid var(--border); background: var(--surface); }
    .pill:hover { color: var(--heading); border-color: #334155; }
    .pill.active { color: var(--accent); border-color: rgba(56, 189, 248, 0.45); background: var(--accent-soft); }
    article h1 { font-size: 32px; line-height: 1.25; color: var(--heading); margin: 0 0 16px; }
    article h2 { font-size: 22px; line-height: 1.3; color: var(--heading); margin: 34px 0 12px; padding-bottom: 8px; border-bottom: 1px solid var(--border); }
    article h3 { font-size: 17px; color: var(--heading); margin: 24px 0 8px; }
    article h4 { font-size: 15px; color: var(--heading); margin: 18px 0 6px; }
    article p { margin: 0 0 14px; color: #cbd5e1; }
    article a { color: var(--accent); text-decoration: none; }
    article a:hover { text-decoration: underline; }
    article ul, article ol { margin: 0 0 16px; padding-left: 22px; color: #cbd5e1; }
    article li { margin: 6px 0; }
    article hr { border: none; border-top: 1px solid var(--border); margin: 28px 0; }
    article blockquote { margin: 16px 0; padding: 12px 16px; border-left: 3px solid var(--accent); background: var(--surface); border-radius: 0 8px 8px 0; }
    article blockquote p { margin: 0; color: #cbd5e1; }
    code { font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; background: #1e293b; color: #7dd3fc; padding: 2px 6px; border-radius: 5px; font-size: 13px; }
    .code-block { margin: 16px 0 20px; border: 1px solid var(--border); border-radius: 10px; overflow: hidden; background: var(--surface-2); }
    .code-head { display: flex; justify-content: space-between; align-items: center; padding: 7px 14px; background: var(--surface); border-bottom: 1px solid var(--border); font-size: 12px; color: var(--muted); text-transform: lowercase; }
    .copy-btn { background: transparent; border: 1px solid #334155; color: var(--muted); border-radius: 6px; padding: 2px 8px; font-size: 11px; cursor: pointer; }
    .copy-btn:hover { color: var(--heading); border-color: var(--accent); }
    pre { margin: 0; padding: 16px; overflow-x: auto; font-size: 13.5px; line-height: 1.55; }
    pre code { background: none; color: #e2e8f0; padding: 0; font-size: 13.5px; }
    .table-wrap { width: 100%; overflow-x: auto; margin: 16px 0 22px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); }
    table { width: 100%; border-collapse: collapse; font-size: 14px; text-align: left; }
    th { background: #131f33; color: var(--heading); font-weight: 600; padding: 11px 14px; border-bottom: 1px solid var(--border); white-space: nowrap; }
    td { padding: 10px 14px; border-bottom: 1px solid var(--border); color: #cbd5e1; vertical-align: top; }
    tbody tr:last-child td { border-bottom: none; }
    .pager { display: grid; grid-template-columns: 1fr 1fr; gap: 14px; margin-top: 40px; padding-top: 24px; border-top: 1px solid var(--border); }
    .pager-card { display: flex; flex-direction: column; padding: 14px 16px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); text-decoration: none; }
    .pager-card:hover { border-color: var(--accent); }
    .pager-next { text-align: right; }
    .pager-label { font-size: 12px; color: var(--muted); margin-bottom: 4px; }
    .pager-title { font-size: 15px; font-weight: 600; color: var(--accent); }
    .eco-switch { margin-top: 18px; padding-top: 16px; border-top: 1px solid var(--border); }
    .eco-pills { display: flex; flex-wrap: wrap; gap: 6px; padding: 0 10px; }
    .eco-pill { display: inline-flex; align-items: center; padding: 4px 9px; border-radius: 999px; font-size: 12px; font-weight: 500; color: var(--muted); border: 1px solid var(--border); background: var(--bg); text-decoration: none; }
    .eco-pill:hover { color: var(--heading); border-color: var(--accent); }
    .eco-pill.active { color: var(--accent); border-color: rgba(56, 189, 248, 0.45); background: var(--accent-soft); font-weight: 600; }
    .eco-promo { margin-top: 36px; padding-top: 24px; border-top: 1px solid var(--border); }
    .eco-promo h2 { margin: 0 0 14px; font-size: 17px; color: var(--heading); }
    .eco-grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(160px, 1fr)); gap: 12px; }
    .eco-card { display: flex; flex-direction: column; gap: 4px; padding: 12px 14px; border: 1px solid var(--border); border-radius: 10px; background: var(--surface); text-decoration: none; }
    .eco-card:hover { border-color: var(--accent); background: #131f33; }
    .eco-card-name { font-size: 14px; font-weight: 600; color: var(--accent); }
    .eco-card-tag { font-size: 12px; color: var(--muted); line-height: 1.4; }
    @media (max-width: 860px) { body { grid-template-columns: 1fr; } aside { position: static; height: auto; border-right: none; border-bottom: 1px solid var(--border); } main { padding: 20px 18px 48px; } .pager { grid-template-columns: 1fr; } }
  </style>
</head>
<body>
  <aside>
    <a class="brand" href="{{rootPrefix}}{{(isId ? "id/" : "")}}index.html">
      <img src="{{rootPrefix}}assets/djongnet-logo.svg" alt="DjongNET" />
    </a>
    <div class="nav-label">{{(isId ? "Dokumentasi" : "Documentation")}}</div>
    <ul>{{navSb}}</ul>
    {{ecoSwitchHtml}}
    <div class="sidebar-footer">
      <a href="{{rootPrefix}}playground.html">Live Playground</a>
      <a href="https://github.com/sahabatservice/DjongNET" target="_blank" rel="noopener noreferrer">GitHub Repository</a>
    </div>
  </aside>
  <main>
    <div class="topbar">
      <div class="topbar-title">DjongNET v0.1.0 / {{Esc(title)}}</div>
      <div class="topbar-actions">
        <a class="pill" href="{{rootPrefix}}playground.html">Playground</a>
        <a class="pill{{(!isId ? " active" : "")}}" href="{{enHref}}">English</a>
        <a class="pill{{(isId ? " active" : "")}}" href="{{idHref}}">Bahasa Indonesia</a>
      </div>
    </div>
    <article>{{bodyHtml}}</article>
    <nav class="pager" aria-label="Page navigation">{{prevCard}}{{nextCard}}</nav>
    {{ecoPromoHtml}}
  </main>
  <script>
    function copyCode(btn) {
      var code = btn.closest('.code-block').querySelector('code').innerText;
      if (navigator.clipboard && navigator.clipboard.writeText) {
        navigator.clipboard.writeText(code).then(function () {
          btn.textContent = 'Copied';
          setTimeout(function () { btn.textContent = 'Copy'; }, 1500);
        });
      }
    }
  </script>
</body>
</html>
""";
    }

    /// <summary>Returns the standalone interactive DjongNET Live Playground HTML page.</summary>
    private static string PlaygroundPage() => """
<!doctype html>
<html lang="en">
<head>
  <meta charset="utf-8" />
  <meta name="viewport" content="width=device-width, initial-scale=1" />
  <link rel="icon" type="image/svg+xml" href="./assets/favicon.svg" />
  <title>Live Playground - DjongNET</title>
  <meta name="description" content="Interactive zero-dependency DjongNET Live Playground for reactive signals and Zero-API RPC." />
  <link rel="canonical" href="https://sahabatservice.github.io/DjongNET/playground.html" />
  <link rel="alternate" hreflang="en" href="https://sahabatservice.github.io/DjongNET/playground.html" />
  <link rel="alternate" hreflang="x-default" href="https://sahabatservice.github.io/DjongNET/playground.html" />
  <meta property="og:type" content="website" />
  <meta property="og:title" content="Live Playground - DjongNET" />
  <meta property="og:description" content="Interactive zero-dependency DjongNET Live Playground for reactive signals and Zero-API RPC." />
  <meta property="og:url" content="https://sahabatservice.github.io/DjongNET/playground.html" />
  <meta property="og:site_name" content="DjongNET" />
  <meta name="twitter:card" content="summary" />
  <meta name="twitter:title" content="Live Playground - DjongNET" />
  <meta name="twitter:description" content="Interactive zero-dependency DjongNET Live Playground for reactive signals and Zero-API RPC." />
  <script type="application/ld+json">{"@context":"https://schema.org","@graph":[{"@type":"SoftwareApplication","name":"DjongNET","applicationCategory":"DeveloperApplication","operatingSystem":"Cross-platform (.NET 9+)","softwareVersion":"0.1.0","programmingLanguage":"C#","license":"https://opensource.org/licenses/MIT","url":"https://sahabatservice.github.io/DjongNET/","codeRepository":"https://github.com/sahabatservice/DjongNET","description":"Zero-dependency full-stack .NET 9 web framework with Zero-API RPC, reactive signals, SSE realtime, MCP server, and built-in security."},{"@type":"TechArticle","headline":"Live Playground - DjongNET","description":"Interactive zero-dependency DjongNET Live Playground for reactive signals and Zero-API RPC.","inLanguage":"en","url":"https://sahabatservice.github.io/DjongNET/playground.html","isPartOf":{"@type":"WebSite","name":"DjongNET Documentation","url":"https://sahabatservice.github.io/DjongNET/"}}]}</script>
  <style>
    :root { --bg: #0b1120; --surface: #0f172a; --surface-2: #111827; --border: #1e293b; --text: #e2e8f0; --muted: #94a3b8; --heading: #f8fafc; --accent: #38bdf8; --accent-soft: rgba(56, 189, 248, 0.14); --ok: #34d399; }
    * { box-sizing: border-box; }
    body { margin: 0; font-family: system-ui, -apple-system, Segoe UI, Roboto, sans-serif; background: var(--bg); color: var(--text); min-height: 100vh; line-height: 1.6; }
    header { display: flex; justify-content: space-between; align-items: center; gap: 16px; flex-wrap: wrap; padding: 16px 28px; background: var(--surface); border-bottom: 1px solid var(--border); }
    .brand { display: flex; align-items: center; gap: 12px; text-decoration: none; color: var(--heading); font-weight: 700; }
    .brand img { height: 28px; width: auto; }
    .nav { display: flex; gap: 8px; flex-wrap: wrap; }
    .pill { display: inline-flex; align-items: center; padding: 6px 12px; border-radius: 999px; font-size: 13px; font-weight: 500; text-decoration: none; color: var(--muted); border: 1px solid var(--border); background: var(--bg); }
    .pill:hover, .pill.active { color: var(--accent); border-color: rgba(56, 189, 248, 0.45); background: var(--accent-soft); }
    main { max-width: 1120px; margin: 0 auto; padding: 28px 24px 56px; }
    h1 { margin: 0 0 8px; font-size: 28px; color: var(--heading); }
    .lead { margin: 0 0 24px; color: var(--muted); font-size: 15px; }
    .grid { display: grid; grid-template-columns: repeat(auto-fit, minmax(340px, 1fr)); gap: 20px; }
    .card { background: var(--surface); border: 1px solid var(--border); border-radius: 12px; padding: 20px; }
    .card h2 { margin: 0 0 12px; font-size: 17px; color: var(--heading); }
    .row { display: flex; gap: 10px; align-items: center; flex-wrap: wrap; margin: 12px 0; }
    button { background: var(--accent-soft); color: var(--accent); border: 1px solid rgba(56, 189, 248, 0.4); border-radius: 8px; padding: 7px 14px; font-size: 13px; font-weight: 600; cursor: pointer; }
    button:hover { background: rgba(56, 189, 248, 0.24); }
    input, textarea, select { width: 100%; background: var(--surface-2); color: var(--text); border: 1px solid var(--border); border-radius: 8px; padding: 9px 12px; font-family: ui-monospace, SFMono-Regular, Menlo, Consolas, monospace; font-size: 13px; }
    textarea { min-height: 104px; resize: vertical; }
    .metric-box { display: grid; grid-template-columns: repeat(3, 1fr); gap: 10px; margin: 12px 0; }
    .metric { background: var(--surface-2); border: 1px solid var(--border); border-radius: 8px; padding: 10px 12px; }
    .metric span { display: block; font-size: 11px; color: var(--muted); text-transform: uppercase; letter-spacing: 0.06em; }
    .metric strong { font-size: 20px; color: var(--heading); }
    pre { margin: 12px 0 0; background: var(--surface-2); border: 1px solid var(--border); border-radius: 8px; padding: 12px; font-size: 12.5px; color: #7dd3fc; overflow-x: auto; min-height: 88px; }
    label { display: block; font-size: 12px; color: var(--muted); margin: 8px 0 4px; }
  </style>
</head>
<body>
  <header>
    <a class="brand" href="./index.html">
      <img src="./assets/djongnet-logo.svg" alt="DjongNET" />
      <span>Playground</span>
    </a>
    <nav class="nav">
      <a class="pill" href="./index.html">Docs (EN)</a>
      <a class="pill" href="./id/index.html">Docs (ID)</a>
      <a class="pill active" href="./playground.html">Playground</a>
    </nav>
  </header>
  <main>
    <h1>DjongNET Reactive Signals &amp; RPC Playground</h1>
    <p class="lead">Interactive zero-dependency sandbox matching <code>/__djong/client.js</code> (<code>signal</code>, <code>computed</code>, <code>effect</code>, and <code>call</code>).</p>
    <div class="grid">
      <section class="card">
        <h2>Reactive Signals Sandbox</h2>
        <div class="metric-box">
          <div class="metric"><span>count()</span><strong id="sig-count">0</strong></div>
          <div class="metric"><span>doubled()</span><strong id="sig-double">0</strong></div>
          <div class="metric"><span>squared()</span><strong id="sig-square">0</strong></div>
        </div>
        <div class="row">
          <button type="button" id="btn-dec">-1</button>
          <button type="button" id="btn-inc">+1</button>
          <button type="button" id="btn-add5">+5</button>
          <button type="button" id="btn-reset">Reset</button>
        </div>
        <label for="effect-log">Effect Subscription Log</label>
        <pre id="effect-log"></pre>
      </section>
      <section class="card">
        <h2>Zero-API RPC Tester</h2>
        <label for="rpc-action">Action Name</label>
        <input id="rpc-action" value="math.add" />
        <label for="rpc-payload">JSON Payload</label>
        <textarea id="rpc-payload">{"a": 19, "b": 23}</textarea>
        <div class="row">
          <button type="button" id="btn-rpc-sim">Run Local Mock RPC</button>
          <button type="button" id="btn-rpc-live">POST /__djong/rpc/</button>
        </div>
        <label for="rpc-out">Response</label>
        <pre id="rpc-out">// Click a button above to invoke an RPC action</pre>
      </section>
    </div>
  </main>
  <script>
    let _activeEffect = null;
    function signal(initialValue) {
      let _value = initialValue;
      const _subs = new Set();
      return {
        get value() { if (_activeEffect) _subs.add(_activeEffect); return _value; },
        set value(next) { if (Object.is(_value, next)) return; _value = next; for (const fn of Array.from(_subs)) fn(); },
        peek() { return _value; }
      };
    }
    function effect(fn) {
      const run = () => { const prev = _activeEffect; _activeEffect = run; try { fn(); } finally { _activeEffect = prev; } };
      run();
    }
    function computed(fn) {
      const out = signal(undefined);
      effect(() => { out.value = fn(); });
      return { get value() { return out.value; } };
    }
    async function call(action, input) {
      const res = await fetch('/__djong/rpc/' + encodeURIComponent(action), {
        method: 'POST',
        headers: { 'content-type': 'application/json' },
        body: JSON.stringify(input || {})
      });
      const json = await res.json();
      if (!res.ok || !json.ok) throw new Error(json.error || 'RPC failed');
      return json.data;
    }

    const count = signal(1);
    const doubled = computed(() => count.value * 2);
    const squared = computed(() => count.value * count.value);
    const logs = [];

    effect(() => {
      document.getElementById('sig-count').textContent = String(count.value);
      document.getElementById('sig-double').textContent = String(doubled.value);
      document.getElementById('sig-square').textContent = String(squared.value);
      logs.push('effect -> count=' + count.value + ', doubled=' + doubled.value + ', squared=' + squared.value);
      if (logs.length > 6) logs.shift();
      document.getElementById('effect-log').textContent = logs.join('\n');
    });

    document.getElementById('btn-dec').onclick = () => { count.value -= 1; };
    document.getElementById('btn-inc').onclick = () => { count.value += 1; };
    document.getElementById('btn-add5').onclick = () => { count.value += 5; };
    document.getElementById('btn-reset').onclick = () => { count.value = 0; };

    const mockActions = {
      'math.add': (p) => ({ sum: Number(p.a || 0) + Number(p.b || 0) }),
      'echo': (p) => ({ echoed: p })
    };

    document.getElementById('btn-rpc-sim').onclick = () => {
      const action = document.getElementById('rpc-action').value.trim();
      const out = document.getElementById('rpc-out');
      try {
        const input = JSON.parse(document.getElementById('rpc-payload').value || '{}');
        const fn = mockActions[action];
        const result = fn ? { ok: true, data: fn(input) } : { ok: false, error: 'Unknown mock action: ' + action };
        out.textContent = JSON.stringify(result, null, 2);
      } catch (err) {
        out.textContent = JSON.stringify({ ok: false, error: err.message }, null, 2);
      }
    };

    document.getElementById('btn-rpc-live').onclick = async () => {
      const action = document.getElementById('rpc-action').value.trim();
      const out = document.getElementById('rpc-out');
      try {
        const input = JSON.parse(document.getElementById('rpc-payload').value || '{}');
        const data = await call(action, input);
        out.textContent = JSON.stringify({ ok: true, data }, null, 2);
      } catch (err) {
        out.textContent = JSON.stringify({ ok: false, error: err.message }, null, 2);
      }
    };
  </script>
</body>
</html>
""";
}
