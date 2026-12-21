# Security Policy

## Supported Versions

| Version | Supported |
| --- | --- |
| 0.1.x | Yes |

## Security Architecture

DjongNET ships with defense-in-depth defaults built purely on the .NET 9 BCL (`System.Security.Cryptography`):

- **Zero third-party supply chain**: 0 NuGet dependencies eliminates transitive package compromise.
- **Passwords & Tokens**: PBKDF2-SHA256 (100,000 iterations) and HMAC-SHA256 tokens verified with `CryptographicOperations.FixedTimeEquals`.
- **Two-Factor Auth**: RFC 6238 TOTP with constant-time code comparison.
- **HTTP Hardening**: Automatic `X-Content-Type-Options`, `X-Frame-Options`, `Referrer-Policy`, plus `UseDefaults()` for HSTS, `Permissions-Policy`, `Cross-Origin-Opener-Policy`, rate limiting, CORS, and optional double-submit CSRF protection.
- **Static Files**: Canonical path verification rejects `..`, encoded traversal, backslashes, and NUL bytes with HTTP 403.
- **Exports**: CSV formula-injection neutralization prefixes dangerous leading characters (`=`, `+`, `-`, `@`, `\t`, `\r`).

## Reporting a Vulnerability

Do not open a public GitHub issue for security vulnerabilities. Instead, report privately via GitHub Security Advisories or contact the maintainers directly with:

1. A description of the vulnerability and its impact.
2. Minimal reproduction steps or a failing test case.
3. Any suggested mitigation.

We aim to acknowledge reports within 48 hours and release a fix as quickly as possible.
