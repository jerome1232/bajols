using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Bajols.Configuration;
using Bajols.Core;
using Bajols.GroundStation;
using Bajols.GroundStation.ViewModels;
using Bajols.GroundStation.Views;
using Bajols.Input;
using Bajols.Protocol;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>
/// Headless tests of live dashboard state, operator input and reconnect behavior.
/// </summary>
public sealed class DashboardTests
{
    /// <summary>
    /// Verifies dashboard confirms live simulation releases input and never rearms on reconnect.
    /// </summary>
    [Fact]
    public void Dashboard_confirms_live_simulation_releases_input_and_never_rearms_on_reconnect()
    {
        AppBuilder.Configure<App>().UseSkia().UseHeadless(new AvaloniaHeadlessPlatformOptions
        {
            UseHeadlessDrawing = false
        }).SetupWithoutStarting();
        var vm = new MainWindowViewModel(() => null, TimeProvider.System,
            () => ["/dev/ttyUSB0", "/dev/ttyACM0"]);
        var window = new MainWindow(null)
        {
            DataContext = vm
        };
        window.Show();
        try
        {
            var themePicker = window.FindControl<ComboBox>("ThemePicker")!;
            Assert.Same(window.FindResource(ThemeVariant.Dark, "StationDisplay"), themePicker.Background);
            themePicker.SelectedIndex = 6;
            Dispatcher.UIThread.RunJobs();
            Assert.Same(window.FindResource(StationThemes.PixelArt, "StationDisplay"), themePicker.Background);
            themePicker.SelectedIndex = 0;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(ConnectionState.Disconnected, vm.Connection);
            Assert.Equal("Connect", vm.ConnectionButtonLabel);
            Assert.Equal("UNKNOWN", vm.VehicleState);
            Assert.Contains("Connect to a camera-equipped vehicle",
                window.GetVisualDescendants().OfType<CameraPreview>().Single()
                    .FindControl<TextBlock>("Placeholder")!.Text);
            AssertConfigurationLoading(window, vm);
            var stationMenu = window.FindControl<Button>("StationMenu")!;
            stationMenu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.True(window.FindControl<Border>("StationMenuPanel")!.IsVisible);
            stationMenu.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Assert.False(window.FindControl<Border>("StationMenuPanel")!.IsVisible);
            Assert.False(vm.ArmCommand.CanExecute(null));
            Assert.False(vm.DisarmCommand.CanExecute(null));
            AssertDashboardFits(window);
            AssertAttitudeProjection(window);
            var diagnosticsItem = window.FindControl<Button>("DiagnosticsItem")!;
            diagnosticsItem.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            diagnosticsItem.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var diagnostics = Assert.Single(window.OwnedWindows.OfType<DiagnosticsDialog>());
            Assert.Contains(diagnostics.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "No confirmed status");
            diagnostics.Close();
            window.FindControl<Button>("SensorsItem")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var sensors = Assert.Single(window.OwnedWindows.OfType<SensorCalibrationDialog>());
            Button SensorButton(string label) => sensors.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, label));
            sensors.Receive("SET 112 " + new string('0', ImuCalibration.PayloadBytes * 2));
            sensors.Receive("IMU 112 0 0 1000 10 20 -15");
            Assert.False(SensorButton("Full 3D").IsEnabled);
            SensorButton("Gyroscope").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 100; i++)
            {
                sensors.Receive("IMU 112 0 0 1000 10 20 -15");
            }
            Assert.True(SensorButton("Save to EEPROM").IsEnabled);
            sensors.Receive("SET 113 " + new string('0', ImuCalibration.PayloadBytes * 2));
            sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            Assert.True(SensorButton("Full 3D").IsEnabled);
            Assert.False(SensorButton("Save to EEPROM").IsEnabled);
            var markLevel = SensorButton("Mark level");
            var clearLevel = SensorButton("Clear reference");
            sensors.Receive("IMU 113 0 0 -1000 0 0 0 -150 -150 150");
            Assert.False(markLevel.IsEnabled);
            sensors.Receive("IMU 113 0 0 1000 0 0 0 -150 -150 150");
            Assert.True(markLevel.IsEnabled);
            markLevel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            sensors.Receive("IMU 113 -500 0 866 0 0 0 95 -150 135");
            Assert.False(markLevel.IsEnabled);
            Assert.True(clearLevel.IsEnabled);
            var change = Assert.Single(sensors.GetVisualDescendants().OfType<TextBlock>(),
                text => text.Text?.Contains("Change +90") == true);
            Assert.False(SensorButton("Save to EEPROM").IsEnabled);
            sensors.Receive("IMU 113 -500 0 866 0 0 0");
            Assert.DoesNotContain("Change", change.Text);
            sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            clearLevel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(clearLevel.IsEnabled);
            markLevel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var dial = Assert.Single(sensors.GetVisualDescendants().OfType<BowCompass>());
            sensors.Receive("IMU 113 0 0 1000 0 0 0 0 210 380");
            Assert.Equal(90, dial.Heading);
            Assert.Equal(90, dial.BeforeAlignment);
            Assert.Equal(10, BowCompass.BearingPoint(default, dial.Heading!.Value, 10).X, 6);
            var direction = Assert.Single(sensors.GetVisualDescendants().OfType<CheckBox>());
            var degrees = Assert.Single(sensors.GetVisualDescendants().OfType<NumericUpDown>());
            direction.IsChecked = true;
            Assert.False(clearLevel.IsEnabled);
            Assert.Equal(270, dial.Heading);
            Assert.Equal(-10, BowCompass.BearingPoint(default, dial.Heading!.Value, 10).X, 6);
            degrees.Value = 90;
            Assert.Equal(0, dial.Heading);
            Assert.Equal(-10, BowCompass.BearingPoint(default, dial.Heading!.Value, 10).Y, 6);
            Assert.Equal(90, dial.BeforeAlignment);
            Assert.True(SensorButton("Save to EEPROM").IsEnabled);
            SensorButton("Reset alignment").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(direction.IsChecked);
            Assert.Equal(90, dial.Heading);
            sensors.Receive("IMU 113 0 0 1000 0 0 0");
            Assert.Null(dial.Heading);
            Assert.Null(dial.BeforeAlignment);
            sensors.Receive("IMU 113 0 0 1000 0 0 0 -210 0 380");
            Assert.Equal(180, dial.Heading);
            Assert.Equal(10, BowCompass.BearingPoint(default, dial.Heading!.Value, 10).Y, 6);
            Assert.Equal(0m, degrees.Value);
            Assert.False(SensorButton("Save to EEPROM").IsEnabled);
            sensors.Receive("SET 113 " + new string('0', 72));
            sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            Assert.False(SensorButton("Map axes").IsEnabled);
            sensors.Receive("SET 113 " + new string('0', ImuCalibration.PayloadBytes * 2));
            sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            Assert.True(SensorButton("Map axes").IsEnabled);
            SensorButton("Map axes").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int i = 0; i < 20; i++)
            {
                sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            }
            Assert.Contains(sensors.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Still needed") == true);
            Assert.False(SensorButton("Finish compass").IsEnabled);
            SensorButton("Cancel capture").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.False(SensorButton("Save to EEPROM").IsEnabled);
            SensorButton("Level").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for (int j = 0; j < 140; j++)
            {
                double t = j * Math.Tau / 140;
                sensors.Receive($"IMU 113 0 0 1000 0 0 0 {Math.Round(210 * Math.Cos(t)) + 20} {Math.Round(210 * Math.Sin(t))} 400");
            }
            Assert.True(SensorButton("Finish compass").IsEnabled);
            SensorButton("Finish compass").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.True(SensorButton("Save to EEPROM").IsEnabled);
            sensors.Receive("SET 113 " + new string('0', ImuCalibration.PayloadBytes * 2));
            sensors.Receive("IMU 113 0 0 1000 0 0 0 210 40 380");
            SensorButton("Six positions").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            int[] order = [5, 3, 0, 4, 1, 2];
            int step = 0;
            foreach (string vector in new[] { "58 -27 -956", "58 -1027 44", "1058 -27 44", "58 -27 1044", "-942 -27 44", "58 973 44" })
            {
                Assert.False(SensorButton("Save to EEPROM").IsEnabled);
                SensorButton(ImuCalibration.Orientations[order[step++]]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for (int j = 0; j < 40; j++)
                {
                    sensors.Receive($"IMU 113 {vector} -3445 -418 -55 -280 137 -100");
                }
            }
            Assert.True(SensorButton("Save to EEPROM").IsEnabled);
            Assert.Contains(sensors.GetVisualDescendants().OfType<TextBlock>(), t => t.Text?.Contains("All six positions captured") == true);
            sensors.Close();
            vm.HoldInput(true);
            vm.Forward = 0.5;
            window.FindControl<Button>("ControlsItem")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var controls = Assert.Single(window.OwnedWindows.OfType<ControlsDialog>());
            Assert.Equal(0, vm.Forward);
            var controlLabels = controls.GetVisualDescendants().OfType<TextBlock>().Select(text => text.Text);
            Assert.Contains("Space", controlLabels);
            Assert.Contains("Right trigger", controlLabels);
            controls.FindControl<Button>("CloseControlsButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(window.OwnedWindows.OfType<ControlsDialog>());
            window.FindControl<Button>("AboutItem")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var about = Assert.Single(window.OwnedWindows.OfType<AboutDialog>());
            var buildVersion = typeof(MainWindow).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!;
            Assert.Equal($"Version {buildVersion.InformationalVersion.Split('+')[0]}",
                about.FindControl<SelectableTextBlock>("VersionText")!.Text);
            about.FindControl<Button>("CloseAboutButton")!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Empty(window.OwnedWindows.OfType<AboutDialog>());
            double defaultWidth = window.Width;
            double defaultHeight = window.Height;
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            AssertDashboardFits(window);
            window.Width = defaultWidth;
            window.Height = defaultHeight;
            AssertMovementPad(window, vm);
            var buoyancyControl = window.FindControl<Slider>("BuoyancyControl")!;
            Assert.Equal(0, buoyancyControl.Value);
            Assert.True(buoyancyControl.IsSnapToTickEnabled);
            Assert.False(buoyancyControl.IsDirectionReversed);
            buoyancyControl.Value = 1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1, vm.BuoyancyIndex);
            Assert.Equal(1, vm.BuoyancyPosition);
            buoyancyControl.Value = -1;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(2, vm.BuoyancyIndex);
            Assert.Equal(-1, vm.BuoyancyPosition);
            vm.ReleaseInput();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(0, buoyancyControl.Value);
            var throttleBounds = window.FindControl<Slider>("ThrottleControl")!.TranslatePoint(new Point(0, 0), window)!.Value;
            var buoyancyBounds = buoyancyControl.TranslatePoint(new Point(0, 0), window)!.Value;
            Assert.True(buoyancyBounds.X > throttleBounds.X);
            Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), text => text.Text?.Contains("Hold Space") == true);
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            AssertThemeSwitching(window);
            window.Width = defaultWidth;
            window.Height = defaultHeight;
            Wait(vm.ConnectAsync(), vm);
            Assert.Equal("Disconnect", vm.ConnectionButtonLabel);
            Assert.Same(vm.DisconnectCommand, vm.ConnectionButtonCommand);
            Until(() => vm.LinkFreshness == "CONFIRMED", vm);
            Until(() => vm.RadioStrength.Contains("RX", StringComparison.Ordinal), vm);
            var radioAttitudeView = window.GetVisualDescendants().OfType<SubmarineAttitude>().Single();
            Assert.Equal(vm.RadioStrength, radioAttitudeView.FindControl<TextBlock>("RadioStrengthOverlay")!.Text);
            var cameraPreview = window.GetVisualDescendants().OfType<CameraPreview>().Single();
            Until(() => cameraPreview.FindControl<Image>("Preview")!.Source != null, vm);
            Assert.Equal(1, cameraPreview.FindControl<ComboBox>("SizePicker")!.SelectedIndex);
            Assert.Equal(5m, cameraPreview.FindControl<NumericUpDown>("Interval")!.Value);
            Assert.True(cameraPreview.FindControl<Button>("RecordButton")!.IsEnabled);
            Assert.Equal(360, cameraPreview.FindControl<Border>("Frame")!.Width);
            Assert.Equal(300, cameraPreview.FindControl<Border>("Frame")!.Height);
            Assert.Null(window.FindControl<Button>("CameraButton"));
            Assert.Null(cameraPreview.FindControl<Button>("ExpandButton"));
            Assert.False(window.FindControl<Button>("LoadConfigItem")!.IsEnabled);
            Assert.Equal("Disarmed", vm.VehicleState);
            AssertDashboardFits(window);
            var attitudeScene = window.GetVisualDescendants().OfType<SubmarineScene>().Single();
            Until(() => vm.Depth.EndsWith("SIM", StringComparison.Ordinal) && attitudeScene.HasAttitude, vm);
            Assert.True(vm.HasAttitude);
            Assert.True(vm.HasDepth);
            Assert.Equal(2, vm.DepthMetres);
            Assert.InRange(vm.DepthIndicatorOffset, 141, 142);
            Assert.Equal(316, attitudeScene.Bounds.Height);
            Assert.True(attitudeScene.TopOverlayHeight > 0);
            Assert.Equal(vm.PitchAngle, attitudeScene.Pitch);
            Assert.Equal(90, attitudeScene.Heading);
            Assert.Equal("90 ° E SIM", vm.Heading);
            Assert.Equal("E", window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HeadingDirection")!.Text);
            Assert.Equal("90 ° SIM", window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Name == "HeadingDegrees")!.Text);
            var attitudeView = window.GetVisualDescendants().OfType<SubmarineAttitude>().Single();
            var simulateReturn = attitudeView.FindControl<CheckBox>("SimulateForwardObstacle")!;
            var returnDistance = attitudeView.FindControl<Slider>("SimulatedObstacleDistance")!;
            var returnBearing = attitudeView.FindControl<Slider>("SimulatedObstacleBearing")!;
            simulateReturn.IsChecked = true;
            returnDistance.Value = 6;
            returnBearing.Value = -30;
            Dispatcher.UIThread.RunJobs();
            Until(() => attitudeScene.ForwardObstacles.Count == 1 && attitudeScene.ForwardObstacles[0].BearingDegrees == -30, vm);
            Assert.True(attitudeScene.HasForwardRange);
            Assert.Single(attitudeScene.ForwardObstacles);
            Assert.Equal(6000, attitudeScene.ForwardObstacles[0].DistanceMillimetres);
            Assert.Equal(-30, attitudeScene.ForwardObstacles[0].BearingDegrees);
            Assert.True(attitudeScene.ForwardObstacles[0].IsSimulated);
            Assert.Contains("SIM", vm.ForwardRangeSummary);
            returnDistance.Value = 0.1;
            returnBearing.Value = 25;
            Dispatcher.UIThread.RunJobs();
            Until(() => attitudeScene.ForwardObstacles.Count == 1 && attitudeScene.ForwardObstacles[0].DistanceMillimetres == 100 && attitudeScene.ForwardObstacles[0].BearingDegrees == 25, vm);
            Assert.Equal(100, attitudeScene.ForwardObstacles[0].DistanceMillimetres);
            Assert.Equal(25, attitudeScene.ForwardObstacles[0].BearingDegrees);
            double initialPulse = attitudeScene.ObstaclePulse;
            Until(() => attitudeScene.ObstaclePulse != initialPulse, vm);
            AssertDashboardFits(window);
            simulateReturn.IsChecked = false;
            Dispatcher.UIThread.RunJobs();
            Until(() => attitudeScene.ForwardObstacles.Count == 0, vm);
            Assert.Empty(attitudeScene.ForwardObstacles);
            Assert.Contains("no reported return", vm.ForwardRangeSummary);
            var placeObject = attitudeView.FindControl<Button>("PlaceSimulatedObject")!;
            var clearObjects = attitudeView.FindControl<Button>("ClearSimulatedObjects")!;
            Assert.True(placeObject.Command!.CanExecute(null));
            placeObject.Command.Execute(null);
            Until(() => attitudeScene.ForwardObstacles.Count == 1, vm);
            Assert.Equal(100, attitudeScene.ForwardObstacles[0].DistanceMillimetres);
            clearObjects.Command!.Execute(null);
            Until(() => attitudeScene.ForwardObstacles.Count == 0, vm);
            Assert.Equal("18.25 °C SIM", vm.WaterTemperature);
            Assert.Equal("— mAh used", vm.BatteryUsage);
            window.FindControl<ComboBox>("ThemePicker")!.SelectedIndex = 6;
            Dispatcher.UIThread.RunJobs();
            Assert.True(attitudeScene.PixelArt);
            AssertDashboardFits(window);
            window.FindControl<ComboBox>("ThemePicker")!.SelectedIndex = 0;
            Assert.Equal(90, vm.HeadingAngle);
            Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Disarmed");
            vm.HoldInput(true);
            Until(() => vm.CanArm, vm);
            Assert.Equal(1000, vm.NeutralHoldProgress);
            Assert.Equal("Neutral input check complete", vm.NeutralHoldLabel);
            vm.UpdatePresentation();
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(1000, window.GetVisualDescendants().OfType<ProgressBar>().Single(p => p.Name == "NeutralHoldProgress").Value);
            Wait(vm.Request(MessageType.Arm), vm);
            Until(() => vm.VehicleState == "Armed", vm);
            vm.Forward = 0.5;
            vm.UpdatePresentation();
            Until(() => vm.MotorRpm != "0 RPM SIM", vm);
            var controlSub = window.FindControl<SubmarineSchematic>("ControlSubmarine")!;
            vm.Yaw = 0.5;
            vm.Dive = 0.5;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(vm.Yaw, controlSub.Rudder);
            Assert.Equal(vm.Dive, controlSub.DivePlane);
            Until(() => vm.PitchScreenAngle > 2 && vm.HeadingAngle > 91, vm);
            Until(() => attitudeScene.Pitch < -2 && attitudeScene.Heading > 91 && attitudeScene.Roll > 0, vm);
            Assert.Contains("starboard down", vm.RollLabel);
            vm.UpdateGamepadInput(new(0.5, 0, 0), GamepadButtons.Enable);
            vm.UpdateGamepadInput(new(0.5, 0, 0), GamepadButtons.ToggleThrottleLock);
            Assert.True(vm.IsThrottleLocked);
            vm.UpdateGamepadInput(new(0, -0.25, 0.25), GamepadButtons.TrimThrottleAhead);
            Assert.Equal(0.52, vm.Forward, 6);
            Assert.Equal(-0.25, vm.Yaw);
            Assert.Equal(0.25, vm.Dive);
            vm.UpdateGamepadInput(default, GamepadButtons.None);
            Assert.Equal(0.52, vm.Forward, 6);
            vm.UpdateGamepadInput(default, GamepadButtons.TrimThrottleReverse);
            Assert.Equal(0.5, vm.Forward, 6);
            vm.UpdateGamepadInput(default, GamepadButtons.ToggleThrottleLock);
            Assert.False(vm.IsThrottleLocked);
            Assert.Equal(0, vm.Forward);
            vm.UpdateGamepadInput(new(-0.5, 0, 0), GamepadButtons.ToggleThrottleLock);
            Assert.True(vm.IsThrottleLocked);
            vm.ReleaseInput();
            Assert.False(vm.IsThrottleLocked);
            Assert.Equal(0, vm.Forward);
            Until(() => vm.VehicleState == "CommandLossFailsafe", vm);
            AssertDashboardFits(window);
            Assert.False(vm.CanArm);
            Wait(vm.Request(MessageType.EmergencyStop), vm);
            Until(() => vm.VehicleState == "EmergencyStopLatched", vm);
            vm.DepthLimitCommand.Execute(null);
            Until(() => vm.DepthMetres >= 4.5, vm);
            Assert.Equal(308, vm.DepthIndicatorOffset);
            Assert.Equal(Color.Parse("#F14959"), Assert.IsType<SolidColorBrush>(vm.DepthWarningBrush).Color);
            vm.DepthSensorFaultCommand.Execute(null);
            Until(() => !vm.HasDepth, vm);
            Assert.Equal("— m", vm.Depth);
            vm.RestoreDepthCommand.Execute(null);
            Until(() => vm.HasDepth, vm);
            Wait(vm.DisconnectAsync(), vm);
            Assert.Equal("Connect", vm.ConnectionButtonLabel);
            Assert.True(window.FindControl<Button>("LoadConfigItem")!.IsEnabled);
            Assert.Equal("UNKNOWN", vm.VehicleState);
            Wait(vm.ConnectAsync(), vm);
            Until(() => vm.LinkFreshness == "CONFIRMED", vm);
            Assert.Equal("EmergencyStopLatched", vm.VehicleState);
            Until(() => vm.HasAttitude && attitudeScene.HasAttitude, vm);
            Assert.NotEqual("— °", vm.Heading);
            Assert.NotEqual("Pitch unavailable", vm.PitchLabel);
            Assert.Equal("EmergencyStopLatched", vm.VehicleState);
            Assert.False(vm.CanArm);
            Until(() => vm.ClearEmergencyLatchCommand.CanExecute(null), vm);
            vm.ClearEmergencyLatchCommand.Execute(null);
            Until(() => vm.VehicleState == "Disarmed", vm);
            Assert.False(vm.CanArm);
            Assert.False(vm.ClearEmergencyLatchCommand.CanExecute(null));
            Wait(vm.DisconnectAsync(), vm);
            Assert.Equal("— m", vm.Depth);
            Assert.False(vm.HasDepth);
            Assert.False(vm.HasAttitude);
            Assert.Equal("Roll unavailable", vm.RollLabel);
            Dispatcher.UIThread.RunJobs();
            Assert.False(attitudeScene.HasAttitude);
            Assert.False(attitudeScene.HasForwardRange);
            Until(() => attitudeScene.ForwardObstacles.Count == 0, vm);
            Assert.Empty(attitudeScene.ForwardObstacles);
            Assert.Contains("unavailable", vm.ForwardRangeSummary);
            var bad = new MainWindowViewModel(() => throw new ConfigurationException("invalid fixture"), TimeProvider.System);
            Assert.False(bad.ConnectCommand.CanExecute(null));
            Assert.Contains("Configuration error", bad.StatusMessage);
            Wait(bad.DisposeAsync().AsTask(), bad);
        }
        finally
        {
            Wait(vm.DisposeAsync().AsTask(), vm);
            window.Close();
            Dispatcher.UIThread.RunJobs();
        }
        AssertConfigurationPersistence();
    }

    /// <summary>
    /// Verifies fixed world compass orientation, nose-up pitch and bounded extreme poses.
    /// </summary>
    private static void AssertAttitudeProjection(MainWindow window)
    {
        var scene = window.GetVisualDescendants().OfType<SubmarineScene>().Single();
        double originalHeading = scene.Heading;
        double originalPitch = scene.Pitch;
        double originalRoll = scene.Roll;
        scene.SetCurrentValue(SubmarineScene.RollProperty, 0);
        scene.SetCurrentValue(SubmarineScene.PitchProperty, 0);
        scene.SetCurrentValue(SubmarineScene.HeadingProperty, 0);
        Point northBow = scene.ProjectBodyPoint(0, 0, 2.52);
        Point northStern = scene.ProjectBodyPoint(0, 0, -2.93);
        Assert.True(northBow.Y < northStern.Y);
        scene.SetCurrentValue(SubmarineScene.RollProperty, 30);
        Assert.True(scene.ProjectBodyPoint(1, 0, 0).Y > scene.ProjectBodyPoint(-1, 0, 0).Y);
        scene.SetCurrentValue(SubmarineScene.RollProperty, -30);
        Assert.True(scene.ProjectBodyPoint(1, 0, 0).Y < scene.ProjectBodyPoint(-1, 0, 0).Y);
        scene.SetCurrentValue(SubmarineScene.RollProperty, 0);
        Assert.True(scene.ProjectForwardObstacle(300, -45).X < scene.ProjectForwardObstacle(300, 45).X);
        scene.SetCurrentValue(SubmarineScene.HeadingProperty, 180);
        Assert.True(scene.ProjectBodyPoint(0, 0, 2.52).Y > scene.ProjectBodyPoint(0, 0, -2.93).Y);
        scene.SetCurrentValue(SubmarineScene.HeadingProperty, 90);
        Assert.True(scene.ProjectBodyPoint(0, 0, 2.52).X > scene.ProjectBodyPoint(0, 0, -2.93).X);
        Assert.Equal(scene.ProjectBodyPoint(0, 0, 5.92).X, scene.ProjectForwardObstacle(1000).X, 5);
        scene.SetCurrentValue(SubmarineScene.PitchProperty, 20);
        double noseUp = scene.ProjectBodyPoint(0, 0, 2.52).Y;
        scene.SetCurrentValue(SubmarineScene.RollProperty, 65);
        Assert.Equal(noseUp, scene.ProjectBodyPoint(0, 0, 2.52).Y, 4);
        scene.SetCurrentValue(SubmarineScene.RollProperty, originalRoll);
        scene.SetCurrentValue(SubmarineScene.PitchProperty, -20);
        Assert.True(noseUp < scene.ProjectBodyPoint(0, 0, 2.52).Y);
        scene.SetCurrentValue(SubmarineScene.HeadingProperty, 270);
        scene.SetCurrentValue(SubmarineScene.PitchProperty, 0);
        Assert.True(scene.ProjectBodyPoint(0, 0, 2.52).X < scene.ProjectBodyPoint(0, 0, -2.93).X);
        foreach (double heading in new[] { 0d, 90d, 180d, 270d, 360d })
        {
            foreach (double pitch in new[] { -90d, 0d, 90d })
            {
                scene.SetCurrentValue(SubmarineScene.HeadingProperty, heading);
                scene.SetCurrentValue(SubmarineScene.PitchProperty, pitch);
                foreach (double ahead in new[] { -2.93, 2.52 })
                {
                    Point end = scene.ProjectBodyPoint(0, 0, ahead);
                    Assert.InRange(end.X, 0, scene.Bounds.Width);
                    Assert.InRange(end.Y, 0, scene.Bounds.Height);
                    Point obstacle = scene.ProjectForwardObstacle(6000, 45);
                    Assert.InRange(obstacle.X, 0, scene.Bounds.Width);
                    Assert.InRange(obstacle.Y, 0, scene.Bounds.Height);
                }
            }
        }

        scene.SetCurrentValue(SubmarineScene.HeadingProperty, originalHeading);
        scene.SetCurrentValue(SubmarineScene.PitchProperty, originalPitch);
    }

    /// <summary>
    /// Checks pad axis signs, capture outside the disk, neutral release and keyboard reflection.
    /// </summary>
    private static void AssertMovementPad(MainWindow window, MainWindowViewModel vm)
    {
        window.UpdateLayout();
        var pad = window.FindControl<MovementPad>("MovementPad")!;
        var surface = pad.FindControl<Canvas>("InputSurface")!;
        var throttleControl = window.FindControl<Slider>("ThrottleControl")!;
        var neutralMark = window.FindControl<Border>("ThrottleNeutralMark")!;
        Assert.Equal(Orientation.Vertical, throttleControl.Orientation);
        Assert.False(throttleControl.IsDirectionReversed);
        Assert.Equal(pad.Bounds.Height, throttleControl.Bounds.Height);
        Assert.Equal(0.2, throttleControl.TickFrequency);
        Assert.Equal(TickPlacement.Outside, throttleControl.TickPlacement);
        Assert.Equal(neutralMark.Bounds.Center.Y, throttleControl.Bounds.Center.Y);
        throttleControl.Value = 0.5;
        Assert.Equal(0.5, vm.Forward);
        Assert.Equal("50%", window.FindControl<TextBlock>("ThrottleAheadPercentage")!.Text);
        Assert.Equal("0%", window.FindControl<TextBlock>("ThrottleReversePercentage")!.Text);
        Assert.True(neutralMark.Bounds.Width <= throttleControl.Bounds.Width);
        var diagonal = surface.TranslatePoint(new Point(179, 81), window)!.Value;
        vm.Forward = -0.25;
        window.MouseDown(diagonal, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Dive < 0);
        Assert.True(vm.Yaw > 0);
        Assert.Equal(1, Math.Sqrt(vm.Dive * vm.Dive + vm.Yaw * vm.Yaw), 3);
        Assert.Equal($"{Math.Max(-vm.Dive, 0):0%}", pad.FindControl<TextBlock>("PitchUpPercentage")!.Text);
        Assert.Equal($"{Math.Max(vm.Dive, 0):0%}", pad.FindControl<TextBlock>("PitchDownPercentage")!.Text);
        Assert.Equal($"{Math.Max(vm.Yaw, 0):0%}", pad.FindControl<TextBlock>("StarboardPercentage")!.Text);
        Assert.Equal($"{Math.Max(-vm.Yaw, 0):0%}", pad.FindControl<TextBlock>("PortPercentage")!.Text);
        var outside = surface.TranslatePoint(new Point(296, -36), window)!.Value;
        window.MouseMove(outside, RawInputModifiers.LeftMouseButton);
        Dispatcher.UIThread.RunJobs();
        Assert.True(vm.Dive < 0);
        Assert.True(vm.Yaw > 0);
        Assert.Equal(1, Math.Sqrt(vm.Dive * vm.Dive + vm.Yaw * vm.Yaw), 3);
        window.MouseUp(outside, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, vm.Dive);
        Assert.Equal(0, vm.Yaw);
        Assert.Equal(-0.25, vm.Forward);
        Assert.Equal("0%", window.FindControl<TextBlock>("ThrottleAheadPercentage")!.Text);
        Assert.Equal("25%", window.FindControl<TextBlock>("ThrottleReversePercentage")!.Text);
        window.KeyPress(Key.R, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyPress(Key.A, RawInputModifiers.None, PhysicalKey.None, null);
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0.5, pad.Dive);
        Assert.Equal(-0.5, pad.Yaw);
        Assert.Equal("50%", pad.FindControl<TextBlock>("PitchDownPercentage")!.Text);
        Assert.Equal("50%", pad.FindControl<TextBlock>("PortPercentage")!.Text);
        window.KeyRelease(Key.R, RawInputModifiers.None, PhysicalKey.None, null);
        window.KeyRelease(Key.A, RawInputModifiers.None, PhysicalKey.None, null);
        vm.ReleaseInput();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(0, pad.Dive);
        Assert.Equal(0, throttleControl.Value);
        Assert.Equal(0, pad.Yaw);
        IPointer? pointer = null;
        EventHandler<PointerPressedEventArgs> observe = (_, e) => pointer = e.Pointer;
        window.AddHandler(InputElement.PointerPressedEvent, observe, RoutingStrategies.Tunnel);
        window.MouseDown(diagonal, MouseButton.Left);
        window.RemoveHandler(InputElement.PointerPressedEvent, observe);
        Assert.NotNull(pointer);
        var replacementCapture = window.FindControl<Slider>("ThrottleControl")!;
        pointer.Capture(replacementCapture);
        Dispatcher.UIThread.RunJobs();
        Assert.Same(replacementCapture, pointer.Captured);
        Assert.Equal(0, vm.Dive);
        Assert.Equal(0, vm.Yaw);
        pointer.Capture(null);
        window.MouseUp(diagonal, MouseButton.Left);
    }

    /// <summary>
    /// Checks visible panel and button bounds without relying on a scrolling viewport.
    /// </summary>
    private static void AssertDashboardFits(MainWindow window)
    {
        window.UpdateLayout();
        foreach (string name in new[] { "AttitudePanel", "ControlPanel" })
        {
            var panel = window.FindControl<Border>(name)!;
            var position = panel.TranslatePoint(new Point(0, 0), window)!.Value;
            Assert.True(position.Y + panel.Bounds.Height <= window.ClientSize.Height + 1,
                $"{name} extends below the visible window.");
            Assert.True(panel.Child!.DesiredSize.Height + panel.Padding.Top + panel.Padding.Bottom <= panel.Bounds.Height + 1,
                $"{name} content exceeds the available panel height.");
            Assert.True(panel.Child.DesiredSize.Width + panel.Padding.Left + panel.Padding.Right <= panel.Bounds.Width + 1,
                $"{name} content exceeds the available panel width.");
        }

        var controls = window.FindControl<Border>("ControlPanel")!;
        var frames = controls.GetVisualDescendants().OfType<PixelConsole>()
            .OrderBy(frame => frame.Bounds.X).ToArray();
        Assert.Equal(2, frames.Length);
        var telemetryReadouts = window.GetVisualDescendants().OfType<TelemetryReadouts>().ToArray();
        Assert.Equal(2, telemetryReadouts.Length);
        Assert.All(telemetryReadouts, readouts => Assert.True(readouts.Bounds.Height < 25));
        var attitudeView = Assert.Single(window.GetVisualDescendants().OfType<SubmarineAttitude>());
        var attitudeViewport = attitudeView.FindControl<Grid>("AttitudeViewport")!;
        var attitudeTelemetry = attitudeView.FindControl<TelemetryReadouts>("TelemetryOverlay")!;
        var attitudeTelemetryPosition = attitudeTelemetry.TranslatePoint(default, attitudeViewport)!.Value;
        Assert.InRange(attitudeTelemetryPosition.Y, 0, 10);
        foreach (var (name, frame) in new[] { ("MovementControlBox", frames[0]), ("BuoyancyControlBox", frames[1]) })
        {
            var box = window.FindControl<Border>(name)!;
            var origin = box.TranslatePoint(default, frame)!.Value;
            Assert.InRange(origin.X, 0, frame.Bounds.Width - box.Bounds.Width);
            Assert.InRange(origin.Y, 32, frame.Bounds.Height - box.Bounds.Height - 32);
        }

        var guide = window.FindControl<Border>("ControlGuide")!;
        Assert.Null(guide.Background);
        var schematic = Assert.Single(controls.GetVisualDescendants().OfType<SubmarineSchematic>());
        Assert.Equal(!guide.IsVisible, schematic.IsVisible);
        if (!guide.IsVisible)
        {
            var instrumentPanel = window.FindControl<Grid>("SubmarineInstrumentPanel")!;
            var schematicTelemetry = window.FindControl<TelemetryReadouts>("SchematicTelemetry")!;
            var schematicGauge = window.FindControl<PixelDepthGauge>("SchematicDepthGauge")!;
            var schematicStatus = window.FindControl<TextBlock>("SchematicVehicleStatus")!;
            var schematicDetails = window.FindControl<StackPanel>("SchematicVehicleDetails")!;
            var telemetryPosition = schematicTelemetry.TranslatePoint(default, instrumentPanel)!.Value;
            var statusPosition = schematicStatus.TranslatePoint(default, instrumentPanel)!.Value;
            var schematicPosition = schematic.TranslatePoint(default, instrumentPanel)!.Value;
            var gaugePosition = schematicGauge.TranslatePoint(default, instrumentPanel)!.Value;
            var detailsPosition = schematicDetails.TranslatePoint(default, instrumentPanel)!.Value;
            Assert.True(telemetryPosition.Y + schematicTelemetry.Bounds.Height <= schematicPosition.Y);
            Assert.True(telemetryPosition.Y + schematicTelemetry.Bounds.Height <= statusPosition.Y);
            Assert.True(statusPosition.Y + schematicStatus.Bounds.Height <= schematicPosition.Y);
            Assert.True(schematicPosition.Y + schematic.Bounds.Height <= detailsPosition.Y);
            Assert.Equal(schematicPosition.X + schematic.Bounds.Width, gaugePosition.X, 1);
            Assert.InRange(Math.Abs(schematicGauge.Bounds.Height - schematic.Bounds.Height), 0, 1);
            Assert.Equal(44, schematicGauge.Bounds.Width);

            var cameraPreview = attitudeView.FindControl<CameraPreview>("CameraPreview")!;
            var cameraFrame = cameraPreview.FindControl<Border>("Frame")!;
            var forwardReturns = attitudeView.FindControl<StackPanel>("ForwardReturnsOverlay")!;
            var cameraBounds = new Rect(cameraFrame.TranslatePoint(default, attitudeViewport)!.Value,
                cameraFrame.Bounds.Size);
            var forwardBounds = new Rect(forwardReturns.TranslatePoint(default, attitudeViewport)!.Value,
                forwardReturns.Bounds.Size);
            Assert.True(cameraBounds.Right <= forwardBounds.Left || cameraBounds.Left >= forwardBounds.Right ||
                        cameraBounds.Bottom <= forwardBounds.Top || cameraBounds.Top >= forwardBounds.Bottom);
        }

        if (guide.IsVisible)
        {
            Assert.True(guide.Bounds.Left >= frames[0].Bounds.Right);
            Assert.True(guide.Bounds.Right <= frames[1].Bounds.Left);
        }

        foreach (var button in controls.GetVisualDescendants().OfType<Button>())
        {
            var position = button.TranslatePoint(new Point(0, 0), controls)!.Value;
            Assert.True(position.Y + button.Bounds.Height <= controls.Bounds.Height - controls.Padding.Bottom + 1,
                $"{button.Content} bottom {position.Y + button.Bounds.Height} exceeds control panel content bottom {controls.Bounds.Height - controls.Padding.Bottom}; window height {window.ClientSize.Height}.");
        }

        Assert.Empty(window.GetVisualDescendants().OfType<ScrollViewer>());
    }

    private static void AssertConfigurationLoading(MainWindow window, MainWindowViewModel vm)
    {
        Assert.True(window.FindControl<Button>("LoadConfigItem")!.IsEnabled);
        Assert.False(vm.ConnectCommand.CanExecute(null));
        Assert.Contains("Load a YAML configuration", vm.StatusMessage);

        string path = Path.GetTempFileName();
        try
        {
            File.WriteAllText(path, "schema_version: 2");
            vm.LoadConfiguration(path);
            Assert.Contains("Unsupported schema_version", vm.StatusMessage);
            Assert.False(vm.ConnectCommand.CanExecute(null));

            File.WriteAllText(path, "transport: serial\nport: /dev/legacy\nexpected_vehicle_id: '01010101010101010101010101010101'");
            vm.LoadConfiguration(path);
            Assert.False(vm.ConnectCommand.CanExecute(null));
            Assert.False(vm.IsSimulation);
            Assert.DoesNotContain("/dev/legacy", vm.StatusMessage);
            Assert.Null(vm.SelectedSerialPort);
            Assert.Equal(["/dev/ttyACM0", "/dev/ttyUSB0"], vm.SerialPorts);
            Assert.True(window.FindControl<ComboBox>("SerialPortPicker")!.IsVisible);
            Assert.True(window.FindControl<Button>("RefreshSerialPortsButton")!.IsVisible);
            Assert.True(window.FindControl<Button>("ConnectionButton")!.IsVisible);
            Assert.False(window.FindControl<Border>("StationMenuPanel")!.IsVisible);
            Assert.Equal("Connect", vm.ConnectionButtonLabel);
            Assert.Same(vm.ConnectCommand, vm.ConnectionButtonCommand);
            vm.SelectedSerialPort = "/dev/ttyUSB0";
            Assert.True(vm.ConnectCommand.CanExecute(null));
            Assert.Contains("/dev/ttyUSB0", vm.StatusMessage);

            File.WriteAllText(path, "transport: simulator\ndead_zone: 0.01\ninput_freshness_ms: 100");
            vm.HoldInput(true);
            vm.Forward = 0.5;
            vm.LoadConfiguration(path);
            Assert.Equal(0, vm.Forward);
            Assert.True(vm.IsSimulation);
            Assert.Equal(ConnectionState.Disconnected, vm.Connection);
            Assert.Contains(Path.GetFileName(path), vm.StatusMessage);

            File.WriteAllText(path, "transport: unsupported");
            vm.LoadConfiguration(path);
            Assert.Contains("Configuration error", vm.StatusMessage);
            Assert.True(vm.IsSimulation);
            Assert.True(vm.ConnectCommand.CanExecute(null));
        }
        finally
        {
            File.Delete(path);
        }
    }

    private static void AssertConfigurationPersistence()
    {
        var directory = Directory.CreateTempSubdirectory();
        var preference = Path.Combine(directory.FullName, "last-yaml");
        var first = Path.Combine(directory.FullName, "first.yaml");
        var second = Path.Combine(directory.FullName, "second.yaml");
        var invalid = Path.Combine(directory.FullName, "invalid.yaml");
        try
        {
            File.WriteAllText(first, "transport: simulator");
            File.WriteAllText(second, "transport: simulator");
            File.WriteAllText(invalid, "schema_version: 2");
            WithStation(new MainWindowViewModel(preference, []), station =>
            {
                station.LoadConfiguration(first);
                station.LoadConfiguration(invalid);
                Assert.Equal(first, File.ReadAllText(preference));
            });
            WithStation(new MainWindowViewModel(preference, []), station =>
            {
                Assert.Contains("Active config: first.yaml", station.StatusMessage);
                Assert.Equal(ConnectionState.Disconnected, station.Connection);
                Assert.True(station.ConnectCommand.CanExecute(null));
            });
            WithStation(new MainWindowViewModel(preference, ["--config", second]), station =>
            {
                Assert.Contains("Active config: second.yaml", station.StatusMessage);
                Assert.Equal(second, File.ReadAllText(preference));
            });
            File.Delete(second);
            WithStation(new MainWindowViewModel(preference, []), station =>
            {
                Assert.Contains("Configuration error", station.StatusMessage);
                Assert.False(station.ConnectCommand.CanExecute(null));
            });

            var themePreference = Path.Combine(directory.FullName, "last-theme");
            var window = new MainWindow(themePreference);
            window.FindControl<ComboBox>("ThemePicker")!.SelectedIndex = 2;
            Assert.Equal("amber-crt", File.ReadAllText(themePreference));
            window.Close();

            var reopened = new MainWindow(themePreference);
            Assert.Equal(2, reopened.FindControl<ComboBox>("ThemePicker")!.SelectedIndex);
            Assert.Equal(StationThemes.Amber, Application.Current!.RequestedThemeVariant);
            reopened.FindControl<ComboBox>("ThemePicker")!.SelectedIndex = 6;
            Assert.Equal("pixel-art", File.ReadAllText(themePreference));
            reopened.Close();

            reopened = new MainWindow(themePreference);
            Assert.Equal(6, reopened.FindControl<ComboBox>("ThemePicker")!.SelectedIndex);
            Assert.Equal(StationThemes.PixelArt, Application.Current!.RequestedThemeVariant);
            reopened.FindControl<ComboBox>("ThemePicker")!.SelectedIndex = 0;
            Assert.Equal("modern", File.ReadAllText(themePreference));
            reopened.Close();
        }
        finally
        {
            directory.Delete(recursive: true);
        }

        static void WithStation(MainWindowViewModel station, Action<MainWindowViewModel> check)
        {
            try
            {
                check(station);
            }
            finally
            {
                Wait(station.DisposeAsync().AsTask(), station);
            }
        }
    }

    private static void AssertThemeSwitching(MainWindow window)
    {
        var picker = window.FindControl<ComboBox>("ThemePicker")!;
        var scene = window.GetVisualDescendants().OfType<SubmarineScene>().Single();
        var title = window.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Text == "BAJOLS");
        var originalFont = title.FontFamily;
        var icon = window.FindControl<Image>("StationIcon")!;
        var modernIcon = icon.Source;
        var icons = new HashSet<IImage>();

        foreach (var (index, variant, label, background, phosphor) in new[]
        {
            (1, StationThemes.Green, "Green CRT", "#09130E", "#83F49C"),
            (2, StationThemes.Amber, "Amber CRT", "#171006", "#FFC36A"),
            (3, StationThemes.Blue, "Blue CRT", "#070E1D", "#7CC6FF"),
            (4, StationThemes.DeepSea, "Deep Sea", "#082026", "Transparent"),
            (5, StationThemes.Dusk, "Dusk", "#191521", "Transparent"),
            (6, StationThemes.PixelArt, "Pixel Art", "#101824", "Transparent"),
            (0, ThemeVariant.Dark, "Modern", "#101820", "Transparent")
        })
        {
            picker.SelectedIndex = index;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(label, picker.SelectedItem);
            Assert.Same(window.FindResource(variant, "StationDisplay"), picker.Background);
            var image = Assert.IsType<DrawingImage>(icon.Source);
            Assert.True(icons.Add(image));
            Assert.Equal(new Size(72, 36), image.Size);
            Assert.Same(window.FindResource(variant, "StationIconImage"), image);
            Assert.Equal(variant, window.ActualThemeVariant);
            Assert.Equal(Color.Parse(background), Assert.IsAssignableFrom<ISolidColorBrush>(window.Background).Color);
            Assert.Equal(Color.Parse(phosphor), scene.Phosphor!.Color);
            AssertDialogThemes(window, Color.Parse(background), title.FontFamily);
            Assert.Equal(variant == StationThemes.PixelArt, scene.PixelArt);
            if (phosphor == "Transparent" && !scene.PixelArt)
            {
                Assert.Equal(originalFont, title.FontFamily);
            }
            else
            {
                Assert.Contains("Mono", title.FontFamily.Name);
            }

            AssertDashboardFits(window);
        }

        Assert.Same(modernIcon, icon.Source);
    }

    /// <summary>Verifies that both setup dialogs resolve the selected station palette and font.</summary>
    private static void AssertDialogThemes(MainWindow owner, Color background, FontFamily font)
    {
        using var gamepad = new Gamepad();
        foreach (Window dialog in new Window[] { new SensorCalibrationDialog("test"), new GamepadCalibrationDialog(gamepad, (_, _) => { }), new MegaProvisioningDialog() })
        {
            var completed = dialog.ShowDialog(owner);
            try
            {
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(owner.ActualThemeVariant, dialog.ActualThemeVariant);
                Assert.Equal(background, Assert.IsAssignableFrom<ISolidColorBrush>(dialog.Background).Color);
                Assert.Equal(font, dialog.FontFamily);
                if (dialog is SensorCalibrationDialog)
                {
                    var progress = Assert.Single(dialog.GetVisualDescendants().OfType<ProgressBar>());
                    Assert.Equal(owner.FindResource(owner.ActualThemeVariant, "StationAccent"), progress.Foreground);
                    Assert.Equal(owner.FindResource(owner.ActualThemeVariant, "StationPanel"), progress.Background);
                }
            }
            finally
            {
                dialog.Close();
            }

            Assert.True(completed.IsCompletedSuccessfully);
        }
    }

    /// <summary>
    /// Pumps the headless UI until an asynchronous dashboard operation finishes and then observes its result.
    /// </summary>
    private static void Wait(Task task, MainWindowViewModel vm)
    {
        Until(() => task.IsCompleted, vm);
        task.GetAwaiter().GetResult();
    }

    /// <summary>
    /// Pumps presentation updates until a dashboard condition holds or its bounded test deadline expires.
    /// </summary>
    private static void Until(Func<bool> predicate, MainWindowViewModel vm)
    {
        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (!predicate())
        {
            TestContext.Current.CancellationToken.ThrowIfCancellationRequested();
            if (DateTime.UtcNow > deadline)
            {
                throw new TimeoutException($"Dashboard condition timed out: {vm.StatusMessage}; {vm.Qualification}");
            }

            Dispatcher.UIThread.RunJobs();
            vm.UpdatePresentation();
            Thread.Sleep(10);
        }

        Dispatcher.UIThread.RunJobs();
    }
}
