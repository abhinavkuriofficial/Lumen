using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Lumen.Core.Controls;
using Lumen.Core.Diagnostics;

namespace Lumen.App.Pages;

/// <summary>
/// Modules: one card per part of Lumen. A module that is off is not loaded at all,
/// so it costs no memory. Built in code (no XAML) because every card looks the same.
/// </summary>
public sealed class ModulesPage : UserControl
{
    private readonly UniformGrid _grid = new() { Columns = 3, Margin = new Thickness(0, 14, 0, 0) };
    private readonly TextBlock _summary;
    private readonly TextBlock _ram;

    public ModulesPage()
    {
        var page = new StackPanel();
        var title = ModuleCatalog.Text("Modules", "Lumen.Text.Subtitle");
        title.SetResourceReference(TextBlock.FontSizeProperty, "Lumen.FontSize.Title");
        title.FontWeight = FontWeights.SemiBold;
        page.Children.Add(title);
        var sub = ModuleCatalog.Text("Turn parts of Lumen on or off. A module that is off is not loaded, so it uses no memory.", "Lumen.Text.Caption");
        sub.Margin = new Thickness(0, 2, 0, 0);
        page.Children.Add(sub);

        // Summary: how many are on, and Lumen's RAM when you ask for it.
        var bar = new Grid();
        _summary = ModuleCatalog.Text("", "Lumen.Text.Body");
        _summary.VerticalAlignment = VerticalAlignment.Center;
        _ram = ModuleCatalog.Text("", "Lumen.Text.Caption");
        _ram.VerticalAlignment = VerticalAlignment.Center;
        _ram.Margin = new Thickness(0, 0, 96, 0);
        _ram.HorizontalAlignment = HorizontalAlignment.Right;
        var measure = new GlassButton { Variant = GlassButtonVariant.Secondary, Content = "Measure", Height = 30, HorizontalAlignment = HorizontalAlignment.Right };
        measure.Click += (_, _) => _ram.Text = $"Lumen is using {MemoryMeter.GetPrivateWorkingSetMb():0} MB";
        bar.Children.Add(_summary);
        bar.Children.Add(_ram);
        bar.Children.Add(measure);
        page.Children.Add(new GlassCard { Content = bar, Padding = new Thickness(16, 10, 10, 10), Margin = new Thickness(0, 16, 0, 0) });

        page.Children.Add(_grid);
        Content = page;

        Loaded += (_, _) =>
        {
            App.ModulesChanged += Build;
            Build();
        };
        Unloaded += (_, _) => App.ModulesChanged -= Build;
        Build();
    }

    private void Build()
    {
        _grid.Children.Clear();
        foreach (var m in ModuleCatalog.All) _grid.Children.Add(Card(m));
        int ready = ModuleCatalog.All.Count(m => m.Ready);
        int on = ModuleCatalog.All.Count(m => m.Ready && App.Modules.IsEnabled(m.Id));
        _summary.Text = $"{on} of {ready} on";
    }

    private static FrameworkElement Card(ModuleCatalog.Info m)
    {
        bool on = m.Ready && App.Modules.IsEnabled(m.Id);
        var stack = new StackPanel();

        var top = new Grid();
        top.Children.Add(ModuleCatalog.IconTile(m.Icon, on));
        var name = ModuleCatalog.Text(m.Name, "Lumen.Text.Body");
        name.FontWeight = FontWeights.Medium;
        name.Margin = new Thickness(46, 0, 0, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        top.Children.Add(name);
        // Glass is always on (Lumen's own windows need it); future modules have no switch yet.
        if (m.Ready && m.Tag.Length == 0)
        {
            var toggle = ModuleCatalog.Toggle(m);
            toggle.HorizontalAlignment = HorizontalAlignment.Right;
            top.Children.Add(toggle);
        }
        stack.Children.Add(top);

        var desc = ModuleCatalog.Text(m.Description, "Lumen.Text.Caption");
        desc.Margin = new Thickness(0, 10, 0, 0);
        desc.MinHeight = 34;
        stack.Children.Add(desc);

        var foot = ModuleCatalog.Text(m.Tag.Length > 0 ? m.Tag : on ? "On" : "Off", "Lumen.Text.Caption", 0.75);
        foot.Margin = new Thickness(0, 8, 0, 0);
        stack.Children.Add(foot);

        return new GlassCard
        {
            Content = stack,
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 12, 12),
            Opacity = m.Ready ? 1 : 0.55,
        };
    }
}
