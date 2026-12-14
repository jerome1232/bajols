using System.IO.Ports;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace Bajols.GroundStation.Views;

internal sealed class SensorCalibrationDialog : Window
{
    private enum Mode { Idle, Gyro, Faces, Compass, Saving, Planning, Downloading, Review }
    private Mode mode;
    private readonly ImuCalibration calibration = new();
    private readonly TextBox port = new() { Width = 240 };
    private readonly Button open = new() { Content = "Open USB" };
    private readonly Button gyro = new() { Content = "Gyroscope" };
    private readonly Button faces = new() { Content = "Six positions" };
    private readonly Button compass = new() { Content = "Full 3D" };
    private readonly Button level = new() { Content = "Level" };
    private readonly Button plan = new() { Content = "Record on battery…" };
    private readonly Button download = new() { Content = "Download recording" };
    private readonly TextBlock coverage = new() { TextWrapping = TextWrapping.Wrap };
    private bool planned;
    private readonly Button mapAxes = new() { Content = "Map axes" };
    private readonly TextBlock axisInfo = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button finish = new() { Content = "Finish compass" };
    private readonly Button reset = new() { Content = "Stage defaults" };
    private readonly CheckBox reverse = new() { Content = "Reverse compass direction" };
    private readonly NumericUpDown offset = new()
    {
        Minimum = 0, Maximum = 359, Increment = 1, Value = 0, FormatString = "0",
        Width = 106, ClipValueToMinMax = true
    };
    private readonly Button resetAlignment = new() { Content = "Reset alignment" };
    private readonly BowCompass dial = new();
    private readonly TextBlock beforeLabel = new();
    private readonly TextBlock preview = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button markLevel = new() { Content = "Mark level" };
    private readonly Button clearLevel = new() { Content = "Clear reference" };
    private readonly TextBlock tiltValues = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock tiltChange = new() { TextWrapping = TextWrapping.Wrap };
    private double? levelHeading;
    private Vector3 lastAccel, lastField;
    private bool syncingAlignment;
    private readonly Button save = new() { Content = "Save to EEPROM" };
    private readonly Button cancel = new() { Content = "Cancel capture" };
    private readonly TextBlock device = new(), live = new(), settings = new();
    private readonly TextBlock hint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel positions = new() { Spacing = 6 };
    private readonly Button[] choices = new Button[6];
    private readonly TextBlock remaining = new() { TextWrapping = TextWrapping.Wrap };
    private readonly ProgressBar progress = new() { Height = 8 };
    private readonly CancellationTokenSource closing = new();
    private readonly FieldPlot plot;
    private string? pending;
    private string original = "";
    private bool ready, magnetic;
    private long lastSample, saveStarted;
    private int sensor;
    private string diagnostic = "";

    public SensorCalibrationDialog(string? configuredPort)
    {
        Classes.Add("station-dialog");
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Title = "Sensor calibration";
        Width = 740;
        Height = 790;
        MinWidth = 600;
        plot = new(calibration) { Height = 190 };
        plot.ActualThemeVariantChanged += (_, _) => plot.InvalidateVisual();
        progress.Bind(ProgressBar.ForegroundProperty, progress.GetResourceObservable("StationAccent"));
        progress.Bind(ProgressBar.BackgroundProperty, progress.GetResourceObservable("StationPanel"));
        hint.Bind(TextBlock.ForegroundProperty, hint.GetResourceObservable("StationNotice"));
        beforeLabel.Bind(TextBlock.ForegroundProperty, beforeLabel.GetResourceObservable("StationNotice"));
        preview.Bind(TextBlock.ForegroundProperty, preview.GetResourceObservable("StationAccent"));
        tiltChange.Bind(TextBlock.ForegroundProperty, tiltChange.GetResourceObservable("StationAccent"));
        remaining.Bind(TextBlock.ForegroundProperty, remaining.GetResourceObservable("StationMuted"));
        port.Text = string.IsNullOrWhiteSpace(configuredPort)
            ? SerialPort.GetPortNames().FirstOrDefault(p => p.Contains("ACM")) ?? ""
            : configuredPort;
        for (int i = 0; i < choices.Length; i++)
        {
            int face = i;
            choices[i] = new Button { MinWidth = 150 };
            choices[i].Click += (_, _) =>
            {
                calibration.Select(face);
                hint.Text = calibration.Guidance;
                progress.Value = 0;
                UpdateButtons();
            };
        }
        positions.Children.Add(new TextBlock { Text = "Set the hull in position, then select it below. Hold still for two seconds. Select again to retake.", TextWrapping = TextWrapping.Wrap });
        for (int i = 0; i < 3; i++)
        {
            int pair = i;
            var clear = new Button { Content = "Clear pair" };
            clear.Click += (_, _) =>
            {
                calibration.ClearPair(pair);
                hint.Text = calibration.Guidance;
                progress.Value = 0;
                UpdateButtons();
            };
            positions.Children.Add(Row(choices[2 * i], choices[2 * i + 1], clear));
        }
        var alignment = new StackPanel
        {
            Spacing = 6, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            Children =
            {
                new TextBlock { Text = "Compass alignment", FontWeight = FontWeight.SemiBold },
                preview, beforeLabel, reverse,
                Row(new TextBlock { Text = "Bow offset (°)", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, offset),
                resetAlignment
            }
        };
        Grid.SetColumn(alignment, 1);
        Content = new ScrollViewer
        {
            Content = new StackPanel
            {
                Margin = new Thickness(22), Spacing = 12,
                Children =
                {
                    new TextBlock { Text = "Mega 2560  /  Sensor calibration", FontSize = 22 },
                    new TextBlock { Text = "Disconnect actuator power. Open the Mega USB port and keep the hull still.", TextWrapping = TextWrapping.Wrap },
                    Row(port, open, device),
                    new TextBlock { Text = "Sensor readings before mounting correction" },
                    live, Row(gyro, faces, cancel),
                    Row(new TextBlock { Text = "Compass", VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center }, level, compass, finish),
                    Row(plan, download, mapAxes), axisInfo, positions, hint, progress, remaining, coverage, plot,
                    new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), ColumnSpacing = 20, Children = { dial, alignment } },
                    new TextBlock { Text = "Compass tilt check", FontWeight = FontWeight.SemiBold },
                    new TextBlock
                    {
                        Text = "Hold upright and level, then mark the heading. Pitch or roll without turning the bow. Hold still at each angle. Heading change should stay near 0°.",
                        TextWrapping = TextWrapping.Wrap
                    },
                    Row(markLevel, clearLevel), tiltChange, tiltValues,
                    settings, Row(reset, save),
                    new TextBlock { Text = "Closing discards unsaved changes. Hold still for startup gyro calibration after closing.", TextWrapping = TextWrapping.Wrap }
                }
            }
        };
        markLevel.Click += (_, _) =>
        {
            levelHeading = dial.Heading;
            UpdateButtons();
        };
        clearLevel.Click += (_, _) =>
        {
            levelHeading = null;
            UpdateButtons();
        };
        open.Click += async (_, _) => await Connect();
        gyro.Click += (_, _) => Start(Mode.Gyro);
        faces.Click += (_, _) => Start(Mode.Faces);
        compass.Click += (_, _) => Start(Mode.Compass);
        mapAxes.Click += (_, _) =>
        {
            calibration.BeginMapping();
            mode = Mode.Compass;
            hint.Text = calibration.Guidance;
            RefreshPlot();
            UpdateButtons();
        };
        level.Click += (_, _) => Start(Mode.Compass, true);
        plan.Click += async (_, _) =>
        {
            var pickLevel = new Button { Content = "Level" };
            var pickFull = new Button { Content = "Full 3D" };
            var back = new Button { Content = "Cancel", IsCancel = true };
            var dialog = new Window
            {
                Title = "Battery compass recording", Width = 510, SizeToContent = SizeToContent.Height,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Content = new StackPanel
                {
                    Margin = new Thickness(20), Spacing = 14,
                    Children =
                    {
                        new TextBlock { Text = "This replaces the last recording. Active calibration stays unchanged.", TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Disconnect actuator power. After confirmation, unplug USB and power up the Mega on battery. If already powered, reset it once.", TextWrapping = TextWrapping.Wrap },
                        new TextBlock { Text = "Slow blink for 5 seconds, then fast blink for 60 seconds. Rotate level or through all axes. Wait for a steady L LED before reconnecting USB.", TextWrapping = TextWrapping.Wrap },
                        Row(pickLevel, pickFull, back)
                    }
                }
            };
            dialog.Classes.Add("station-dialog");
            pickLevel.Click += (_, _) => dialog.Close(2);
            pickFull.Click += (_, _) => dialog.Close(3);
            back.Click += (_, _) => dialog.Close(0);
            int dimensions = await dialog.ShowDialog<int>(this);
            if (dimensions is 2 or 3 && plan.IsEnabled)
            {
                Request(Mode.Planning, $"RECORD{dimensions}");
            }
        };
        download.Click += (_, _) => Request(Mode.Downloading, "DOWNLOAD");
        cancel.Click += (_, _) => Stop("Capture canceled. Previous settings retained.");
        finish.Click += (_, _) =>
        {
            if (calibration.FinishCompass())
            {
                if (calibration.Mapping)
                {
                    SyncAlignment();
                    Stop(calibration.Guidance);
                    progress.Value = 100;
                }
                else
                {
                    Complete();
                }
            }
            else if (calibration.Mapping)
            {
                mode = Mode.Review;
                hint.Text = calibration.Guidance + " Cancel to restart.";
                UpdateButtons();
            }
            else
            {
                hint.Text = calibration.Level
                    ? "Uneven field or excessive tilt. Cancel and repeat level, away from magnetic interference."
                    : "More coverage needed. Rotate each axis through a full turn away from magnetic interference.";
            }
        };
        reverse.IsCheckedChanged += (_, _) => StageAlignment();
        offset.ValueChanged += (_, _) => StageAlignment();
        resetAlignment.Click += (_, _) =>
        {
            calibration.Align(false, 0);
            SyncAlignment();
            Stop("Compass alignment reset staged. Other calibration settings retained.");
        };
        reset.Click += (_, _) =>
        {
            calibration.Load(new string('0', calibration.WireBytes * 2));
            SyncAlignment();
            Stop("Defaults staged. Save to apply.");
        };
        save.Click += (_, _) =>
        {
            Request(Mode.Saving, calibration.Command());
        };
        Closed += (_, _) => closing.Cancel();
        UpdateButtons();
    }

    private void SyncAlignment()
    {
        levelHeading = null;
        syncingAlignment = true;
        reverse.IsChecked = calibration.Reverse;
        offset.Value = calibration.BowOffset;
        syncingAlignment = false;
    }

    private void StageAlignment()
    {
        if (syncingAlignment || !ready || mode != Mode.Idle)
        {
            return;
        }
        levelHeading = null;
        if (offset.Value is decimal degrees && degrees == decimal.Truncate(degrees) && degrees is >= 0 and <= 359)
        {
            calibration.Align(reverse.IsChecked == true, (int)degrees);
            hint.Text = "Preview only. Save to EEPROM to apply the alignment.";
        }
        else
        {
            hint.Text = "Enter a whole number from 0 to 359.";
        }
        UpdateButtons();
    }

    private static StackPanel Row(params Control[] items)
    {
        var row = new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 8 };
        foreach (var item in items)
        {
            row.Children.Add(item);
        }

        return row;
    }

    private void Request(Mode next, string command)
    {
        mode = next;
        saveStarted = Environment.TickCount64;
        Interlocked.Exchange(ref pending, command);
        hint.Text = next switch
        {
            Mode.Planning => "Preparing next boot…",
            Mode.Downloading => "Reading compass recording…",
            _ => "Verifying EEPROM…"
        };
        UpdateButtons();
    }

    private async Task Connect()
    {
        diagnostic = "";
        planned = false;
        pending = null;
        open.IsEnabled = port.IsEnabled = false;
        hint.Text = "Waiting for the Mega to restart…";
        string name = port.Text?.Trim() ?? "";
        try
        {
            await Task.Run(() => RunUsb(name, closing.Token));
            if (planned)
            {
                open.IsEnabled = port.IsEnabled = true;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or TimeoutException or FormatException or OverflowException)
        {
            ready = magnetic = false;
            device.Text = live.Text = settings.Text = "";
            open.IsEnabled = port.IsEnabled = true;
            Stop(ex.Message + " Check USB and reopen the port.");
        }
    }

    private void RunUsb(string name, CancellationToken token)
    {
        using var usb = new SerialPort(name, 115200) { ReadTimeout = 1200, WriteTimeout = 300, DtrEnable = true };
        usb.Open();
        if (token.WaitHandle.WaitOne(1800))
        {
            return;
        }

        usb.DiscardInBuffer();
        byte[] hello = [0xff, .. "BAJOLS-IMU1\n"u8];
        usb.Write(hello, 0, hello.Length);
        long start = Environment.TickCount64;
        lastSample = start;
        try
        {
            while (!token.IsCancellationRequested)
            {
                string line;
                try { line = usb.ReadLine().Trim(); }
                catch (TimeoutException) { line = ""; }
                Dispatcher.UIThread.Invoke(() =>
                {
                    if (token.IsCancellationRequested)
                    {
                        return;
                    }

                    Receive(line);
                    long now = Environment.TickCount64;
                    if (mode is Mode.Saving or Mode.Planning or Mode.Downloading && now - saveStarted > 4000)
                    {
                        throw new TimeoutException("Request unconfirmed. Reconnect to check the board.");
                    }

                    if (now - lastSample > (ready ? 1000 : 5000))
                    {
                        throw new TimeoutException(diagnostic.Length > 0 ? diagnostic : "No MPU samples. Check firmware, wiring and sensor address.");
                    }
                });
                if (planned)
                {
                    return;
                }
                if (Interlocked.Exchange(ref pending, null) is string command)
                {
                    // Leave space in the Mega's 64-byte RX ring while it services I²C.
                    if (command.Length > 40)
                    {
                        usb.Write(command[..40]);
                        Thread.Sleep(30);
                        command = command[40..];
                    }
                    usb.WriteLine(command);
                }
            }
        }
        finally
        {
            if (!planned)
            {
                usb.WriteLine("EXIT");
            }
        }
    }

    internal void Receive(string line)
    {
        var fields = line.Split(' ');
        diagnostic = fields[0] switch
        {
            "ADDRESS" when fields.Length == 2 => $"MPU detected at alternate address 0x{fields[1]}. Check AD0.",
            "CONFIG" => "MPU detected but I²C setup failed.",
            "READ" => "MPU detected but motion read failed. Check I²C connections.",
            "ID" when diagnostic.Length == 0 => "MPU identification failed. Check power, SDA and SCL.",
            _ => diagnostic
        };
        if (line == "PLANNED" && mode == Mode.Planning)
        {
            planned = true;
            ready = magnetic = false;
            device.Text = live.Text = "";
            Stop("Ready. Unplug USB and start the Mega on battery. Rotate during fast blinking. When L stays on, reconnect, open USB and download the recording.");
            return;
        }
        if (mode == Mode.Downloading && fields[0] == "LOG")
        {
            calibration.ImportCompass(line);
            mode = Mode.Review;
            hint.Text = calibration.CanFinish ? "Review the recording, then choose Finish compass to stage offsets." :
                "Insufficient coverage. Cancel and repeat the recording.";
            RefreshPlot();
            UpdateButtons();
            return;
        }
        if (line is "ERROR" or "NOLOG" or "LOGMISMATCH")
        {
            Stop(line switch
            {
                "NOLOG" => "No complete recording found.",
                "LOGMISMATCH" => "Sensor or saved calibration changed since recording. Repeat capture.",
                _ => "Request rejected. Check sensor readings and firmware."
            });
            return;
        }
        if (fields.Length == 3 && fields[0] == "SET")
        {
            sensor = int.Parse(fields[1]);
            ready = false;
            magnetic = false;
            device.Text = sensor switch { 112 => "MPU-6500", 113 => "MPU-9250", _ => "Searching for MPU…" };
            bool saving = mode == Mode.Saving;
            bool matches = calibration.Command()[1..^4] == fields[2];
            if (fields[2].Length is 48 or 64)
            {
                throw new FormatException("Update the Mega firmware for compass alignment.");
            }
            calibration.Load(fields[2]);
            SyncAlignment();
            original = calibration.Command();
            Stop(saving ? (matches ? "Saved and verified." : "Verification failed. Settings reloaded.") : "Select a calibration.");
            return;
        }
        if (fields.Length is not (8 or 11) || fields[0] != "IMU" || sensor == 0 || fields[1] != sensor.ToString())
        {
            return;
        }

        Vector3 Read(int i) => new(int.Parse(fields[i]), int.Parse(fields[i + 1]), int.Parse(fields[i + 2]));
        Vector3 a = Read(2), g = Read(5), m = fields.Length == 11 ? Read(8) : default;
        long now = Environment.TickCount64;
        if (ready && now - lastSample > 300 && mode is Mode.Gyro or Mode.Faces)
        {
            calibration.ResetHold();
        }

        diagnostic = "";
        lastSample = now;
        ready = true;
        magnetic = fields.Length == 11;
        lastAccel = a;
        lastField = m;
        live.Text = $"Acceleration (g)  {a / 1000:F3}     Gyro (°/s)  {g / 1000:F2}\n" +
            (magnetic ? $"Compass (µT)  {m / 10:F1}" : "Compass unavailable");
        if (mode is Mode.Gyro or Mode.Faces)
        {
            bool gyroOnly = mode == Mode.Gyro;
            if (calibration.Capture(a, g, gyroOnly))
            {
                Complete();
            }
            else
            {
                hint.Text = calibration.Guidance;
                progress.Value = gyroOnly ? calibration.Count : calibration.Count * 100.0 / ImuCalibration.SamplesPerFace;
            }
        }
        else if (mode == Mode.Compass)
        {
            if (!magnetic)
            {
                hint.Text = "Waiting for a fresh compass sample.";
            }
            else if (calibration.Mapping)
            {
                calibration.AddOrientation(a, m);
                RefreshPlot();
                hint.Text = calibration.Cloud.Count >= 3000 ? "Capture full. Finish or cancel and retry." : calibration.Guidance;
            }
            else if (calibration.Level && !calibration.IsLevel(a))
            {
                hint.Text = "Paused. Return the hull to level and turn slowly.";
            }
            else
            {
                calibration.AddField(m);
                RefreshPlot();
                if (calibration.Cloud.Count >= 3000)
                {
                    hint.Text = "Capture full. Finish or cancel and retry.";
                }
                else if (!calibration.CanFinish)
                {
                    hint.Text = CompassInstructions;
                }
                else if (calibration.Level)
                {
                    hint.Text = "Full circle covered. Choose Finish compass.";
                }
            }
        }
        UpdateButtons();
    }

    private string CompassInstructions => calibration.Level ?
        "Keep level. Turn 180° each way from the same starting point. Fill the circle in either direction." :
        "Rotate slowly around all three axes. Collect at least 200 samples, then choose Finish compass.";

    private void RefreshPlot()
    {
        int count = calibration.Cloud.Count;
        coverage.Text = calibration.Level ?
            $"Level · {calibration.Coverage * 15}° / 360° covered · {count} samples (minimum {calibration.MinimumSamples})" :
            $"Full 3D · {count} samples (minimum {calibration.MinimumSamples})";
        progress.Value = 100 * Math.Min(calibration.Level ? calibration.Coverage / (double)ImuCalibration.Sectors : 1,
            count / (double)calibration.MinimumSamples);
        plot.InvalidateVisual();
    }

    private void Start(Mode next, bool horizontal = false)
    {
        calibration.BeginCompass(horizontal);
        if (next == Mode.Compass)
        {
            RefreshPlot();
        }
        plot.InvalidateVisual();
        mode = next;
        progress.Value = 0;
        hint.Text = next switch
        {
            Mode.Compass => CompassInstructions,
            Mode.Faces => "Choose the current hull position to start.",
            _ => "Hold still…"
        };
        UpdateButtons();
    }

    private void Complete()
    {
        string result = mode == Mode.Faces ? "All six positions captured." : "Capture complete.";
        Stop(result + (original == calibration.Command() ? " Settings unchanged." : " Save to apply the staged settings."));
        progress.Value = 100;
    }

    private void Stop(string message)
    {
        mode = Mode.Idle;
        hint.Text = message;
        progress.Value = 0;
        plot.InvalidateVisual();
        UpdateButtons();
    }

    private void UpdateButtons()
    {
        positions.IsVisible = remaining.IsVisible = mode == Mode.Faces;
        if (remaining.IsVisible)
        {
            for (int i = 0; i < choices.Length; i++)
            {
                string marker = calibration.Selected == i ? "● " : calibration.Captured(i) ? "✓ " : "";
                choices[i].Content = marker + ImuCalibration.Orientations[i];
            }
            remaining.Text = calibration.CompletedFaces == 6 ? "Six holds recorded · Correction required" :
                $"{calibration.CompletedFaces} / 6 captured · Any order";
        }
        plot.IsVisible = coverage.IsVisible = mode is Mode.Compass or Mode.Review || calibration.Cloud.Count > 0;
        bool idle = ready && mode == Mode.Idle;
        gyro.IsEnabled = faces.IsEnabled = reset.IsEnabled = idle;
        compass.IsEnabled = level.IsEnabled = idle && magnetic;
        bool supportsAxes = calibration.WireBytes == ImuCalibration.PayloadBytes;
        mapAxes.IsEnabled = idle && magnetic && supportsAxes;
        axisInfo.Text = !supportsAxes ? "Update Mega firmware to map compass axes." :
            $"Magnetic axes {calibration.AxisLabel} · Before Map axes, hold level facing magnetic north. Use USB throughout.";
        finish.IsEnabled = calibration.CanFinish && (mode == Mode.Compass || (mode == Mode.Review && !calibration.Mapping));
        cancel.IsEnabled = mode is Mode.Compass or Mode.Review or Mode.Faces or Mode.Gyro;
        reverse.IsEnabled = offset.IsEnabled = resetAlignment.IsEnabled = idle;
        bool validOffset = offset.Value == calibration.BowOffset;
        double? bearing = ready && magnetic && validOffset ? calibration.MagneticHeading(lastAccel, lastField) : null;
        double? heading = bearing is double raw ? calibration.CorrectHeading(raw) : null;
        dial.Update(bearing, heading);
        UpdateTiltCheck(idle, heading);
        preview.Text = !ready ? "Open USB for live bow direction." :
            !validOffset ? "Enter a whole offset from 0 to 359°." :
            heading is double bow ? $"Bow {Math.Round(bow, 1) % 360:000.0}° magnetic" :
            "Waiting for a stable compass reading.";
        beforeLabel.Text = bearing is double value ? $"○ Before alignment {Math.Round(value, 1) % 360:000.0}°" : "";
        save.IsEnabled = idle && validOffset && calibration.Command() != original;
        plan.IsEnabled = idle && magnetic && !save.IsEnabled;
        download.IsEnabled = idle && !save.IsEnabled;
        settings.Text = ready ? calibration.Summary : "";
    }

    private void UpdateTiltCheck(bool idle, double? heading)
    {
        if (!idle)
        {
            levelHeading = null;
        }
        Vector3 gravity = calibration.HullAcceleration(lastAccel);
        markLevel.IsEnabled = idle && heading.HasValue && gravity.Z > 0 && calibration.IsLevel(lastAccel);
        clearLevel.IsEnabled = levelHeading.HasValue;
        tiltChange.Text = levelHeading is double start && heading is double current
            ? $"Level {start:000.0}°   Now {current:000.0}°   Change {DiagnosticsDialog.Change(current, start):+0.0;-0.0;0}°"
            : !idle ? "Open USB and finish any active capture to check tilt."
            : !heading.HasValue ? "Waiting for a valid tilt-compensated heading."
            : "Mark a level heading to measure the change.";

        if (!ready || !magnetic)
        {
            tiltValues.Text = "Magnetic axes unavailable.";
            return;
        }

        Vector3 raw = lastField / 10;
        Vector3 hull = calibration.HullField(lastField) / 10;
        const double degrees = 180 / Math.PI;
        double pitch = Math.Atan2(gravity.X, Math.Sqrt(gravity.Y * gravity.Y + gravity.Z * gravity.Z)) * degrees;
        double roll = Math.Atan2(gravity.Y, gravity.Z) * degrees;
        string tilt = Math.Abs(gravity.Length() - 1000) > 120 || Math.Abs(pitch) >= 89.9
            ? "Hold still with the bow away from vertical."
            : $"Pitch {pitch:+0.0;-0.0;0}°   Roll {roll:+0.0;-0.0;0}°";
        tiltValues.Text = $"{tilt}   Field {hull.Length():F1} µT\n" +
            $"Raw (µT)   X {raw.X:F1}   Y {raw.Y:F1}   Z {raw.Z:F1}\n" +
            $"Corrected (µT)   Bow {hull.X:F1}   Port {hull.Y:F1}   Up {hull.Z:F1}";
    }

    private sealed class FieldPlot(ImuCalibration capture) : Control
    {
        public override void Render(DrawingContext context)
        {
            double x = Bounds.Width / 2, y = Bounds.Height / 2;
            var background = (IBrush)this.FindResource(ActualThemeVariant, "StationDisplay")!;
            var near = (IBrush)this.FindResource(ActualThemeVariant, "StationAccent")!;
            var far = (IBrush)this.FindResource(ActualThemeVariant, "StationOutline")!;
            context.FillRectangle(background, new Rect(Bounds.Size));
            var points = capture.Cloud;
            if (capture.Level)
            {
                double radius = Math.Min(x, y) - 13;
                context.DrawEllipse(null, new Pen(far), new Point(x, y), radius, radius);
                for (int i = 0; i < ImuCalibration.Sectors; i++)
                {
                    double t = Math.Tau * i / ImuCalibration.Sectors;
                    context.DrawEllipse(far, null, new Point(x + (radius + 6) * Math.Sin(t), y - (radius + 6) * Math.Cos(t)), 2, 2);
                }
                if (capture.Radius > 0)
                {
                    foreach (var point in points)
                    {
                        var d = (new Vector2(point.X, point.Y) - capture.CircleCenter) / capture.Radius;
                        if (d.Length() < 1.4f)
                        {
                            context.DrawEllipse(near, null, new Point(x + d.Y * radius, y - d.X * radius), 2, 2);
                        }
                    }
                }
                return;
            }
            if (points.Count == 0)
            {
                return;
            }

            Vector3 low = points.Aggregate(Vector3.Min), high = points.Aggregate(Vector3.Max);
            Vector3 center = (low + high) / 2;
            float scale = 155 / Math.Max(300, (high - low).Length());
            var rotation = Matrix4x4.CreateRotationZ(points.Count * .012f) * Matrix4x4.CreateRotationX(.6f);
            foreach (var point in points)
            {
                var p = Vector3.Transform((point - center) * scale, rotation);
                context.DrawEllipse(p.Z > 0 ? near : far, null,
                    new Point(x + p.X, y - p.Y), 2, 2);
            }
        }
    }
}
