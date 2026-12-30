using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Loader;

namespace FILIN.BatchExport;

/// <summary>Loads NuGet dependencies from the add-in's per-user installation folder.</summary>
internal static class DependencyLoader
{
    private static AssemblyDependencyResolver? _resolver;
    private static string? _directory;
    private static bool _registered;

    public static void Register()
    {
        if (_registered)
            return;

        string assemblyPath = Assembly.GetExecutingAssembly().Location;
        _directory = Path.GetDirectoryName(assemblyPath);
        string depsPath = Path.ChangeExtension(assemblyPath, ".deps.json");
        if (File.Exists(depsPath))
        {
            try { _resolver = new AssemblyDependencyResolver(assemblyPath); }
            catch { _resolver = null; }
        }

        AssemblyLoadContext.Default.Resolving += ResolveAssembly;
        AssemblyLoadContext.Default.ResolvingUnmanagedDll += ResolveUnmanagedDll;
        AppDomain.CurrentDomain.AssemblyResolve += (_, args) =>
        {
            try { return ResolveAssembly(AssemblyLoadContext.Default, new AssemblyName(args.Name)); }
            catch { return null; }
        };
        _registered = true;
    }

    private static Assembly? ResolveAssembly(AssemblyLoadContext context, AssemblyName name)
    {
        string? path = _resolver?.ResolveAssemblyToPath(name);
        if (string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(_directory))
        {
            string candidate = Path.Combine(_directory, name.Name + ".dll");
            if (File.Exists(candidate))
                path = candidate;
        }

        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return null;

        return context.LoadFromAssemblyPath(path!);
    }

    private static IntPtr ResolveUnmanagedDll(Assembly assembly, string libraryName)
    {
        string? path = _resolver?.ResolveUnmanagedDllToPath(libraryName);
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            return IntPtr.Zero;

        return NativeLibrary.Load(path!);
    }
}
