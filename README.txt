AnyaAssistant.Plugins.Code — first implementation

Included tools:
- code.list_files: list workspace files and directories.
- code.read_file: read UTF-8 text files (1 MiB limit).
- code.search_files: search supported text files (100 result limit).
- code.write_file: create/update UTF-8 files (1,000,000 character limit).
  Existing files are not overwritten unless overwrite=true is explicitly supplied.

Security model:
- Every tool is scoped to a configured workspace root.
- Absolute paths and paths escaping the workspace are rejected.
- Existing symbolic links/reparse points in a target path are rejected.
- .git, bin and obj are skipped during listing/search.
- WriteFileTool is Dangerous risk (confirmation required) and should require user confirmation through Permissions.

Integration:
The tools do not create the workspace folder. Create and validate it first with
AnyaAssistant.Application.Workspaces.WorkspaceManager (OpenOrCreate / OpenExisting).
Construct each tool with the intended project workspace root, then register it in ToolRegistry.
Do not use the process current directory as an implicit workspace root; pass an explicit path.

Tests:
CodeToolsTests.cs is added to the existing AnyaAssistant.Plugins.Tests project.
The test project file includes MSTest packages and project references.
Run:
dotnet test .\tests\AnyaAssistant.Plugins.Tests\AnyaAssistant.Plugins.Tests.csproj
Then:
dotnet test .\AnyaAssistant.slnx
dotnet build .\AnyaAssistant.slnx
