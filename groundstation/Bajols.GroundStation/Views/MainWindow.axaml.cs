using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Avalonia.Threading;
using Bajols.GroundStation.ViewModels;
using Bajols.Input;

namespace Bajols.GroundStation.Views;

/// <summary>
/// Dashboard window that owns pointer/keyboard input routing and orderly connection cleanup.
/// </summary>
public partial class MainWindow : Window
{
    private static readonly (string Key, string Label, ThemeVariant Variant)[] ThemeOptions =
    [
        ("modern", "Modern", ThemeVariant.Dark),
        ("green-crt", "Green CRT", StationThemes.Green),
        ("amber-crt", "Amber CRT", StationThemes.Amber),
        ("blue-crt", "Blue CRT", StationThemes.Blue),
        ("deep-sea", "Deep Sea", StationThemes.DeepSea),
        ("dusk", "Dusk", StationThemes.Dusk),
        ("pixel-art", "Pixel Art", StationThemes.PixelArt)
    ];

    private readonly string? themePreferenceFile;
    private readonly string? controlGuidePreferenceFile;
    private readonly string? gamepadPreferenceFile = StationPreferences.GetFilePath("gamepad-calibration-v2.json");
    private readonly Dictionary<string, GamepadCalibration> gamepadProfiles;
    private readonly Gamepad gamepad;
    private readonly DispatcherTimer gamepadTimer;
    private GamepadButtons? previousGamepadButtons;

    /// <summary>
    /// Whether asynchronous cleanup has completed sufficiently to allow final window closure.
    /// </summary>
    private bool closing;

    /// <summary>
    /// Loads the dashboard and registers focus, keyboard and shutdown handlers.
    /// </summary>
    public MainWindow() : this(StationPreferences.GetFilePath("last-theme"),
        StationPreferences.GetFilePath("control-guide"))
    {
    }

    internal MainWindow(string? themePreferenceFile)
        : this(themePreferenceFile, null)
    {
    }

    internal MainWindow(string? themePreferenceFile, string? controlGuidePreferenceFile)
    {
        this.themePreferenceFile = themePreferenceFile;
        this.controlGuidePreferenceFile = controlGuidePreferenceFile;
        gamepadProfiles = LoadGamepadProfiles();
        gamepad = new(gamepadProfiles);
        InitializeComponent();
        bool guideDismissed = LoadControlGuideDismissed();
        ControlGuide.IsVisible = !guideDismissed;
        ShowControlGuideButton.IsVisible = guideDismissed;
        ThemePicker.ItemsSource = ThemeOptions.Select(option => option.Label).ToArray();
        var themeIndex = LoadThemeIndex();
        ThemePicker.SelectedIndex = themeIndex;
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = ThemeOptions[themeIndex].Variant;
        }
        ThemePicker.SelectionChanged += ChangeTheme;
        gamepadTimer = new(TimeSpan.FromMilliseconds(25), DispatcherPriority.Input, (_, _) => PollGamepad());
        gamepadTimer.Stop();
        Activated += (_, _) => gamepadTimer.Start();
        Deactivated += (_, _) =>
        {
            gamepadTimer.Stop();
            previousGamepadButtons = null;
            Model?.ReleaseInput();
        };
        Closed += (_, _) =>
        {
            gamepadTimer.Stop();
            gamepad.Dispose();
        };
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, OnKeyUp, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(PointerPressedEvent, OnPointerPressed, RoutingStrategies.Tunnel);
        Closing += OnClosing;
    }

    /// <summary>
    /// Dashboard view model currently assigned as the window data context, or null.
    /// </summary>
    private MainWindowViewModel? Model => DataContext as MainWindowViewModel;

    private void ToggleStationMenu(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = !StationMenuPanel.IsVisible;
    }

    private void RefreshSerialPorts(object? sender, RoutedEventArgs e) =>
        Model?.RefreshSerialPorts();

    private void OnPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!StationMenuPanel.IsVisible)
        {
            return;
        }

        Point position = e.GetPosition(this);
        Rect menuBounds = new(StationMenuPanel.TranslatePoint(default, this)!.Value, StationMenuPanel.Bounds.Size);
        Rect buttonBounds = new(StationMenu.TranslatePoint(default, this)!.Value, StationMenu.Bounds.Size);
        if (!menuBounds.Contains(position) && !buttonBounds.Contains(position))
        {
            StationMenuPanel.IsVisible = false;
        }
    }

    private DiagnosticsDialog? diagnostics;

    private void ShowDiagnostics(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        if (Model is not { } model)
        {
            return;
        }

        model.ReleaseInput();
        if (diagnostics == null)
        {
            diagnostics = new DiagnosticsDialog(model);
            diagnostics.Closed += (_, _) => diagnostics = null;
            diagnostics.Show(this);
        }
        else
        {
            diagnostics.WindowState = WindowState.Normal;
            diagnostics.Activate();
        }
    }

    private async void ShowControls(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        Model?.ReleaseInput();
        await new ControlsDialog().ShowDialog(this);
    }

    private async void ShowAbout(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        Model?.ReleaseInput();
        await new AboutDialog().ShowDialog(this);
    }

    private async void CalibrateGamepad(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        if (Model is not { CanLoadConfiguration: true } model)
        {
            return;
        }

        model.ReleaseInput();
        previousGamepadButtons = null;
        await new GamepadCalibrationDialog(gamepad, SaveGamepadProfile).ShowDialog(this);
    }

    private Dictionary<string, GamepadCalibration> LoadGamepadProfiles()
    {
        if (gamepadPreferenceFile is not null && File.Exists(gamepadPreferenceFile))
        {
            try
            {
                return JsonSerializer.Deserialize<Dictionary<string, GamepadCalibration>>(
                    File.ReadAllText(gamepadPreferenceFile)) ?? new();
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or JsonException)
            {
                Trace.TraceWarning("Could not load gamepad calibration. {0}", failure.Message);
            }
        }
        return new();
    }

    private void SaveGamepadProfile(string controllerId, GamepadCalibration profile)
    {
        if (gamepadPreferenceFile is not null)
        {
            var updated = new Dictionary<string, GamepadCalibration>(gamepadProfiles) { [controllerId] = profile };
            StationPreferences.Write(gamepadPreferenceFile, JsonSerializer.Serialize(updated));
        }

        gamepadProfiles[controllerId] = profile;
    }

    private async void CalibrateSensors(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        if (Model is not { CanLoadConfiguration: true } model)
        {
            return;
        }

        model.ReleaseInput();
        await new SensorCalibrationDialog(model.SensorPort).ShowDialog(this);
    }

    /// <summary>Opens initial EEPROM provisioning while the station is disconnected.</summary>
    private async void ProvisionMega(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        if (Model is not { CanLoadConfiguration: true } model)
        {
            return;
        }

        model.ReleaseInput();
        await new MegaProvisioningDialog().ShowDialog(this);
    }

    private async void ChooseConfiguration(object? sender, RoutedEventArgs e)
    {
        StationMenuPanel.IsVisible = false;
        if (Model is not { CanLoadConfiguration: true } model)
        {
            return;
        }

        model.ReleaseInput();
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Load ground station configuration",
                FileTypeFilter =
                [
                    new FilePickerFileType("YAML configuration") { Patterns = ["*.yaml", "*.yml"] },
                    FilePickerFileTypes.All
                ]
            });
            if (files.Count == 0)
            {
                return;
            }

            using var file = files[0];
            if (!model.CanLoadConfiguration)
            {
                return;
            }

            if (file.TryGetLocalPath() is { } path)
            {
                model.LoadConfiguration(path);
            }
            else
            {
                model.ReportConfigurationError("Select a local YAML file.");
            }
        }
        catch (Exception failure)
        {
            if (model.CanLoadConfiguration)
            {
                model.ReportConfigurationError(failure.Message);
            }
        }
    }

    private int LoadThemeIndex()
    {
        if (themePreferenceFile is not null)
        {
            try
            {
                string key = File.ReadAllText(themePreferenceFile);
                return Math.Max(0, Array.FindIndex(ThemeOptions, option => option.Key == key));
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                // The Modern theme is used when the preference is unavailable.
            }
        }
        return 0;
    }

    private bool LoadControlGuideDismissed()
    {
        if (controlGuidePreferenceFile is null)
        {
            return false;
        }

        try
        {
            return File.Exists(controlGuidePreferenceFile) &&
                   File.ReadAllText(controlGuidePreferenceFile).Trim() == "dismissed";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not read the control guide preference. {0}", failure.Message);
            return false;
        }
    }

    private void DismissControlGuide(object? sender, RoutedEventArgs e)
    {
        ControlGuide.IsVisible = false;
        ShowControlGuideButton.IsVisible = true;
        SaveControlGuidePreference("dismissed");
    }

    private void ShowControlGuide(object? sender, RoutedEventArgs e)
    {
        ControlGuide.IsVisible = true;
        ShowControlGuideButton.IsVisible = false;
        SaveControlGuidePreference("shown");
    }

    private void SaveControlGuidePreference(string state)
    {
        if (controlGuidePreferenceFile is null)
        {
            return;
        }

        try
        {
            StationPreferences.Write(controlGuidePreferenceFile, state);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            Trace.TraceWarning("Could not remember control guide visibility. {0}", failure.Message);
        }
    }

    private void ChangeTheme(object? sender, SelectionChangedEventArgs e)
    {
        int index = ThemePicker.SelectedIndex;
        if (index < 0 || index >= ThemeOptions.Length || Application.Current is not { } app)
        {
            return;
        }

        var theme = ThemeOptions[index];
        app.RequestedThemeVariant = theme.Variant;
        if (themePreferenceFile is not null)
        {
            try
            {
                StationPreferences.Write(themePreferenceFile, theme.Key);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning("Could not remember the ground station theme. {0}", failure.Message);
            }
        }
    }

    private void PollGamepad()
    {
        if (Model is not { } model)
        {
            previousGamepadButtons = null;
            return;
        }

        if (gamepad.Poll() is not { } sample)
        {
            previousGamepadButtons = null;
            if (model.GamepadInputHeld)
            {
                model.ReleaseInput();
            }
            return;
        }

        GamepadButtons buttons = sample.Buttons;
        // Establish a baseline on attach and focus gain so held buttons
        // cannot start a hold or issue commands without a fresh press.
        GamepadButtons pressed = buttons & ~(previousGamepadButtons ?? buttons);
        previousGamepadButtons = buttons;
        const GamepadButtons stopButtons = GamepadButtons.Disarm | GamepadButtons.EmergencyStop;
        if ((buttons & GamepadButtons.Enable) != 0 && (buttons & stopButtons) == 0)
        {
            model.UpdateGamepadInput(sample.Movement, pressed);
            if (model.GamepadInputHeld)
            {
                const GamepadButtons buoyancyButtons = GamepadButtons.PositiveBuoyancy |
                    GamepadButtons.NegativeBuoyancy | GamepadButtons.NeutralBuoyancy;
                if ((pressed & buoyancyButtons) != 0)
                {
                    model.BuoyancyPosition = (buttons & buoyancyButtons) switch
                    {
                        GamepadButtons.PositiveBuoyancy => 1,
                        GamepadButtons.NegativeBuoyancy => -1,
                        _ => 0
                    };
                }
            }
        }
        else if (model.GamepadInputHeld)
        {
            model.ReleaseInput();
        }

        // Stop inputs take precedence over arm and clear requests.
        if ((buttons & GamepadButtons.EmergencyStop) != 0)
        {
            if ((pressed & GamepadButtons.EmergencyStop) != 0)
            {
                model.EmergencyStopCommand.Execute(null);
            }
        }
        else if ((buttons & GamepadButtons.Disarm) != 0)
        {
            if ((pressed & GamepadButtons.Disarm) != 0)
            {
                model.DisarmCommand.Execute(null);
            }
        }
        else if ((pressed & GamepadButtons.ClearEmergencyLatch) != 0)
        {
            model.ClearEmergencyLatchCommand.Execute(null);
        }
        else if ((pressed & GamepadButtons.ClearFailsafe) != 0)
        {
            model.ClearFailsafeCommand.Execute(null);
        }
        else if ((pressed & GamepadButtons.Arm) != 0)
        {
            model.ArmCommand.Execute(null);
        }
    }

    /// <summary>
    /// Applies a pressed keyboard control through the shared key-mapping handler.
    /// </summary>
    private void OnKeyDown(object? sender, KeyEventArgs e) => Key(e, true);

    /// <summary>
    /// Releases a keyboard control through the shared key-mapping handler.
    /// </summary>
    private void OnKeyUp(object? sender, KeyEventArgs e) => Key(e, false);

    /// <summary>
    /// Maps Space and movement keys to normalized operator input while consuming handled events.
    /// </summary>
    private void Key(KeyEventArgs e, bool down)
    {
        if (down && e.Key == Avalonia.Input.Key.Escape && StationMenuPanel.IsVisible)
        {
            StationMenuPanel.IsVisible = false;
            e.Handled = true;
            return;
        }

        if (Model is not { } model)
        {
            return;
        }

        if (model.GamepadInputHeld && e.Key is Avalonia.Input.Key.Space or Avalonia.Input.Key.W or
            Avalonia.Input.Key.S or Avalonia.Input.Key.A or Avalonia.Input.Key.D or Avalonia.Input.Key.R or Avalonia.Input.Key.F)
        {
            e.Handled = true;
            return;
        }

        switch (e.Key)
        {
            case Avalonia.Input.Key.Space:
                model.HoldInput(down);
                break;
            case Avalonia.Input.Key.W:
                model.Forward = down ? 0.5 : 0;
                break;
            case Avalonia.Input.Key.S:
                model.Forward = down ? -0.5 : 0;
                break;
            case Avalonia.Input.Key.A:
                model.Yaw = down ? -0.5 : 0;
                break;
            case Avalonia.Input.Key.D:
                model.Yaw = down ? 0.5 : 0;
                break;
            case Avalonia.Input.Key.R:
                model.Dive = down ? 0.5 : 0;
                break;
            case Avalonia.Input.Key.F:
                model.Dive = down ? -0.5 : 0;
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>
    /// Releases input and completes asynchronous connection cleanup before allowing the window to close.
    /// </summary>
    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (closing)
        {
            return;
        }

        e.Cancel = true;
        gamepadTimer.Stop();
        Model?.ReleaseInput();
        try
        {
            if (Model != null)
            {
                await Model.DisposeAsync();
            }
        }
        catch (Exception failure)
        {
            System.Diagnostics.Debug.WriteLine(failure);
        }
        finally
        {
            closing = true;
            Close();
        }
    }
}
