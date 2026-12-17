namespace Lumen.Core.Modules;

/// <summary>
/// Every Lumen feature (Dock, Blur, Widgets, Pill...) is a module.
/// A module does nothing and costs no memory until Load() is called,
/// and Unload() must give back everything it took (windows, hooks, timers).
/// </summary>
public interface ILumenModule
{
    /// <summary>Short internal id, for example "dock".</summary>
    string Id { get; }

    /// <summary>Name shown to the user, for example "Dock".</summary>
    string DisplayName { get; }

    /// <summary>One friendly sentence about what the module does.</summary>
    string Description { get; }

    bool IsLoaded { get; }

    /// <summary>Start the module: create its windows, hooks, etc.</summary>
    void Load();

    /// <summary>Stop the module and free everything it created.</summary>
    void Unload();
}
