# Changelog

All notable changes to DjongNET are documented in this file.

The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## [0.1.0] - 2026-12-18

### Added

- Core zero-NuGet-dependency .NET 9 runtime (`DjongApp`, `DjongContext`, `DjongSchema`, `DjongAuth`).
- Segment router with `:param` and `*` wildcard matching, onion middleware pipeline, and built-in `/__djong/health` endpoint.
- Zero-API RPC (`/__djong/rpc/<action>`) with fluent schema validation and built-in MCP server (`/__djong/mcp` and `/__djong/llms.txt`).
- Kestrel-free `HttpListener` server (`app.Listen`) with automatic port fallback.
- Static file serving (`app.Static`) with MIME detection and canonical path-traversal protection.
- Lazy-initialized batteries on `DjongApp`: `Db` (`IDjongDb` / `DjongDB`), `Cache` (`DjongCache`), `Jobs` (`DjongJobs` with priority, retry, and DLQ), `I18n` (`DjongI18n`), `Events` (`DjongEvents` with `*` and `**` wildcards), and `Rbac` (`DjongRbac` + `Guarded`).
- Security and longevity suite: `UseDefaults()` plugin bundle (`djong:security`, `djong:rate-limit`, `djong:cors`, `djong:logger`), double-submit CSRF protection, fixed-window rate limiting, RFC 6238 TOTP (`DjongTotp`), CSV formula-injection neutralization (`DjongApp.ToCsv`), NDJSON export/parse (`DjongNdjson`), and `.env` loader (`DjongEnv`).
- Full CLI (`djongnet-cli`) with `create`, `dev`, `start`, `test`, `build:docs`, `make:route`, `make:model`, `make:controller`, `make:middleware`, `make:plugin`, `make:module`, `make:view`, `make:test`, `secret`, `doctor`, and `info`.
- Complete 10-chapter bilingual documentation (English and Bahasa Indonesia), static docs generator for GitHub Pages, examples, and zero-dependency test suite.
