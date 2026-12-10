Anya Assistant - Agent component

This archive contains the Agent source files and Agent tests only.
It is intended to be extracted into the root of the existing Anya repository.
It does not contain the full repository or replace existing project files.

Target branch: feature/Application/Agent

After extraction, from C:\Projects\Anya run:
  dotnet test .\tests\AnyaAssistant.Application.Tests\AnyaAssistant.Application.Tests.csproj
  dotnet test .\AnyaAssistant.slnx
  dotnet build .\AnyaAssistant.slnx

If compilation reports namespace or contract mismatches, stop and inspect the errors
before committing. No main-branch merge is included.
