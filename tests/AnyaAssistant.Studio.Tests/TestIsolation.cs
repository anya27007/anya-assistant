using System.Collections;
using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Abstractions.Models;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace AnyaAssistant.Studio.Tests;

/// <summary>Изолирует Studio-тесты от переменных окружения и каталога данных машины.</summary>
public sealed class TestIsolation
{
    public static void ClearAnyaEnvironment()
    {
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && key.StartsWith("ANYA_", StringComparison.OrdinalIgnoreCase))
                Environment.SetEnvironmentVariable(key, null);
        }
    }
}

/// <summary>Пустой каталог приложений: Studio-тесты не сканируют диск машины.</summary>
internal sealed class EmptyCatalog : IApplicationCatalog
{
    public IReadOnlyList<InstalledApplication> Find(string query, int maxResults) => [];
}
