using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Bajols.GroundStation.ViewModels;

namespace Bajols.GroundStation.Views;

internal partial class DiagnosticsDialog : Window
{
    private readonly MainWindowViewModel station;
    private (double Compass, double Gyro)? start;

    internal DiagnosticsDialog(MainWindowViewModel model)
    {
        InitializeComponent();
        station = model;
        Refresh();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        timer.Tick += (_, _) => Refresh();
        Closed += (_, _) => timer.Stop();
        timer.Start();
    }

    private void MarkStart(object? sender, RoutedEventArgs e)
    {
        start = station.TurnReadings;
        Refresh();
    }

    internal static double Change(double current, double reference) => (current - reference + 540) % 360 - 180;

    private void Refresh()
    {
        DataContext = station.Diagnostics;
        var sample = station.TurnReadings;
        MarkTurn.IsEnabled = sample.HasValue;
        if (sample is not { } now)
        {
            start = null;
            TurnValues.Text = "Waiting for fresh magnetic heading and gyro yaw.";
            TurnResult.Text = "";
            return;
        }

        TurnValues.Text = $"Magnetic heading {now.Compass:0.0}°   ·   Relative yaw {now.Gyro:0.0}°";
        if (start is not { } origin)
        {
            TurnResult.Text = "The gyro starts at zero. Compare the two changes after turning.";
            return;
        }

        double compass = Change(now.Compass, origin.Compass);
        double gyro = Change(now.Gyro, origin.Gyro);
        TurnResult.Text = $"Compass {compass:+0.0;-0.0;0}°   ·   Gyro {gyro:+0.0;-0.0;0}°";
    }

    private void CloseDialog(object? sender, RoutedEventArgs e) => Close();
}
