using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Bajols.Input;

namespace Bajols.GroundStation.Views;

internal sealed class GamepadCalibrationDialog : Window
{
    private readonly Gamepad gamepad;
    private readonly Action<string, GamepadCalibration> saveProfile;
    private readonly TextBlock instructions = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button capture = new() { Content = "Measure center", IsEnabled = false };
    private readonly Button save = new() { Content = "Save calibration", IsEnabled = false };
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromMilliseconds(25) };
    private readonly (short Min, short Max)[] rest = new (short, short)[3];
    private readonly (short Min, short Max)[] travel = new (short, short)[3];
    private GamepadAxes? latest;
    private int centerSamples;
    private bool measuring;

    public GamepadCalibrationDialog(Gamepad gamepad, Action<string, GamepadCalibration> saveProfile)
    {
        this.gamepad = gamepad;
        this.saveProfile = saveProfile;
        Classes.Add("station-dialog");
        Title = "Gamepad calibration";
        Width = 460;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        CanResize = false;

        var cancel = new Button { Content = "Cancel", IsCancel = true };
        cancel.Click += (_, _) => Close();
        capture.Click += (_, _) =>
        {
            if (latest is { } axes)
            {
                Reset(axes);
                measuring = true;
                capture.IsEnabled = false;
                instructions.Text = "Keep both sticks released while their centers are measured.";
            }
        };
        save.Click += (_, _) => Save();
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 16,
            Children =
            {
                instructions,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { capture, save, cancel }
                }
            }
        };

        timer.Tick += (_, _) => Poll();
        Activated += (_, _) =>
        {
            Poll();
            timer.Start();
        };
        Deactivated += (_, _) =>
        {
            timer.Stop();
            latest = null;
            Reset(null);
        };
        Closed += (_, _) => timer.Stop();
    }

    private void Poll()
    {
        GamepadAxes? current = gamepad.PollAxes();
        if (current is null || current.Value.Attachment != latest?.Attachment)
        {
            Reset(current);
        }

        latest = current;
        if (current is not { } axes || !measuring)
        {
            return;
        }

        const int samplesAtRest = 40;
        if (centerSamples < samplesAtRest)
        {
            Record(rest, axes);
            if (++centerSamples == samplesAtRest)
            {
                instructions.Text = "Move the right stick fully left, right, up and down. Then move the left stick fully up and down.";
                capture.Content = "Start over";
                capture.IsEnabled = true;
            }
            return;
        }

        Record(travel, axes);
        save.IsEnabled = BuildProfile().IsValid;
    }

    private void Reset(GamepadAxes? axes)
    {
        Array.Fill(rest, (short.MaxValue, short.MinValue));
        Array.Fill(travel, (short.MaxValue, short.MinValue));
        centerSamples = 0;
        measuring = false;
        capture.Content = "Measure center";
        capture.IsEnabled = axes.HasValue;
        save.IsEnabled = false;
        instructions.Text = axes.HasValue
            ? "Release both sticks and select Measure center."
            : "Connect an SDL-mapped gamepad to start calibration.";
    }

    private static void Record((short Min, short Max)[] bounds, GamepadAxes axes)
    {
        ReadOnlySpan<short> values = [axes.Yaw, axes.Pitch, axes.Throttle];
        for (int i = 0; i < bounds.Length; i++)
        {
            bounds[i] = (Math.Min(bounds[i].Min, values[i]), Math.Max(bounds[i].Max, values[i]));
        }
    }

    private GamepadCalibration BuildProfile()
    {
        GamepadAxisCalibration Axis(int i) =>
            GamepadAxisCalibration.Measure(travel[i].Min, travel[i].Max, rest[i].Min, rest[i].Max);

        return new(Axis(0), Axis(1), Axis(2));
    }

    private void Save()
    {
        Poll();
        if (!save.IsEnabled || latest is not { } axes)
        {
            return;
        }

        try
        {
            saveProfile(axes.ControllerId, BuildProfile());
            Close();
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            instructions.Text = $"Could not save calibration. {failure.Message}";
        }
    }
}
