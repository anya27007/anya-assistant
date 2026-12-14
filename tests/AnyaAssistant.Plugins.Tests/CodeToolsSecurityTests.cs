using System.Text.Json;
using AnyaAssistant.Plugins.Code.Tools;
using Xunit;

namespace AnyaAssistant.Plugins.Tests;

public sealed class CodeToolsSecurityTests : IDisposable
{
    private string _workspace = null!;

    public CodeToolsSecurityTests()
    {
        _workspace = Path.Combine(Path.GetTempPath(), "AnyaCodeSecurityTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_workspace);
    }

    public void Dispose()
    {
        if (Directory.Exists(_workspace))
            Directory.Delete(_workspace, recursive: true);
    }

    private static string Args(object value) => JsonSerializer.Serialize(value);

    private string CreateFile(string relative, string content = "secret")
    {
        var path = Path.Combine(_workspace, relative.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
        return path;
    }

    [Fact]
    public async Task ReadFile_DeniesSecretFilesAndDirectories_CaseInsensitive()
    {
        var tool = new ReadFileTool(_workspace);
        string[] secrets =
        [
            ".env",
            ".ENV.local",
            "cert.PEM",
            "private.Key",
            "store.pfx",
            "bundle.p12",
            "vault.kdbx",
            "store.jks",
            "id_rsa",
            "id_rsa.pub",
            "ID_DSA",
            "id_ecdsa",
            "id_ed25519",
            "credentials.json",
            "CREDENTIALS",
            "secrets.yaml",
            "secrets.txt",
            ".git-credentials",
            ".npmrc",
            ".pypirc",
            ".ssh/config",
            "project/.aws/credentials",
            "home/.gnupg/keyring",
            ".azure/accessTokens.json",
            "profile/.config/gcloud/application_default_credentials.json",
            "sub/.config/GCLOUD/readme.txt",
            "credentials-notes/readme.txt"
        ];

        foreach (var relative in secrets)
        {
            CreateFile(relative);
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
                () => tool.ExecuteAsync(Args(new { path = relative })));
        }
    }

    [Fact]
    public async Task WriteFile_DeniesSecrets_AndDoesNotCreateThem()
    {
        var tool = new WriteFileTool(_workspace);

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync(Args(new { path = ".env", content = "TOKEN=1" })));

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync(Args(new { path = ".ssh/id_rsa", content = "key" })));

        Assert.False(File.Exists(Path.Combine(_workspace, ".env")));
        Assert.False(File.Exists(Path.Combine(_workspace, ".ssh", "id_rsa")));
    }

    [Fact]
    public async Task EditFile_DeniesSecrets()
    {
        CreateFile(".env", "TOKEN=1");
        var tool = new EditFileTool(_workspace);

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync(Args(new { path = ".env", oldText = "1", newText = "2" })));

        Assert.Equal("TOKEN=1", await File.ReadAllTextAsync(Path.Combine(_workspace, ".env")));
    }

    [Fact]
    public async Task ListFiles_SkipsSecretsAndSensitiveDirectories()
    {
        CreateFile("visible.txt", "ok");
        CreateFile(".env", "secret");
        CreateFile("secrets.txt", "secret");
        CreateFile("nested/.ssh/config", "secret");
        CreateFile("nested/.aws/credentials", "secret");
        CreateFile("nested/.config/gcloud/state.json", "secret");
        CreateFile("nested/credentials.json", "secret");
        var tool = new ListFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"path":"","recursive":true}""");

        Assert.Contains("visible.txt", result);
        Assert.False(result.Contains(".env", StringComparison.Ordinal));
        Assert.False(result.Contains("secrets.txt", StringComparison.Ordinal));
        Assert.False(result.Contains(".ssh", StringComparison.Ordinal));
        Assert.False(result.Contains(".aws", StringComparison.Ordinal));
        Assert.False(result.Contains("gcloud", StringComparison.Ordinal));
        Assert.False(result.Contains("credentials", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ListFiles_RejectsSensitiveDirectoryAsRoot()
    {
        CreateFile(".ssh/config", "secret");
        var tool = new ListFilesTool(_workspace);

        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(
            () => tool.ExecuteAsync("""{"path":".ssh"}"""));
    }

    [Fact]
    public async Task SearchFiles_SkipsSecrets()
    {
        CreateFile("visible.cs", "Needle");
        CreateFile(".env", "Needle");
        CreateFile(".ssh/config", "Needle");
        var tool = new SearchFilesTool(_workspace);

        var result = await tool.ExecuteAsync("""{"query":"Needle"}""");

        Assert.Contains("visible.cs", result);
        Assert.False(result.Contains(".env", StringComparison.Ordinal));
        Assert.False(result.Contains("config", StringComparison.Ordinal));
    }
}
