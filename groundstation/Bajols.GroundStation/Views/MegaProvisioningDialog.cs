using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using Bajols.Configuration;

namespace Bajols.GroundStation.Views;

/// <summary>Reviews Mega EEPROM before authorizing provisioning.</summary>
internal sealed class MegaProvisioningDialog : Window
{
    /// <summary>The USB serial port of the Uno running ArduinoISP.</summary>
    private readonly TextBox programmerPort = new() { PlaceholderText = "/dev/ttyACM0 or COM3" };

    /// <summary>Reads and reviews the connected target.</summary>
    private readonly Button review = new() { Content = "Read EEPROM" };

    /// <summary>Commits the reviewed identity after selecting a backup folder.</summary>
    private readonly Button program = new() { Content = "Provision Mega…", IsEnabled = false };

    private readonly CheckBox startFresh = new()
    {
        Content = new TextBlock
        {
            Text = "Start fresh and replace the existing identity and journal",
            TextWrapping = TextWrapping.Wrap
        },
        IsVisible = false
    };

    /// <summary>Reports the checked identity and transaction status.</summary>
    private readonly TextBlock status = new() { TextWrapping = TextWrapping.Wrap };

    private readonly TextBox vehiclePort = new() { PlaceholderText = "/dev/ttyACM1 or COM4" };
    private readonly Button saveYaml = new() { Content = "Generate YAML" };
    private readonly TextBlock yamlStatus = new() { TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel yamlOptions = new() { IsVisible = false, Spacing = 8 };
    private (string Output, string VehicleId)? provisioned;

    /// <summary>The current read-only review, discarded on a port edit or write attempt.</summary>
    private MegaProvisioning.Preparation? preparation;

    /// <summary>Prevents duplicate requests and closing during serial operations.</summary>
    private bool busy;

    /// <summary>Creates the modal provisioning workflow.</summary>
    public MegaProvisioningDialog()
    {
        Classes.Add("station-dialog");
        Title = "Provision Mega 2560";
        Width = 600;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        yamlOptions.Children.Add(new TextBlock { Text = "Vehicle runtime serial port (used by the ground station)" });
        yamlOptions.Children.Add(vehiclePort);
        yamlOptions.Children.Add(saveYaml);
        yamlOptions.Children.Add(yamlStatus);
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "Use a classic Uno running ArduinoISP and a new Mega or one running the read-only vehicle firmware. Unplug both boards and disconnect the Mega’s external and actuator power before wiring.",
                    TextWrapping = TextWrapping.Wrap
                },
                new Grid
                {
                    ColumnDefinitions = new ColumnDefinitions("*,*"),
                    Children =
                    {
                        new TextBlock { Text = "Uno (ArduinoISP)\nD10\nD11 (MOSI)\nD12 (MISO)\nD13 (SCK)\n5V\nGND" },
                        new TextBlock
                        {
                            [Grid.ColumnProperty] = 1,
                            Text = "Mega (main ICSP header)\nRESET\nMOSI (D51)\nMISO (D50)\nSCK (D52)\n5V\nGND"
                        }
                    }
                },
                new TextBlock
                {
                    Text = "Use the ICSP header near the center of the Mega. Once wired, plug in only the Uno’s USB cable. The Uno supplies 5 V to the bare Mega.",
                    TextWrapping = TextWrapping.Wrap
                },
                new TextBlock { Text = "Uno programmer USB port" },
                programmerPort,
                startFresh,
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { review, program }
                },
                status,
                yamlOptions
            }
        };
        review.Click += async (_, _) => await ReviewAsync();
        program.Click += async (_, _) => await ProgramAsync();
        saveYaml.Click += (_, _) => SaveYaml();
        startFresh.IsCheckedChanged += (_, _) => SetBusy(busy);
        programmerPort.TextChanged += (_, _) =>
        {
            preparation = null;
            startFresh.IsChecked = false;
            SetBusy(busy);
            status.Text = "";
        };
        Closing += (_, args) => args.Cancel = busy;
    }

    /// <summary>Reads the target and displays the proposed identity for approval.</summary>
    private async Task ReviewAsync()
    {
        if (string.IsNullOrWhiteSpace(programmerPort.Text))
        {
            status.Text = "Enter the Uno programmer’s USB port.";
            return;
        }

        string port = programmerPort.Text.Trim();
        preparation = null;
        startFresh.IsChecked = false;
        provisioned = null;
        yamlOptions.IsVisible = false;
        vehiclePort.Text = "";
        yamlStatus.Text = "";
        saveYaml.IsEnabled = true;
        SetBusy(true, "Reading the Mega’s EEPROM…");
        try
        {
            var result = await Task.Run(() => MegaProvisioning.Prepare(port));
            preparation = result;
            string windowStatus = result.HasOccupiedWindow
                ? "EEPROM bytes 0–191 contain data. Starting fresh saves a full backup, replaces the journal, and assigns a new vehicle ID. Update the ground station to use the new ID."
                : "EEPROM bytes 0–191 are erased. Select Provision Mega to save a backup and write the initial journal.";
            status.Text = $"{windowStatus}\nNew vehicle ID: {Convert.ToHexString(result.VehicleId)}";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            status.Text = $"Could not read EEPROM. {failure.Message}";
        }
        finally
        {
            SetBusy(false);
        }
    }

    /// <summary>Selects a service-record destination and programs the reviewed image.</summary>
    private async Task ProgramAsync()
    {
        bool replaceExistingJournal = startFresh.IsChecked == true;
        if (preparation is not { } reviewed || (reviewed.HasOccupiedWindow && !replaceExistingJournal))
        {
            return;
        }

        SetBusy(true);
        string? backupPath = null;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = "Select a folder for the Mega EEPROM backup and manifest"
            });
            if (folders.Count == 0)
            {
                return;
            }

            using var folder = folders[0];
            if (folder.TryGetLocalPath() is not { } parent)
            {
                status.Text = "Select a local folder for the EEPROM backup.";
                return;
            }

            preparation = null;
            startFresh.IsChecked = false;
            string id = Convert.ToHexString(reviewed.VehicleId);
            backupPath = Path.Combine(parent, $"mega-{id}");
            status.Text = "Programming and verifying EEPROM…";
            string output = await Task.Run(() => MegaProvisioning.Program(reviewed, parent, replaceExistingJournal));
            provisioned = (output, id);
            yamlOptions.IsVisible = true;
            status.Text = $"Provisioned and verified. Emergency latch is set.\nVehicle ID: {id}\nBackup and manifest: {output}";
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or TimeoutException)
        {
            status.Text = $"Provisioning did not complete. {failure.Message}";
            if (backupPath is not null && File.Exists(Path.Combine(backupPath, "eeprom-before.bin")))
            {
                status.Text += $"\nOriginal EEPROM backup: {backupPath}";
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void SaveYaml()
    {
        if (provisioned is not { } vehicle)
        {
            return;
        }

        try
        {
            string path = MegaProvisioning.SaveStationYaml(vehicle.Output, vehicle.VehicleId, vehiclePort.Text ?? "");
            yamlStatus.Text = $"Saved {path}. Open it using Load YAML…";
            saveYaml.IsEnabled = false;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ConfigurationException)
        {
            yamlStatus.Text = $"Could not save YAML. {failure.Message}";
        }
    }

    /// <summary>Updates the operation controls without losing review state.</summary>
    private void SetBusy(bool operating, string? message = null)
    {
        busy = operating;
        programmerPort.IsEnabled = !operating;
        review.IsEnabled = !operating;
        startFresh.IsVisible = preparation?.HasOccupiedWindow == true;
        startFresh.IsEnabled = !operating;
        program.Content = startFresh.IsVisible ? "Reprovision Mega…" : "Provision Mega…";
        program.IsEnabled = !operating && preparation is not null &&
            (!startFresh.IsVisible || startFresh.IsChecked == true);
        if (message is not null)
        {
            status.Text = message;
        }
    }
}
