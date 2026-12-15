using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Bajols.GroundStation.ViewModels;

namespace Bajols.GroundStation.Views;

internal partial class CameraDialog : Window
{
    private readonly MainWindowViewModel station;
    private ReadOnlyMemory<byte> shown;
    private Bitmap? bitmap;

    internal CameraDialog(MainWindowViewModel model)
    {
        InitializeComponent();
        station = model;
        SizePicker.ItemsSource = new[] { "160 × 120", "320 × 240", "640 × 480" };
        SizePicker.SelectedIndex = model.CameraSize;
        Interval.Value = model.CameraInterval;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) =>
        {
            timer.Stop();
            bitmap?.Dispose();
        };
        Refresh();
        timer.Start();
    }

    private void ApplySettings(object? sender, RoutedEventArgs e)
    {
        if (Interval.Value is decimal value && SizePicker.SelectedIndex >= 0)
        {
            int seconds = Math.Clamp((int)Math.Round(value), 1, 300);
            Interval.Value = seconds;
            station.ConfigureCamera((byte)SizePicker.SelectedIndex, seconds);
        }
    }

    private void ToggleRecording(object? sender, RoutedEventArgs e)
    {
        if (station.Camera is not { } camera)
        {
            return;
        }
        if (camera.View.Recording)
        {
            camera.StopRecording();
        }
        else
        {
            string pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrEmpty(pictures))
            {
                pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            }

            camera.Record(Path.Combine(pictures, "BAJOLS", station.IsSimulation ? "Simulator" : "Dives"));
        }

        Refresh();
    }

    private void Refresh()
    {
        var state = station.Camera?.View;
        SourceLabel.Text = station.IsSimulation ? "Simulated camera" : "Dive camera";
        RecordButton.IsEnabled = state?.Available == true;
        RecordButton.Content = state?.Recording == true ? "Stop recording" : "Record dive";
        Progress.Text = state?.Status ?? "Disconnected";
        Archive.Text = state?.Error ?? (state?.Folder == null
            ? "Recording saves new JPEGs until stopped or disconnected."
            : $"{(state.Recording ? "Recording" : "Stopped")} · {state.Saved} saved · {state.Folder}");
        Age.Text = state?.Received is { } time ? $"Received {(DateTimeOffset.UtcNow - time).TotalSeconds:F0}s ago" : "";
        var jpeg = state?.Jpeg ?? default;
        if (!shown.Equals(jpeg))
        {
            shown = jpeg;
            Preview.Source = null;
            bitmap?.Dispose();
            bitmap = null;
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
                    // A corrupt shot must not close the dashboard.
                }
            }
        }

        Placeholder.Text = bitmap != null ? "" : !jpeg.IsEmpty ? "Could not decode JPEG" :
            state == null ? "Connect to a camera-equipped vehicle or the simulator" :
            state.Available ? "Waiting for the first photo" : "No camera advertised by the vehicle";
    }
}
