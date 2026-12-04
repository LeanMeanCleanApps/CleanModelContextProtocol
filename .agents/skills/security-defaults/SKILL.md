---
name: security-defaults
description: What this MCP server does to be safe by default - the security response headers, the Origin check on /mcp, and where the other protections live. Use when adding a response header, letting a browser client in with Mcp:AllowedOrigins, changing security middleware, or asked whether the app is safe to deploy.
metadata:
  scope: presentation
---

# Security defaults (MCP server)

## The rule

The app ships safe by default, and each protection lives in one place in `src/Presentation/Security/`, switched on in the Security region of `WebApplicationExtensions.ConfigureApplication`. Keep that shape: a new protection gets its own small class there and a line in that region, never a check scattered across endpoints.

| Protection | Where | Default |
| --- | --- | --- |
| Security response headers | `SecurityHeaders` | Always on |
| `Origin` check on `/mcp` | `OriginCheck` | No `Origin` or localhost only, plus `Mcp:AllowedOrigins` |
| HSTS and HTTPS redirection | Security region | HSTS outside local runs |
| Compose ports on `127.0.0.1` | `docker-compose.yml` (`docker-and-compose`) | Always |

## Security headers

`UseSecurityHeaders` adds three headers to every response, errors and health checks included:

| Header | Value | Why |
| --- | --- | --- |
| `X-Content-Type-Options` | `nosniff` | Browsers use the declared content type instead of guessing |
| `X-Frame-Options` | `DENY` | No other site can show the app in a frame |
| `Referrer-Policy` | `no-referrer` | Links out of the app don't leak its URLs |

There's no `Content-Security-Policy` on purpose. The headers are set in `Response.OnStarting`, because the exception handler clears headers set before it runs.

## Origin check

The MCP spec says a Streamable HTTP server must check the `Origin` header, so a web page can't reach a server on the developer's machine by DNS rebinding. `UseOriginCheck` guards `/mcp` and nothing else:

- No `Origin` header: allowed. Desktop clients and server-side clients don't send one.
- `http` or `https` on `localhost`, `127.0.0.1` or `[::1]`, any port: allowed. That covers the MCP Inspector and the chat demo.
- An origin listed in `Mcp:AllowedOrigins`, matched exactly: allowed.
- Anything else, including `null`: 403 before authentication runs.

To let a browser-based client on another host in, add its origin to `Mcp:AllowedOrigins` in settings. Don't widen `IsAllowed` itself, and don't set `AllowedHosts` to work around it. Unit tests for `IsAllowed` live in `tests/Presentation.Tests.Unit/Security/`, and `tests/Presentation.Tests.Integration/Security/OriginCheckTests.cs` sends real requests.

## Steps

1. Add a header in `SecurityHeaders`, not in an endpoint or a filter, so every response gets it.
2. Add it to the theory in `tests/Presentation.Tests.Integration/Security/SecurityHeadersTests.cs`, which checks a healthy response and a 404.
3. Check it by hand: `curl -sI http://localhost:7320/health/live`.

## Check

- [ ] The header is set in `SecurityHeaders` and tested for a success and an error response.
- [ ] No `Content-Security-Policy` unless the browser tools have been checked with it.
