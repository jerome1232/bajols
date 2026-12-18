using System.IO.Ports;

namespace Bajols.GroundStation;

internal enum SerialPortPlatform
{
    Unsupported,
    Linux,
    Windows
}

internal static class SerialPortDiscovery
{
    public static IReadOnlyList<string> GetSelectablePorts()
    {
        SerialPortPlatform platform = OperatingSystem.IsLinux() ? SerialPortPlatform.Linux :
            OperatingSystem.IsWindows() ? SerialPortPlatform.Windows : SerialPortPlatform.Unsupported;
        return Filter(SerialPort.GetPortNames(), platform);
    }

    internal static IReadOnlyList<string> Filter(IEnumerable<string> names, SerialPortPlatform platform)
    {
        StringComparison comparison = platform == SerialPortPlatform.Windows
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

        return names
            .Where(name => platform switch
            {
                SerialPortPlatform.Linux => name.StartsWith("/dev/ttyUSB", comparison) ||
                    name.StartsWith("/dev/ttyACM", comparison),
                SerialPortPlatform.Windows => name.StartsWith("COM", comparison),
                _ => false
            })
            .Distinct(platform == SerialPortPlatform.Windows ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }
}
