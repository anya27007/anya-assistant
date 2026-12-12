# AnyaAssistant Brains package

This package is intended to be copied into the existing repository while the
`feature/Brains` branch is checked out.

## Included

- Shared brain contracts and request/response models.
- `CommandOnlyBrain` for a small allow-list of deterministic commands.
- `LocalOllamaBrain` for Ollama's local `/api/chat` endpoint.
- `CloudOpenAiCompatibleBrain` for an OpenAI-compatible chat-completions endpoint.
- A separate MSTest project for Brain tests.

## Important architecture boundary

A Brain only returns text and proposed tool calls. It does not execute programs,
send messages, or perform operating-system actions. A separate application
orchestrator must validate every proposed tool call against the tool registry
and permission service before execution.

The tool name used by the initial command-only implementation is
`OpenApplication`. The eventual system tool must expose the same name or the
orchestrator must map it explicitly.

## Apply to the repository

1. Check out `feature/Brains`.
2. Extract this archive into the repository root, preserving folders and allowing
   the four existing Abstractions files to be replaced by the updated versions.
3. Add the test project to the solution:

   ```powershell
   dotnet sln .\AnyaAssistant.slnx add .\tests\AnyaAssistant.Brains.Tests\AnyaAssistant.Brains.Tests.csproj
   ```

4. Restore and run tests:

   ```powershell
   dotnet restore .\AnyaAssistant.slnx
   dotnet test .\tests\AnyaAssistant.Brains.Tests\AnyaAssistant.Brains.Tests.csproj
   dotnet build .\AnyaAssistant.slnx
   ```

5. Inspect changes before committing:

   ```powershell
   git status
   git diff
   ```

6. Commit and push only while still on `feature/Brains`.

## Local Ollama setup

The local adapter expects Ollama to be listening at `http://localhost:11434/`
by default. It sends requests to `/api/chat`. Pass the exact installed model
tag to the `LocalOllamaBrain` constructor.

Example:

```csharp
using var httpClient = new HttpClient();

var brain = new LocalOllamaBrain(
    httpClient,
    model: "your-installed-model-tag");
```

## Cloud setup

The cloud adapter requires the full chat-completions endpoint URI, model name,
and API key supplied at runtime. Do not hard-code API keys or commit them to Git.

```csharp
using var httpClient = new HttpClient();

var brain = new CloudOpenAiCompatibleBrain(
    httpClient,
    new Uri("https://your-provider.example/v1/chat/completions"),
    model: "your-model-name",
    apiKey: Environment.GetEnvironmentVariable("ANYA_CLOUD_API_KEY")
        ?? throw new InvalidOperationException("ANYA_CLOUD_API_KEY is not set."));
```

Provider compatibility varies. The endpoint must accept the standard
`/chat/completions` request shape and return `choices[0].message.content`.
