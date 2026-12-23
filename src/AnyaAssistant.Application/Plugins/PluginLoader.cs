using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

using AnyaAssistant.Abstractions.Interfaces;
using AnyaAssistant.Application.Tools;

namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Загружает внешние плагины из каталога <c>plugins/&lt;id&gt;/plugin.json</c>.
/// Каждый плагин получает собственный <c>AssemblyLoadContext</c>; ошибка
/// одного плагина не мешает загрузке остальных.
/// </summary>
public sealed class PluginLoader : IDisposable
{
    private const string ManifestFileName = "plugin.json";
    private const string LockFileName = "plugins.lock";
    private const int MaxManifestSizeBytes = 64 * 1024;

    private static readonly JsonSerializerOptions SerializerOptions = new ()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    private static readonly JsonSerializerOptions LockSerializerOptions = new ()
    {
        WriteIndented = true
    };

    private readonly string _pluginsDirectory;
    private readonly string _lockFilePath;
    private readonly bool _enabled;
    private readonly HashSet<string> _trustedIds;
    private readonly List<PluginLoadContext> _contexts = new ();
    private readonly List<LoadedPlugin> _plugins = new ();
    private readonly List<PluginLoadFailure> _failures = new ();
    private readonly object _activation = new();
    private readonly Dictionary<string, (PluginManifest Manifest, string Directory, bool Bundled)> _deferred =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _loadedIds = new (StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _newLockEntries =
        new (StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

    public string? BundledDirectory { get; init; }
    public PluginContext? Context { get; init; }
    private (string Id, ISearchProviderFactory Factory)? _searchFactory;
    public IReadOnlyDictionary<string, string[]> DisabledPlugins { get; set; } =
        new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
    public ISearchProviderFactory? SearchFactory
    {
        get
        {
            lock (_activation)
                return _searchFactory is { } entry && !DisabledPlugins.ContainsKey(entry.Id) ? entry.Factory : null;
        }
    }

    public IReadOnlyList<PluginManifest> DeferredPlugins
    {
        get
        {
            lock (_activation) return _deferred.Values.Select(entry => entry.Manifest).ToArray();
        }
    }

    private readonly Dictionary<string, IAnyaPlugin> _providers = new(StringComparer.OrdinalIgnoreCase);

    public IEnumerable<string> ProviderNames<T>() where T : IAnyaPlugin
    {
        lock (_activation)
            return _providers.Where(pair => pair.Value is T && !DisabledPlugins.ContainsKey(pair.Key["plugin.".Length..]))
                .Select(pair => pair.Key).ToArray();
    }

    public T ResolveProvider<T>(string name) where T : IAnyaPlugin
    {
        lock (_activation)
            return _providers.TryGetValue(name, out IAnyaPlugin? plugin) && plugin is T provider
                && !DisabledPlugins.ContainsKey(name["plugin.".Length..])
                ? provider
                : throw new InvalidOperationException($"Провайдер {name} недоступен или не входит в Plugins:Trusted.");
    }

    public PluginLoader (
        string pluginsDirectory,
        bool enabled = true,
        IEnumerable<string>? trustedPlugins = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace (pluginsDirectory);

        _pluginsDirectory = Path.GetFullPath (pluginsDirectory);
        _lockFilePath = Path.Combine (_pluginsDirectory, LockFileName);
        _enabled = enabled;
        _trustedIds = new HashSet<string> (
            (trustedPlugins ?? ParseTrustedList (
                Environment.GetEnvironmentVariable ("Plugins__Trusted")))
                .Where (id => !string.IsNullOrWhiteSpace (id))
                .Select (id => id.Trim ()),
            StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Создаёт загрузчик с перечнем доверенных плагинов из конфигурации
    /// <c>Plugins:Trusted</c> (id через запятую или точку с запятой).
    /// </summary>
    public PluginLoader (
        string pluginsDirectory,
        string? trustedPlugins,
        bool enabled = true)
        : this (pluginsDirectory, enabled, ParseTrustedList (trustedPlugins))
    {
    }

    /// <summary>
    /// Вариант конструктора для хостов, передающих <c>Plugins:Trusted</c>
    /// третьим позиционным аргументом.
    /// </summary>
    public PluginLoader (
        string pluginsDirectory,
        bool enabled,
        string? trustedPlugins)
        : this (pluginsDirectory, enabled, ParseTrustedList (trustedPlugins))
    {
    }

    private static string[] ParseTrustedList (string? value) =>
        string.IsNullOrWhiteSpace (value)
            ? Array.Empty<string> ()
            : value.Split (
                [',', ';'],
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Каталог, из которого загружаются плагины.</summary>
    public string PluginsDirectory => _pluginsDirectory;

    /// <summary>Признак того, что загрузка уже выполнялась.</summary>
    public bool IsLoaded => _loaded;

    /// <summary>Результат последней загрузки.</summary>
    public PluginLoadReport Report
    {
        get
        {
            lock (_activation) return new(_plugins.ToArray(), _failures.ToArray());
        }
    }

    /// <summary>Включает ранее отключённый пакет с повторной проверкой манифеста и plugins.lock.</summary>
    public void LoadDeferred(string id, ToolRegistry registry)
    {
        lock (_activation)
        {
            if (!_deferred.TryGetValue(id, out var entry)) return;
            string root = Path.GetDirectoryName(entry.Directory)!;
            var hashes = ReadLockFile(Path.Combine(root, LockFileName))
                ?? throw new InvalidOperationException("Для повторного включения плагина требуется plugins.lock.");
            LoadPlugin(entry.Directory, registry, hashes, entry.Bundled, id);
            _deferred.Remove(id);
        }
    }

    /// <summary>
    /// Каталог по умолчанию: <c>./plugins</c>, если он существует, иначе
    /// <c>plugins</c> рядом с исполняемым файлом.
    /// </summary>
    public static string GetDefaultDirectory ()
    {
        string currentDirectoryPlugins = Path.Combine (
            Directory.GetCurrentDirectory (),
            "plugins");

        return Directory.Exists (currentDirectoryPlugins)
            ? currentDirectoryPlugins
            : Path.Combine (AppContext.BaseDirectory, "plugins");
    }

    /// <summary>
    /// Загружает плагины и регистрирует их инструменты. Повторный вызов
    /// возвращает тот же результат и ничего не регистрирует повторно.
    /// </summary>
    public PluginLoadReport LoadInto (ToolRegistry registry)
    {
        ArgumentNullException.ThrowIfNull (registry);

        if (_loaded)
        {
            return Report;
        }

        _loaded = true;

        if (_enabled)
        {
            if (BundledDirectory != null)
                LoadDirectory(BundledDirectory, registry, bundled: true);
            if (!string.Equals(Path.TrimEndingDirectorySeparator(_pluginsDirectory), BundledDirectory,
                    StringComparison.OrdinalIgnoreCase))
                LoadDirectory(_pluginsDirectory, registry, bundled: false);
        }

        return Report;
    }

    private void LoadDirectory(string root, ToolRegistry registry, bool bundled)
    {
        if (!Directory.Exists(root)) return;
        string lockPath = Path.Combine(root, LockFileName);
        Dictionary<string, string>? hashes;

        try
        {
            hashes = ReadLockFile (lockPath);
            if (bundled && hashes == null)
                throw new IOException("Для штатных плагинов требуется plugins.lock.");
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _failures.Add (new PluginLoadFailure (
                lockPath,
                $"Не удалось прочитать {LockFileName}: {exception.Message}"));
            return;
        }

        string[] directories;

        try
        {
            directories = Directory.GetDirectories (root);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            _failures.Add (new PluginLoadFailure (
                root,
                $"Не удалось прочитать каталог плагинов: {exception.Message}"));
            return;
        }

        Array.Sort (directories, StringComparer.OrdinalIgnoreCase);

        foreach (string directory in directories)
        {
            LoadPlugin (directory, registry, hashes, bundled);
        }

        // Первый запуск: фиксируем хэши загруженных сборок в plugins.lock (TOFU).
        // Запись атомарная: сначала временный файл, затем переименование.
        if (hashes is null && _newLockEntries.Count > 0)
        {
            try
            {
                WriteLockFileAtomically (_newLockEntries);
            }
            catch (Exception exception) when (
                exception is IOException or UnauthorizedAccessException)
            {
                _failures.Add (new PluginLoadFailure (
                    _lockFilePath,
                    $"Не удалось создать {LockFileName}: {exception.Message}"));
            }
        }
    }

    private static Dictionary<string, string>? ReadLockFile (string lockPath)
    {
        if (!File.Exists (lockPath))
        {
            return null;
        }

        string json = File.ReadAllText (lockPath);
        Dictionary<string, string>? parsed =
            JsonSerializer.Deserialize<Dictionary<string, string>> (
                json,
                SerializerOptions)
            ?? throw new JsonException ($"Файл {LockFileName} пуст или содержит null.");

        Dictionary<string, string> entries = new (StringComparer.OrdinalIgnoreCase);
        foreach (KeyValuePair<string, string> pair in parsed)
        {
            if (string.IsNullOrWhiteSpace (pair.Key)
                || string.IsNullOrWhiteSpace (pair.Value))
            {
                throw new JsonException (
                    $"Файл {LockFileName} содержит пустое имя файла или хэш.");
            }

            entries[pair.Key.Trim ()] = pair.Value.Trim ();
        }

        return entries;
    }

    private void WriteLockFileAtomically (Dictionary<string, string> entries)
    {
        string tempPath = Path.Combine (
            _pluginsDirectory,
            $"{LockFileName}.{Guid.NewGuid():N}.tmp");
        string json = JsonSerializer.Serialize (entries, LockSerializerOptions);

        try
        {
            File.WriteAllText (tempPath, json, new UTF8Encoding (false));

            try
            {
                File.Move (tempPath, _lockFilePath, overwrite: false);
            }
            catch (IOException) when (File.Exists (_lockFilePath))
            {
                // Другой экземпляр успел создать lock раньше — сверяем хэши.
                Dictionary<string, string>? existing = ReadLockFile (_lockFilePath);
                if (existing is null
                    || entries.Any (pair =>
                        !existing.TryGetValue (pair.Key, out string? hash)
                        || !string.Equals (
                            hash,
                            pair.Value,
                            StringComparison.OrdinalIgnoreCase)))
                {
                    throw new IOException (
                        $"Файл {LockFileName} создан другим процессом и не совпадает.");
                }
            }
        }
        finally
        {
            if (File.Exists (tempPath))
            {
                File.Delete (tempPath);
            }
        }
    }

    /// <summary>
    /// Выгружает загруженные контексты. Сами инструменты при этом остаются в
    /// реестре, поэтому вызывать метод нужно только при остановке хоста.
    /// </summary>
    public void Dispose ()
    {
        foreach (PluginLoadContext context in _contexts)
        {
            context.Unload ();
        }

        _searchFactory = null;
        _providers.Clear ();
        _contexts.Clear ();
    }

    private void LoadPlugin (string directory, ToolRegistry registry, Dictionary<string, string>? hashes, bool bundled,
        string? deferredId = null)
    {
        string manifestPath = Path.Combine (directory, ManifestFileName);

        if (deferredId == null && !File.Exists (manifestPath))
        {
            return;
        }

        PluginLoadContext? context = null;

        try
        {
            PluginManifest manifest = ReadManifest (manifestPath);
            ValidateManifest (manifest);

            if (deferredId != null && (!manifest.Enabled ||
                !manifest.Id.Equals(deferredId, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Манифест плагина изменился. Перезапустите приложение.");

            if (!manifest.Enabled)
            {
                return;
            }

            if (deferredId == null && !_loadedIds.Add (manifest.Id))
            {
                throw new InvalidOperationException (
                    $"Плагин с id '{manifest.Id}' уже загружен.");
            }

            if (deferredId == null && DisabledPlugins.ContainsKey(manifest.Id))
            {
                _deferred.Add(manifest.Id, (manifest, directory, bundled));
                return;
            }

            string assemblyPath = ResolveAssemblyPath (
                directory,
                manifest.Assembly);
            string assemblyFileName = Path.GetFileName (assemblyPath);
            string assemblyHash = ComputeSha256 (assemblyPath);
            VerifyHashIfLocked (hashes, manifest, assemblyFileName, assemblyHash);
            var dependencies = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dependency in manifest.Dependencies)
            {
                string path = ResolveAssemblyPath(directory, dependency);
                string name = Path.GetFileName(path);
                string hash = ComputeSha256(path);
                VerifyHashIfLocked(hashes, manifest, name, hash);
                dependencies.Add(name, hash);
            }

            context = new PluginLoadContext (assemblyPath, directory);
            Assembly assembly = context.LoadFromAssemblyPath (assemblyPath);
            Type entryType = assembly.GetType (
                    manifest.EntryType,
                    throwOnError: false)
                ?? throw new InvalidOperationException (
                    $"Тип '{manifest.EntryType}' не найден в сборке плагина.");

            if (!typeof(IAnyaPlugin).IsAssignableFrom(entryType) || entryType.IsAbstract || entryType.IsInterface)
                throw new InvalidOperationException($"Тип {manifest.EntryType} не реализует IAnyaPlugin.");

            bool trusted = bundled || _trustedIds.Contains(manifest.Id);
            var constructor = entryType.GetConstructor([typeof(PluginContext)]);
            var plugin = (IAnyaPlugin)(constructor != null && Context != null && trusted
                ? constructor.Invoke([Context])
                : Activator.CreateInstance(entryType)!);
            IReadOnlyCollection<ITool> tools = plugin.CreateTools()
                ?? throw new InvalidOperationException("Плагин вернул null вместо коллекции инструментов.");

            ValidateTools (tools, registry, manifest.Id);
            if (trusted && plugin is ISearchProviderFactory && _searchFactory != null)
                throw new InvalidOperationException("Фабрика поиска уже зарегистрирована.");

            if (hashes is null)
            {
                RecordNewHash (manifest, assemblyFileName, assemblyHash);
                foreach (var (name, hash) in dependencies)
                    RecordNewHash(manifest, name, hash);
            }

            ITool[] effectiveTools = trusted
                ? tools.ToArray ()
                : tools.Select (PluginToolGuard.Wrap).ToArray ();

            foreach (ITool tool in effectiveTools)
            {
                registry.Register (tool);
            }

            _contexts.Add (context);
            context = null;
            _plugins.Add (new LoadedPlugin (
                manifest,
                directory,
                effectiveTools,
                trusted));
            if (trusted && plugin is ISearchProviderFactory factory)
                _searchFactory = (manifest.Id, factory);
            if (trusted && plugin is IBrainPlugin or ISearchPlugin)
                _providers.Add("plugin." + manifest.Id.ToLowerInvariant(), plugin);
        }
        catch (Exception exception)
        {
            context?.Unload ();
            if (deferredId != null)
                throw new InvalidOperationException($"Плагин {deferredId} не загружен. {exception.Message}", exception);
            _failures.Add (new PluginLoadFailure (
                directory,
                exception.Message));
        }
    }

    private static string ComputeSha256 (string path)
    {
        using FileStream stream = File.OpenRead (path);
        return Convert.ToHexString (SHA256.HashData (stream)).ToLowerInvariant ();
    }

    private static void VerifyHashIfLocked (
        Dictionary<string, string>? hashes,
        PluginManifest manifest,
        string fileName,
        string hash)
    {
        if (hashes is null)
        {
            return;
        }

        if (!hashes.TryGetValue (fileName, out string? expected))
        {
            throw new InvalidOperationException (
                $"Сборка «{fileName}» плагина «{manifest.Id}» отсутствует в {LockFileName}.");
        }

        if (!string.Equals (expected, hash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException (
                $"Хэш сборки «{fileName}» плагина «{manifest.Id}» не совпадает с {LockFileName}: файл был изменён.");
        }
    }

    private void RecordNewHash (
        PluginManifest manifest,
        string fileName,
        string hash)
    {
        if (_newLockEntries.TryGetValue (fileName, out string? existing)
            && !string.Equals (existing, hash, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException (
                $"Плагин «{manifest.Id}» использует «{fileName}» с другим хэшем, чем уже загруженный плагин.");
        }

        _newLockEntries[fileName] = hash;
    }

    private static PluginManifest ReadManifest (string manifestPath)
    {
        FileInfo file = new (manifestPath);

        if (file.Length > MaxManifestSizeBytes)
        {
            throw new InvalidOperationException (
                $"Файл {ManifestFileName} слишком большой.");
        }

        string json = File.ReadAllText (manifestPath);
        PluginManifest? manifest = JsonSerializer.Deserialize<PluginManifest> (
            json,
            SerializerOptions);

        return manifest ?? throw new InvalidOperationException (
            $"Файл {ManifestFileName} пуст или содержит null.");
    }

    private static void ValidateManifest (PluginManifest manifest)
    {
        if (manifest.ApiVersion != 1)
            throw new InvalidOperationException ("Неподдерживаемая версия API плагина.");
        ValidateIdentifier (manifest.Id, "id");
        ValidateRequired (manifest.Name, "name", 200);
        ValidateRequired (manifest.Version, "version", 100);
        ValidateRequired (manifest.Assembly, "assembly", 260);
        ValidateRequired (manifest.EntryType, "entryType", 500);

        if (!manifest.Assembly.EndsWith (
                ".dll",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException (
                "Поле assembly должно указывать на .dll.");
        }
    }

    private static void ValidateIdentifier (string value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace (value)
            || value.Length > 128
            || value.Any (character =>
                !char.IsAsciiLetterOrDigit (character)
                && character is not '.' and not '_' and not '-'))
        {
            throw new InvalidOperationException (
                $"Поле {fieldName} содержит недопустимые символы.");
        }
    }

    private static void ValidateRequired (
        string value,
        string fieldName,
        int maxLength)
    {
        if (string.IsNullOrWhiteSpace (value) || value.Length > maxLength)
        {
            throw new InvalidOperationException (
                $"Поле {fieldName} не заполнено или слишком длинное.");
        }
    }

    private static string ResolveAssemblyPath (string directory, string assembly)
    {
        string directoryPath = Path.GetFullPath (directory);
        string assemblyPath = Path.GetFullPath (
            Path.Combine (directoryPath, assembly));
        string directoryPrefix = directoryPath.EndsWith (
            Path.DirectorySeparatorChar)
            ? directoryPath
            : directoryPath + Path.DirectorySeparatorChar;

        if (!assemblyPath.StartsWith (
                directoryPrefix,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException (
                "Поле assembly не должно выходить за каталог плагина.");
        }

        if (!File.Exists (assemblyPath))
        {
            throw new FileNotFoundException (
                $"Сборка плагина не найдена: {assemblyPath}",
                assemblyPath);
        }

        return assemblyPath;
    }

    private void ValidateTools (
        IReadOnlyCollection<ITool> tools,
        ToolRegistry registry,
        string pluginId)
    {
        HashSet<string> names = new (StringComparer.Ordinal);

        foreach (ITool tool in tools)
        {
            if (tool is null)
            {
                throw new InvalidOperationException (
                    "Плагин вернул null в коллекции инструментов.");
            }

            if (string.IsNullOrWhiteSpace (tool.Name))
            {
                throw new InvalidOperationException (
                    "Плагин вернул инструмент с пустым именем.");
            }

            if (!names.Add (tool.Name))
            {
                throw new InvalidOperationException (
                    $"Плагин вернул инструмент '{tool.Name}' дважды.");
            }

            if (registry.IsRegistered(tool.Name) || DisabledPlugins.Any(pair =>
                !pair.Key.Equals(pluginId, StringComparison.OrdinalIgnoreCase) && pair.Value.Contains(tool.Name, StringComparer.Ordinal)))
            {
                throw new InvalidOperationException (
                    $"Инструмент '{tool.Name}' уже зарегистрирован в приложении.");
            }
        }
    }
}
