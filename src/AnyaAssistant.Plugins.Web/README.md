# AnyaAssistant.Plugins.Web

Initial web tools:

- `web.search` searches through a configured SearXNG-compatible JSON endpoint.
- `web.fetch` retrieves public HTTPS text pages (1 MiB maximum).

Both tools use `RiskLevel.Moderate` and send requests automatically. Queries and addresses can leave the device. Network requests cannot be undone.

## Registration

Create a `SearXngSearchProvider`, then register `WebSearchTool` and `WebFetchTool` in `ToolRegistry`. Use `new WebFetchTool()` or `SafeHttpClientFactory.CreateForFetch()`: it builds a client without automatic redirects and without a proxy, with a short timeout, and checks the IP address at connection time (protects against DNS rebinding). If a custom `HttpClient` still follows a redirect, `WebFetchTool` detects it and rejects the response.

The SearXNG endpoint is trusted deployment configuration. The model cannot change it. It is validated at construction: absolute HTTP(S) URI, no credentials, no query or fragment; plain HTTP only for localhost unless `allowInsecureHttp` is set. The fetch tool accepts only HTTPS on port 443, rejects local/internal hostnames and private/reserved IP addresses, refuses redirects, and limits response size. Network egress controls should also block private and link-local destinations; application-level DNS checks are defense in depth, not a substitute for network isolation.

## Tests

Run:

```powershell
dotnet test .\tests\AnyaAssistant.Plugins.Tests\AnyaAssistant.Plugins.Tests.csproj
dotnet test .\AnyaAssistant.slnx
dotnet build .\AnyaAssistant.slnx -c Release
```
