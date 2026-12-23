// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using AnyaAssistant.Application.Plugins;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Runtime;

public sealed record ToolInfo(string Name, string Description, string ParametersJsonSchema, string Risk, bool Enabled);
public sealed record PluginInfo(string Id, string Name, string Version, bool Enabled, bool? Trusted, ToolInfo[] Tools);
public sealed record ToolSettings(PluginInfo[] Plugins, PluginLoadFailure[] Failures,
    bool ProviderLocked, bool EndpointLocked, bool? ForcedAllowInsecureHttp);

/// <summary>Пользовательские выключатели не меняют манифесты, доверие к DLL или правила подтверждения.</summary>
internal sealed class ToolSettingsStore(string directory, PluginLoader loader, SearchRuntime search)
{
    private sealed record Preferences(Dictionary<string, string[]> DisabledPlugins, string[] DisabledTools);

    private readonly string _file = Path.Combine(directory, "tools.json");
    private Preferences _current = new(new(StringComparer.OrdinalIgnoreCase), []);
    private readonly object _sync = new();
    private PluginLoadFailure? _readFailure;

    public PluginLoadReport LoadInto(ToolRegistry registry)
    {
        try
        {
            if (File.Exists(_file))
            {
                var saved = JsonSerializer.Deserialize<Preferences>(File.ReadAllText(_file), JsonSerializerOptions.Web);
                if (saved?.DisabledPlugins == null || saved.DisabledTools == null ||
                    saved.DisabledPlugins.Any(pair => pair.Value == null))
                    throw new JsonException();
                _current = new(new(saved.DisabledPlugins, StringComparer.OrdinalIgnoreCase), saved.DisabledTools);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {
            // Повреждение настроек не должно возвращать ранее отключённые возможности.
            _readFailure = new(_file, "Не удалось прочитать tools.json. Загрузка плагинов остановлена.");
            return new PluginLoadReport([], [_readFailure]);
        }

        Apply(registry);
        return loader.LoadInto(registry);
    }

    public ToolSettings Get()
    {
        lock (_sync)
        {
            var report = loader.Report;
            var plugins = report.Plugins.Select(p => new PluginInfo(p.Manifest.Id, p.Manifest.Name,
                p.Manifest.Version, !_current.DisabledPlugins.ContainsKey(p.Manifest.Id), p.Trusted,
                p.Tools.Select(t => new ToolInfo(t.Name, t.Description, t.ParametersJsonSchema, t.RiskLevel.ToString(),
                    !_current.DisabledTools.Contains(t.Name, StringComparer.Ordinal))).ToArray()));
            var deferred = loader.DeferredPlugins.Select(m => new PluginInfo(m.Id, m.Name, m.Version, false, null, []));
            return new ToolSettings(plugins.Concat(deferred).OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToArray(),
                _readFailure != null ? [_readFailure] : report.Failures.ToArray(),
                search.ProviderLocked, search.EndpointLocked, search.ForcedAllowInsecureHttp);
        }
    }

    public void SetEnabled(ToolRegistry registry, string mode, string target, string name, bool enabled)
    {
        lock (_sync)
        {
            var plugins = new Dictionary<string, string[]>(_current.DisabledPlugins, StringComparer.OrdinalIgnoreCase);
            var tools = _current.DisabledTools.ToHashSet(StringComparer.Ordinal);
            var report = loader.Report;
            if (target == "plugin")
            {
                var plugin = report.Plugins.FirstOrDefault(p => p.Manifest.Id.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (plugin == null && !loader.DeferredPlugins.Any(p => p.Id.Equals(name, StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidOperationException("Плагин не найден.");
                if (enabled)
                {
                    loader.LoadDeferred(name, registry);
                    plugins.Remove(name);
                }
                else if (plugin != null)
                {
                    if (mode.Equals("plugin." + name, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Сначала выберите другой режим ассистента.");
                    plugins[name] = plugin.Tools.Select(t => t.Name).ToArray();
                }
            }
            else if (target == "tool")
            {
                var plugin = report.Plugins.FirstOrDefault(p => p.Tools.Any(t => t.Name == name));
                if (plugin == null || plugins.ContainsKey(plugin.Manifest.Id))
                    throw new InvalidOperationException("Инструмент не найден или его плагин отключён.");
                if (enabled) tools.Remove(name);
                else tools.Add(name);
            }
            else throw new ArgumentException("Укажите инструмент или плагин.", nameof(target));

            var next = new Preferences(plugins, tools.Order(StringComparer.Ordinal).ToArray());
            string temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, JsonSerializer.Serialize(next, JsonSerializerOptions.Web));
                File.Move(temp, _file, overwrite: true);
                _current = next;
            }
            finally
            {
                // Если запись не удалась, даже заново загруженные инструменты останутся выключенными.
                Apply(registry);
                File.Delete(temp);
            }
        }
    }

    private void Apply(ToolRegistry registry)
    {
        loader.DisabledPlugins = _current.DisabledPlugins;
        var excluded = loader.Report.Plugins.Where(p => _current.DisabledPlugins.ContainsKey(p.Manifest.Id))
            .SelectMany(p => p.Tools).Select(t => t.Name);
        registry.SetDisabled(_current.DisabledTools.Concat(_current.DisabledPlugins.Values.SelectMany(names => names))
            .Concat(excluded));
    }
}
