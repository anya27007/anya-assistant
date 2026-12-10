# AnyaAssistant.Plugins.Web

Initial web tools:

- `web.search` searches through a configured SearXNG-compatible JSON endpoint.
- `web.fetch` retrieves public HTTPS text pages (1 MiB maximum).

Both tools use `RiskLevel.Medium`, so the Agent permission flow should request confirmation before execution.

## Registration

Create a configured `HttpClient`, a `SearXngSearchProvider`, then register `WebSearchTool` and `WebFetchTool` in `ToolRegistry`.

The SearXNG endpoint is deployment configuration. The fetch tool accepts only HTTPS on port 443, rejects local/internal hostnames and private/reserved IP addresses, refuses redirects, and limits response size. Configure the fetch `HttpClient` with automatic redirects disabled and a short timeout. Network egress controls should also block private and link-local destinations; application-level DNS checks are defense in depth, not a substitute for network isolation.

## Tests

Run:

```powershell
dotnet test .\tests\AnyaAssistant.Plugins.Tests\AnyaAssistant.Plugins.Tests.csproj
dotnet test .\AnyaAssistant.slnx
dotnet build .\AnyaAssistant.slnx -c Release
```
