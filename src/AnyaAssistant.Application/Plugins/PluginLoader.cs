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
    private readonly HashSet<string> _loadedIds = new (StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string>? _lockEntries;
    private readonly Dictionary<string, string> _newLockEntries =
        new (StringComparer.OrdinalIgnoreCase);
    private bool _loaded;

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
    public PluginLoadReport Report => new (
        _plugins.ToArray (),
        _failures.ToArray ());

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

        if (!_enabled || !Directory.Exists (_pluginsDirectory))
        {
            return Report;
        }

        try
        {
            _lockEntries = ReadLockFile ();
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException or JsonException)
        {
            _failures.Add (new PluginLoadFailure (
                _lockFilePath,
                $"Не удалось прочитать {LockFileName}: {exception.Message}"));
            return Report;
        }

        string[] directories;

        try
        {
            directories = Directory.GetDirectories (_pluginsDirectory);
        }
        catch (Exception exception) when (
            exception is IOException or UnauthorizedAccessException)
        {
            _failures.Add (new PluginLoadFailure (
                _pluginsDirectory,
                $"Не удалось прочитать каталог плагинов: {exception.Message}"));
            return Report;
        }

        Array.Sort (directories, StringComparer.OrdinalIgnoreCase);

        foreach (string directory in directories)
        {
            LoadPlugin (directory, registry);
        }

        // Первый запуск: фиксируем хэши загруженных сборок в plugins.lock (TOFU).
        // Запись атомарная: сначала временный файл, затем переименование.
        if (_lockEntries is null && _newLockEntries.Count > 0)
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

        return Report;
    }

    private Dictionary<string, string>? ReadLockFile ()
    {
        if (!File.Exists (_lockFilePath))
        {
            return null;
        }

        string json = File.ReadAllText (_lockFilePath);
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
                Dictionary<string, string>? existing = ReadLockFile ();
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

        _contexts.Clear ();
    }

    private void LoadPlugin (string directory, ToolRegistry registry)
    {
        string manifestPath = Path.Combine (directory, ManifestFileName);

        if (!File.Exists (manifestPath))
        {
            return;
        }

        PluginLoadContext? context = null;

        try
        {
            PluginManifest manifest = ReadManifest (manifestPath);
            ValidateManifest (manifest);

            if (!manifest.Enabled)
            {
                return;
            }

            if (!_loadedIds.Add (manifest.Id))
            {
                throw new InvalidOperationException (
                    $"Плагин с id '{manifest.Id}' уже загружен.");
            }

            string assemblyPath = ResolveAssemblyPath (
                directory,
                manifest.Assembly);
            string assemblyFileName = Path.GetFileName (assemblyPath);
            string assemblyHash = ComputeSha256 (assemblyPath);
            VerifyHashIfLocked (manifest, assemblyFileName, assemblyHash);

            context = new PluginLoadContext (assemblyPath, directory);
            Assembly assembly = context.LoadFromAssemblyPath (assemblyPath);
            Type entryType = assembly.GetType (
                    manifest.EntryType,
                    throwOnError: false)
                ?? throw new InvalidOperationException (
                    $"Тип '{manifest.EntryType}' не найден в сборке плагина.");

            if (!typeof (IAnyaPlugin).IsAssignableFrom (entryType)
                || entryType.IsAbstract
                || entryType.IsInterface)
            {
                throw new InvalidOperationException (
                    $"Тип '{manifest.EntryType}' не реализует IAnyaPlugin.");
            }

            if (entryType.GetConstructor (Type.EmptyTypes) is null)
            {
                throw new InvalidOperationException (
                    $"У типа '{manifest.EntryType}' нет открытого конструктора без параметров.");
            }

            IAnyaPlugin plugin = (IAnyaPlugin)Activator.CreateInstance (entryType)!;
            IReadOnlyCollection<ITool> tools = plugin.CreateTools ()
                ?? throw new InvalidOperationException (
                    "Плагин вернул null вместо коллекции инструментов.");

            ValidateTools (tools, registry);

            bool trusted = _trustedIds.Contains (manifest.Id);
            ITool[] effectiveTools = trusted
                ? tools.ToArray ()
                : tools.Select (PluginToolGuard.Wrap).ToArray ();

            foreach (ITool tool in effectiveTools)
            {
                registry.Register (tool);
            }

            if (_lockEntries is null)
            {
                RecordNewHash (manifest, assemblyFileName, assemblyHash);
            }

            _contexts.Add (context);
            context = null;
            _plugins.Add (new LoadedPlugin (
                manifest,
                directory,
                effectiveTools,
                trusted));
        }
        catch (Exception exception)
        {
            context?.Unload ();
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

    private void VerifyHashIfLocked (
        PluginManifest manifest,
        string fileName,
        string hash)
    {
        if (_lockEntries is null)
        {
            return;
        }

        if (!_lockEntries.TryGetValue (fileName, out string? expected))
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

    private static void ValidateTools (
        IReadOnlyCollection<ITool> tools,
        ToolRegistry registry)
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

            if (registry.Get (tool.Name) is not null)
            {
                throw new InvalidOperationException (
                    $"Инструмент '{tool.Name}' уже зарегистрирован в приложении.");
            }
        }
    }
}
