using Bajols.GroundStation;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Verifies the platform-specific serial ports exposed to the connection selector.</summary>
public sealed class SerialPortDiscoveryTests
{
    /// <summary>Linux exposes only the requested USB and ACM device paths.</summary>
    [Fact]
    public void Linux_only_exposes_ttyusb_and_ttyacm_devices()
    {
        string[] ports =
        [
            "/dev/ttyUSB0",
            "/dev/ttyACM1",
            "/dev/ttyS0",
            "/dev/serial/by-id/vehicle",
            "COM3"
        ];

        Assert.Equal(
            ["/dev/ttyACM1", "/dev/ttyUSB0"],
            SerialPortDiscovery.Filter(ports, SerialPortPlatform.Linux));
    }

    /// <summary>Windows exposes only COM device names.</summary>
    [Fact]
    public void Windows_only_exposes_com_ports()
    {
        string[] ports = ["COM3", "com10", "/dev/ttyUSB0", "LPT1"];

        Assert.Equal(
            ["com10", "COM3"],
            SerialPortDiscovery.Filter(ports, SerialPortPlatform.Windows));
    }

    /// <summary>Unsupported platforms expose no selectable serial devices.</summary>
    [Fact]
    public void Unsupported_platform_exposes_no_ports()
    {
        Assert.Empty(SerialPortDiscovery.Filter(["COM3", "/dev/ttyACM0"], SerialPortPlatform.Unsupported));
    }
}
