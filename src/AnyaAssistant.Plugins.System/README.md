# AnyaAssistant.Plugins.System

System plugin tools implementing the current `ITool` contract.

## Tools

- `system.open_app` — opens only aliases explicitly configured by the host. It accepts no command-line arguments and does not execute shell commands. Configure absolute executable paths in the host allowlist.
- `system.get_system_info` — returns basic OS, architecture, runtime, and processor-count information.
- `system.get_datetime` — returns local time, UTC time, and the local time-zone identifier.
- `system.list_processes` — returns a bounded list of process IDs and names only; it does not expose command lines or terminate processes.
- `system.get_environment` — returns values from a fixed allowlist of non-secret environment variables. Arbitrary variable names are not accepted.

## Safety notes

`system.open_app` requires an allowlist supplied by the host. Do not populate it from model output or user-provided arbitrary paths. Keep the list limited to applications the user is permitted to open.

Process information is intentionally limited to process names and IDs. Environment access is intentionally restricted to a small fixed allowlist. No tool runs arbitrary shell commands, reads arbitrary files, terminates processes, or exposes credentials.

## Registration

Register the tool instances with the application tool registry. Construct `OpenAppTool` with an application alias dictionary configured by the host and register the remaining tools normally.

## Tests

`SystemToolsTests` covers basic information, date/time, process limit validation, application allowlisting, and environment-variable restrictions.
