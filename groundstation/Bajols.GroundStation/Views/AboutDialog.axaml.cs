using System.Reflection;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Bajols.GroundStation.Views;

/// <summary>Displays the version of the running ground station.</summary>
public sealed partial class AboutDialog : Window
{
    /// <summary>Loads the dialog and reads the version embedded by the build.</summary>
    public AboutDialog()
    {
        InitializeComponent();
        var assembly = typeof(AboutDialog).Assembly;
        var version = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        // The SDK appends the source revision as build metadata.
        VersionText.Text = $"Version {version?.Split('+', 2)[0] ?? assembly.GetName().Version?.ToString() ?? "unknown"}";
    }

    private void CloseDialog(object? sender, RoutedEventArgs e) => Close();
}
