using Lumen.Core.Modules;

namespace Lumen.Dock;

/// <summary>
/// Lumen.Dock. Empty shell for now: the real dock (magnification, launch
/// bounce, auto-hide, icon shape options) is built in a later step.
/// Because it is never enabled yet, Lumen.Dock.dll is never even loaded.
/// </summary>
public sealed class DockModule : ILumenModule
{
    public string Id => "dock";
    public string DisplayName => "Dock";
    public string Description => "Your apps, one glassy shelf away.";
    public bool IsLoaded { get; private set; }

    public void Load() => IsLoaded = true;
    public void Unload() => IsLoaded = false;
}
