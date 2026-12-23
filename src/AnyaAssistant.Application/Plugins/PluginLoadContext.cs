using System.Reflection;
using System.Runtime.Loader;

using AnyaAssistant.Abstractions.Interfaces;

namespace AnyaAssistant.Application.Plugins;

/// <summary>
/// Изолированный контекст загрузки одного плагина. Сборка
/// <c>AnyaAssistant.Abstractions</c> всегда берётся из основного контекста,
/// чтобы типы <c>ITool</c> и <c>IAnyaPlugin</c> совпадали у хоста и плагина.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private static readonly string AbstractionsAssemblyName =
        typeof (IAnyaPlugin).Assembly.GetName ().Name!;

    private readonly AssemblyDependencyResolver _resolver;
    private readonly string _pluginDirectory;

    public PluginLoadContext (string assemblyPath, string pluginDirectory)
        : base (
            $"AnyaPlugin:{Path.GetFileNameWithoutExtension (assemblyPath)}:{Guid.NewGuid ():N}",
            isCollectible: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace (assemblyPath);
        ArgumentException.ThrowIfNullOrWhiteSpace (pluginDirectory);

        _resolver = new AssemblyDependencyResolver (assemblyPath);
        _pluginDirectory = pluginDirectory;
    }

    protected override Assembly? Load (AssemblyName assemblyName)
    {
        if (string.Equals (
                assemblyName.Name,
                AbstractionsAssemblyName,
                StringComparison.OrdinalIgnoreCase))
        {
            return typeof (IAnyaPlugin).Assembly;
        }

        string? resolvedPath = _resolver.ResolveAssemblyToPath (assemblyName);
        if (resolvedPath is not null)
        {
            return LoadFromAssemblyPath (resolvedPath);
        }

        if (!string.IsNullOrWhiteSpace (assemblyName.Name))
        {
            string candidate = Path.Combine (
                _pluginDirectory,
                $"{assemblyName.Name}.dll");

            if (File.Exists (candidate))
            {
                return LoadFromAssemblyPath (candidate);
            }
        }

        // null означает: попробовать загрузить из контекста по умолчанию.
        return null;
    }

    protected override IntPtr LoadUnmanagedDll (string unmanagedDllName)
    {
        string? resolvedPath = _resolver.ResolveUnmanagedDllToPath (unmanagedDllName);
        return resolvedPath is null
            ? IntPtr.Zero
            : LoadUnmanagedDllFromPath (resolvedPath);
    }
}
