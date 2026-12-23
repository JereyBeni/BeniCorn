using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using BeniCorn.Cpu;
using BeniCorn.ManagedHost.Packaging;

namespace BeniCorn.Gui;

/// <summary>Package library and diagnostics console. It inspects packages; it does not run them.</summary>
public sealed class MainWindow : Window
{
    private sealed record Entry(string Path, string Title)
    {
        public override string ToString() => Title;
    }

    private readonly ListBox _library = new();
    private readonly TextBox _console = new() { IsReadOnly = true, AcceptsReturn = true };

    public MainWindow()
    {
        Title = "BeniCorn 0.3.0-preview";
        Width = 1000;
        Height = 640;

        var open = new Button { Content = "Open package folder", Margin = new(8), HorizontalAlignment = HorizontalAlignment.Left };
        open.Click += async (_, _) => await ChooseFolderAsync();
        _library.SelectionChanged += async (_, _) => await ShowDetailsAsync();

        var panes = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,3*") };
        Grid.SetColumn(_console, 1);
        panes.Children.Add(_library);
        panes.Children.Add(_console);

        var root = new DockPanel();
        DockPanel.SetDock(open, Dock.Top);
        root.Children.Add(open);
        root.Children.Add(panes);
        Content = root;

        foreach (var backend in CpuBackendFactory.Probe())
            Log($"{backend.Kind}: {(backend.Available ? "available" : backend.Detail)}");
        Log("Running games is not implemented yet.");
    }

    private void Log(string message) => _console.Text += message + Environment.NewLine;

    private async Task ChooseFolderAsync()
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "Packages" });
        var folder = folders.Count > 0 ? folders[0].TryGetLocalPath() : null;
        if (folder is null) return;

        try
        {
            var entries = Directory.EnumerateFiles(folder)
                .Where(f => Path.GetExtension(f).ToLowerInvariant() is ".appx" or ".appxbundle")
                .Order()
                .Select(f => new Entry(f, Path.GetFileName(f)))
                .ToArray();
            _library.ItemsSource = entries;
            Log($"{entries.Length} package(s) in {folder}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Log(ex.Message);
        }
    }

    private async Task ShowDetailsAsync()
    {
        if (_library.SelectedItem is not Entry entry) return;
        try
        {
            var info = await Task.Run(() =>
                entry.Path.EndsWith(".appxbundle", StringComparison.OrdinalIgnoreCase)
                    ? AppxPackageInspector.InspectArmPackage(entry.Path)
                    : AppxPackageInspector.Inspect(entry.Path));
            if (info is null)
            {
                Log($"{entry.Title}: the bundle has no ARM package.");
                return;
            }
            Log($"""

                {entry.Title}
                  Name: {info.Name}
                  Publisher: {info.Publisher}
                  Version: {info.Version}
                  Architecture: {info.Architecture}
                  DLLs: {info.DllFiles.Count}
                  UnityPlayer: {(info.UnityPlayerLibraries.Count > 0 ? "yes" : "no")}
                """);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
        {
            Log($"{entry.Title}: {ex.Message}");
        }
    }
}
