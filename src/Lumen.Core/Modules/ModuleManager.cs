namespace Lumen.Core.Modules;

/// <summary>
/// Keeps track of which modules exist and which are switched on.
///
/// Modules are registered as small "factory" functions, not as objects.
/// .NET only loads a module's DLL the first time its factory runs, so a
/// module that is never enabled never takes up memory. That is our lazy loading.
/// </summary>
public sealed class ModuleManager
{
    private readonly Dictionary<string, Func<ILumenModule>> _factories = new();
    private readonly Dictionary<string, ILumenModule> _loaded = new();

    /// <summary>Tell Lumen a module exists, without loading it.</summary>
    public void Register(string id, Func<ILumenModule> factory) => _factories[id] = factory;

    public IEnumerable<string> RegisteredIds => _factories.Keys;

    public bool IsEnabled(string id) => _loaded.ContainsKey(id);

    /// <summary>Get a running module, or null if it is off.</summary>
    public T? Get<T>(string id) where T : class, ILumenModule =>
        _loaded.TryGetValue(id, out var module) ? module as T : null;

    /// <summary>Create and start a module. Does nothing if it is already on.</summary>
    public void Enable(string id)
    {
        if (_loaded.ContainsKey(id)) return;
        if (!_factories.TryGetValue(id, out var factory))
            throw new InvalidOperationException($"No module registered with id '{id}'.");

        var module = factory();
        module.Load();
        _loaded[id] = module;
    }

    /// <summary>Stop a module and forget it, so its memory can be freed.</summary>
    public void Disable(string id)
    {
        if (_loaded.Remove(id, out var module))
            module.Unload();
    }

    /// <summary>Used on exit and by Safe Mode later.</summary>
    public void DisableAll()
    {
        foreach (var id in _loaded.Keys.ToList())
            Disable(id);
    }
}
