# AnyaAssistant.Plugins.System

System plugin tools implementing the current `ITool` contract.

## Tools

- `system.open_app` — opens an installed application by name. The application is found through `IApplicationCatalog` (Program Files, ProgramData, Start Menu, registry). It accepts no command-line arguments, does not execute shell commands, and only launches `.exe` or `.lnk` targets from the catalog. Risk level is `Dangerous`, so the user is always asked first; the prompt shows the application name and path.
- `system.get_system_info` — returns basic OS, architecture, runtime, and processor-count information.
- `system.get_datetime` — returns local time, UTC time, and the local time-zone identifier.
- `system.list_processes` — returns a bounded list of process IDs and names only; it does not expose command lines or terminate processes.
- `system.get_environment` — returns values from a fixed allowlist of non-secret environment variables. Arbitrary variable names are not accepted.

## Safety notes

`system.open_app` takes only a name from the model. The path always comes from the catalog, never from model output. If several applications match, the tool refuses and lists the candidates. To add or override an application, use `StaticApplicationSource` (highest priority); do not populate it from model output.

Process information is intentionally limited to process names and IDs. Environment access is intentionally restricted to a small fixed allowlist. No tool runs arbitrary shell commands, reads arbitrary files, terminates processes, or exposes credentials.

## Registration

Register the tool instances with the application tool registry. Construct `OpenAppTool` with an `IApplicationCatalog`, for example `ApplicationCatalog.CreateForWindows()` from `AnyaAssistant.Platform`, and register the remaining tools normally.

## Tests

`SystemToolsTests` covers basic information, date/time, process limit validation, catalog lookup, ambiguous names, launch-target checks, and environment-variable restrictions. `ApplicationCatalogTests` covers ranking, aliases, caching, and the folder and Start Menu sources.
