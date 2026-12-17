using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Bajols.GroundStation.ViewModels;

namespace Bajols.GroundStation.Views;

internal partial class CameraPreview : UserControl
{
    private readonly DispatcherTimer refreshTimer;
    private MainWindowViewModel? settingsStation;
    private ReadOnlyMemory<byte> shown;
    private Bitmap? bitmap;
    private bool jpegDecodeFailed;

    public CameraPreview()
    {
        InitializeComponent();
        SizePicker.ItemsSource = new[] { "160 × 120", "320 × 240", "640 × 480" };
        refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        refreshTimer.Tick += (_, _) => Refresh();
        DataContextChanged += (_, _) => Refresh();
        AttachedToVisualTree += (_, _) =>
        {
            Refresh();
            refreshTimer.Start();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            refreshTimer.Stop();
            bitmap?.Dispose();
            bitmap = null;
            Preview.Source = null;
            shown = default;
        };
        Refresh();
    }

    private void ToggleSettings(object? sender, RoutedEventArgs e) =>
        SettingsPanel.IsVisible = !SettingsPanel.IsVisible;

    private void ApplySettings(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel station &&
            Interval.Value is decimal value && SizePicker.SelectedIndex >= 0)
        {
            int seconds = Math.Clamp((int)Math.Round(value), 1, 300);
            Interval.Value = seconds;
            station.ConfigureCamera((byte)SizePicker.SelectedIndex, seconds);
            SettingsPanel.IsVisible = false;
        }
    }

    private void CancelSettings(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowViewModel station)
        {
            SizePicker.SelectedIndex = station.CameraSize;
            Interval.Value = station.CameraInterval;
        }

        SettingsPanel.IsVisible = false;
    }

    private void ToggleRecording(object? sender, RoutedEventArgs e) =>
        (DataContext as MainWindowViewModel)?.ToggleCameraRecording();

    private void Refresh()
    {
        var station = DataContext as MainWindowViewModel;
        if (!ReferenceEquals(station, settingsStation))
        {
            settingsStation = station;
            if (station is not null)
            {
                SizePicker.SelectedIndex = station.CameraSize;
                Interval.Value = station.CameraInterval;
            }
        }

        var state = station?.Camera?.View;
        RecordButton.IsEnabled = state?.Available == true;
        RecordButton.Content = state?.Recording == true ? "STOP" : "REC";
        Progress.Text = state?.Status ?? "Disconnected";
        Age.Text = state?.Received is { } time
            ? $"{(DateTimeOffset.UtcNow - time).TotalSeconds:F0}s"
            : "";
        Archive.Text = state?.Error ?? (state?.Folder == null
            ? state?.Recording == true ? "Recording JPEGs" : "JPEG preview"
            : $"{state.Saved} saved · {Path.GetFileName(state.Folder)}");

        var jpeg = state?.Jpeg ?? default;
        if (!shown.Equals(jpeg))
        {
            shown = jpeg;
            Preview.Source = null;
            bitmap?.Dispose();
            bitmap = null;
            jpegDecodeFailed = false;
            if (!jpeg.IsEmpty)
            {
                try
                {
                    using var stream = new MemoryStream(jpeg.ToArray());
                    bitmap = new Bitmap(stream);
                    Preview.Source = bitmap;
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or InvalidOperationException)
                {
                    jpegDecodeFailed = true;
                }
            }

        }

        if (jpegDecodeFailed)
        {
            Archive.Text = "Could not decode JPEG";
        }

        ToolTip.SetTip(Archive, state?.Folder);
        Placeholder.Text = bitmap != null ? "" : !jpeg.IsEmpty ? "Could not decode JPEG" :
            state == null ? "Connect to a camera-equipped vehicle or the simulator" :
            state.Available ? "Waiting for the first photo" : "No camera advertised by the vehicle";
    }
}
