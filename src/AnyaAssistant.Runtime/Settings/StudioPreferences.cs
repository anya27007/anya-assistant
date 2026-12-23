// SPDX-License-Identifier: GPL-3.0-or-later

using AnyaAssistant.Application.Chat;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Workspaces;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AnyaAssistant.Runtime;

public sealed partial class StudioSession
{
    private readonly PreferenceStore _preferences;
    private readonly IConfiguration _configuration;

    private ModelOptions Models => new(
        _configuration["Brain:Local:Model"] ?? "",
        _configuration["Brain:Local:Endpoint"] ?? "http://localhost:11434/",
        _configuration["Brain:Fallback"]?.ToLowerInvariant() ?? "",
        _configuration["Brain:Cloud:Title"] ?? "",
        _configuration["Brain:Cloud:Referer"] ?? "");

    private StorageOptions ActiveStorage => new(Workspace,
        _services.GetRequiredService<PluginLoader>().PluginsDirectory,
        !bool.TryParse(_configuration["Plugins:Enabled"], out var enabled) || enabled,
        _configuration["Plugins:Trusted"] ?? "");

    public object Preferences => new
    {
        models = Models,
        storage = _pendingStorage ?? ActiveStorage,
        restartRequired = _pendingStorage != null && _pendingStorage != ActiveStorage,
        behavior = (_preferences.Value.Behavior ?? new BehaviorOptions(false, false, true, true))
            with { SaveHistory = _session.SaveHistory },
        dataDirectory = DataDirectory
    };

    private StorageOptions? _pendingStorage;

    public void SaveProfile(string name, string preferences) =>
        _session.Update(User with { Name = name.Trim(), Preferences = preferences.Trim() });

    private static void CheckOverride(string key, string? value)
    {
        var variable = "ANYA_" + key.Replace(":", "__", StringComparison.Ordinal);
        var forced = Environment.GetEnvironmentVariable(variable);
        if (forced != null && !string.Equals(forced.Trim(), value, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Значение задано переменной окружения {variable}. Измените её или снимите ограничение.");
    }

    private void RememberMode()
    {
        _preferences.Save(_preferences.Value with { Mode = Mode });
        StartupWarning = null;
    }

    public void SaveBehavior(BehaviorOptions options)
    {
        if (Environment.GetEnvironmentVariable("ANYA_SAVE_HISTORY") != null && options.SaveHistory != _session.SaveHistory)
            throw new InvalidOperationException("Сохранение истории задано через ANYA_SAVE_HISTORY.");
        _preferences.Save(_preferences.Value with { Behavior = options });
        if (options.SaveHistory != _session.SaveHistory)
            _services.GetRequiredService<FileChatSessionStorage>().ForgetMemory();
        _session.SaveHistory = options.SaveHistory;
    }

    public void SaveStorage(StorageOptions options)
    {
        if (!Path.IsPathFullyQualified(options.Workspace) || !Path.IsPathFullyQualified(options.PluginsDirectory))
            throw new ArgumentException("Укажите полные пути к папкам.");
        var manager = new WorkspaceManager();
        var storage = options with
        {
            Workspace = manager.OpenExisting(options.Workspace),
            PluginsDirectory = Path.GetFullPath(options.PluginsDirectory)
        };
        if (storage.PluginsDirectory != ActiveStorage.PluginsDirectory && !Directory.Exists(storage.PluginsDirectory))
            throw new DirectoryNotFoundException("Папка с плагинами не найдена.");
        if (storage.Trusted.Any(char.IsControl)) throw new ArgumentException("Проверьте список доверенных плагинов.");
        foreach (var pair in storage.Configuration()) CheckOverride(pair.Key, pair.Value);
        _preferences.Save(_preferences.Value with { Storage = storage });
        _pendingStorage = storage;
    }

    public void SaveModels(string mode, ModelOptions options)
    {
        var normalized = BrainModes.Normalize(mode);
        if (options.Fallback is not ("" or "local" or "cloud"))
            throw new ArgumentException("Выберите резервную модель.");
        if (options.LocalModel.Any(char.IsControl) || options.Title.Any(char.IsControl))
            throw new ArgumentException("Проверьте название модели и приложения.");
        if (!ValidServer(options.LocalEndpoint) ||
            options.Referer.Length > 0 && !ValidServer(options.Referer))
            throw new ArgumentException("Укажите адрес HTTP или HTTPS без логина, пароля и параметров запроса.");
        if ((normalized == BrainModes.Local || options.Fallback == "local") && string.IsNullOrWhiteSpace(options.LocalModel))
            throw new ArgumentException("Укажите название модели Ollama.");
        var next = options with { LocalEndpoint = options.LocalEndpoint.TrimEnd('/') + "/" };
        var changes = next.Configuration();
        foreach (var pair in changes) CheckOverride(pair.Key, pair.Value);
        CheckOverride("Brain:Provider", normalized);
        var previous = Models;
        foreach (var pair in changes) _configuration[pair.Key] = pair.Value;
        try
        {
            var result = _session.ConfigureMode(normalized, out var applied);
            if (!applied) throw new InvalidOperationException(result.Text);
            _preferences.Save(_preferences.Value with { Mode = Mode, Models = next });
            StartupWarning = null;
        }
        catch
        {
            foreach (var pair in previous.Configuration()) _configuration[pair.Key] = pair.Value;
            throw;
        }
    }

    private static bool ValidServer(string text) => Uri.TryCreate(text, UriKind.Absolute, out var uri)
        && uri.Scheme is "http" or "https" && uri.UserInfo.Length == 0
        && uri.Query.Length == 0 && uri.Fragment.Length == 0 && !text.Any(char.IsControl);

    public string ClearCloudKey()
    {
        var cloud = _cloud.Load();
        _cloud.ClearKey(cloud.Provider, cloud.Endpoint);
        // Старый клиент мог остаться также в резервном режиме CommandOnly.
        if (Models.Fallback == "cloud") _configuration["Brain:Fallback"] = "";
        if (Mode == BrainModes.Cloud || Mode == BrainModes.CommandOnly)
            _session.ConfigureMode(BrainModes.CommandOnly);
        _preferences.Save(_preferences.Value with { Mode = Mode, Models = Models });
        return _cloud.Load().HasKey
            ? "Сохранённый ключ удалён. Доступен ключ из переменной окружения."
            : "Ключ API удалён.";
    }
}
