using System.Buffers.Binary;
using System.IO.Ports;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Bajols.Configuration;
using Bajols.Protocol;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Bajols.GroundStation;

/// <summary>Initial EEPROM provisioning through a classic Uno running ArduinoISP.</summary>
internal static class MegaProvisioning
{
    /// <summary>Physical EEPROM size of the ATmega2560.</summary>
    private const int EepromSize = 4096;

    /// <summary>Size of one BCP journal record.</summary>
    private const int RecordSize = 32;

    /// <summary>Size of the initial journal at EEPROM base zero.</summary>
    private const int WindowSize = 192;

    /// <summary>STK500v1 end-of-command marker.</summary>
    private const byte EndOfPacket = 0x20;

    /// <summary>STK500v1 response start marker.</summary>
    private const byte InSync = 0x14;

    /// <summary>STK500v1 success response marker.</summary>
    private const byte Ok = 0x10;

    /// <summary>A reviewed device snapshot and its proposed new identity.</summary>
    /// <param name="Port">USB serial port of the Uno programmer.</param>
    /// <param name="Original">Full EEPROM snapshot taken during review.</param>
    /// <param name="VehicleId">New vehicle identity in wire-byte order.</param>
    internal sealed record Preparation(string Port, byte[] Original, byte[] VehicleId)
    {
        public bool HasOccupiedWindow => Original.AsSpan(0, WindowSize).ContainsAnyExcept((byte)0xFF);
    }

    /// <summary>Saves a loadable station configuration for the verified vehicle.</summary>
    public static string SaveStationYaml(string output, string vehicleId)
    {
        var configuration = new StationConfiguration
        {
            Transport = "serial",
            ExpectedVehicleId = vehicleId
        };
        configuration.Validate();
        var serializer = new SerializerBuilder()
            .WithNamingConvention(UnderscoredNamingConvention.Instance)
            .WithQuotingNecessaryStrings()
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull)
            .Build();
        var path = Path.Combine(output, "vehicle.yaml");
        SaveNew(path, Encoding.UTF8.GetBytes(serializer.Serialize(configuration)));
        return path;
    }

    /// <summary>Reads the target and proposes a new identity.</summary>
    public static Preparation Prepare(string portName)
    {
        var original = WithProgrammer(portName, ReadEeprom);
        return new Preparation(portName, original, Guid.NewGuid().ToByteArray(bigEndian: true));
    }

    /// <summary>Saves a backup, writes the reviewed journal, and verifies all EEPROM bytes.</summary>
    public static string Program(Preparation preparation, string outputParent, bool replaceExistingJournal = false)
    {
        bool occupied = preparation.HasOccupiedWindow;
        if (occupied && !replaceExistingJournal)
        {
            throw new InvalidOperationException("Confirm replacement of the existing EEPROM journal first.");
        }

        var id = Convert.ToHexString(preparation.VehicleId);
        var output = Path.Combine(outputParent, $"mega-{id}");
        Directory.CreateDirectory(output);
        SaveNew(Path.Combine(output, "eeprom-before.bin"), preparation.Original);
        var window = CreateWindow(preparation.VehicleId);
        byte[] image = EncodeIntelHex(window);
        SaveNew(Path.Combine(output, "identity.eep.hex"), image);
        var manifest = JsonSerializer.SerializeToUtf8Bytes(new
        {
            purpose = occupied ? "fresh reprovisioning with a new vehicle identity" : "initial provisioning only; not repair, reset or hardware authorization",
            storage_format = 1,
            vehicle_id_wire_hex = id,
            device_bytes = EepromSize,
            @base = 0,
            window_bytes = WindowSize,
            initial_boot_counter = 0,
            initial_emergency_state = "latched",
            initial_emergency_counter = 0,
            source_dump_sha256 = Convert.ToHexString(SHA256.HashData(preparation.Original)).ToLowerInvariant(),
            window_sha256 = Convert.ToHexString(SHA256.HashData(window)).ToLowerInvariant(),
            image_sha256 = Convert.ToHexString(SHA256.HashData(image)).ToLowerInvariant()
        });
        SaveNew(Path.Combine(output, "manifest.json"), manifest);

        return WithProgrammer(preparation.Port, port =>
        {
            if (!ReadEeprom(port).AsSpan().SequenceEqual(preparation.Original))
            {
                throw new InvalidOperationException("EEPROM changed since review. No programming was attempted.");
            }

            if (occupied)
            {
                // Invalidate the old records before writing any records for the new identity.
                for (int offset = 0; offset < window.Length; offset += RecordSize)
                {
                    WriteByte(port, offset, 0);
                }
            }

            for (int offset = 0; offset < window.Length; offset += RecordSize)
            {
                // Write the payload first, then publish the record's commit marker.
                for (int index = 1; index < RecordSize; index++)
                {
                    WriteByte(port, offset + index, window[offset + index]);
                }

                WriteByte(port, offset, window[offset]);
            }

            byte[] readback = ReadEeprom(port);
            SaveNew(Path.Combine(output, "eeprom-after.bin"), readback);
            if (!readback.AsSpan(0, WindowSize).SequenceEqual(window) ||
                !readback.AsSpan(WindowSize).SequenceEqual(preparation.Original.AsSpan(WindowSize)))
            {
                throw new IOException("EEPROM readback failed verification. Keep the backup for service.");
            }

            return output;
        });
    }

    /// <summary>Encodes the EEPROM window as the sparse Intel HEX image used by the offline tools.</summary>
    internal static byte[] EncodeIntelHex(ReadOnlySpan<byte> window)
    {
        var image = new StringBuilder();
        Span<byte> row = stackalloc byte[21];
        row[0] = 16;
        row[3] = 0;
        for (int offset = 0; offset < window.Length; offset += 16)
        {
            BinaryPrimitives.WriteUInt16BigEndian(row[1..3], (ushort)offset);
            window.Slice(offset, 16).CopyTo(row[4..20]);
            int checksum = 0;
            foreach (byte value in row[..20])
            {
                checksum += value;
            }

            row[20] = unchecked((byte)-checksum);
            image.Append(':').Append(Convert.ToHexString(row)).Append('\n');
        }

        return Encoding.ASCII.GetBytes(image.Append(":00000001FF\n").ToString());
    }

    /// <summary>Creates the paired identity, boot counter and latched emergency records.</summary>
    internal static byte[] CreateWindow(ReadOnlySpan<byte> vehicleId)
    {
        var window = new byte[WindowSize];
        for (byte kind = 1; kind <= 3; kind++)
        {
            Span<byte> record = window.AsSpan((kind - 1) * RecordSize * 2, RecordSize);
            record[0] = 0xA5;
            record[1] = 1;
            record[2] = kind;
            if (kind == 1)
            {
                vehicleId.CopyTo(record[8..24]);
            }

            if (kind == 3)
            {
                record[3] = 1;
            }

            BinaryPrimitives.WriteUInt16LittleEndian(record[30..], FrameCodec.ComputeCrc(record[1..30]));
            record.CopyTo(window.AsSpan(kind * RecordSize * 2 - RecordSize, RecordSize));
        }

        return window;
    }

    /// <summary>Saves service evidence without overwriting an existing file.</summary>
    private static void SaveNew(string path, byte[] bytes)
    {
        using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        file.Write(bytes);
        file.Flush(flushToDisk: true);
    }

    /// <summary>Runs an operation with the target held in ISP programming mode.</summary>
    private static T WithProgrammer<T>(string portName, Func<SerialPort, T> action)
    {
        using var port = new SerialPort(portName, 19200, Parity.None, 8, StopBits.One)
        {
            ReadTimeout = 3000,
            WriteTimeout = 3000
        };
        port.Open();
        Thread.Sleep(2000);
        port.DiscardInBuffer();
        Exchange(port, 0, 0x30);
        Exchange(port, 0, 0x50);
        try
        {
            byte[] signature = Exchange(port, 3, 0x75);
            if (!signature.AsSpan().SequenceEqual(new byte[] { 0x1E, 0x98, 0x01 }))
            {
                throw new InvalidOperationException($"Expected ATmega2560 signature 1E9801, received {Convert.ToHexString(signature)}.");
            }

            var result = action(port);
            Exchange(port, 0, 0x51);
            return result;
        }
        catch
        {
            try
            {
                Exchange(port, 0, 0x51);
            }
            catch (Exception failure) when (failure is IOException or InvalidOperationException or TimeoutException)
            {
                // Preserve the original transaction failure if the programmer is unavailable.
            }

            throw;
        }
    }

    /// <summary>Reads explicit EEPROM byte addresses through STK_UNIVERSAL in small batches.</summary>
    private static byte[] ReadEeprom(SerialPort port)
    {
        const int batchSize = 8;
        var data = new byte[EepromSize];
        var commands = new byte[batchSize * 6];
        var replies = new byte[batchSize * 3];
        for (int start = 0; start < data.Length; start += batchSize)
        {
            for (int index = 0; index < batchSize; index++)
            {
                int address = start + index;
                Span<byte> command = commands.AsSpan(index * 6, 6);
                command[0] = 0x56;
                command[1] = 0xA0;
                command[2] = (byte)(address >> 8);
                command[3] = (byte)address;
                command[5] = EndOfPacket;
            }

            port.Write(commands, 0, commands.Length);
            ReadExactly(port, replies);
            for (int index = 0; index < batchSize; index++)
            {
                if (replies[index * 3] != InSync || replies[index * 3 + 2] != Ok)
                {
                    throw new IOException($"Invalid ArduinoISP response at EEPROM address {start + index}.");
                }

                data[start + index] = replies[index * 3 + 1];
            }
        }

        return data;
    }

    /// <summary>Writes and checks one EEPROM byte using AVR serial programming instructions.</summary>
    private static void WriteByte(SerialPort port, int address, byte value)
    {
        Exchange(port, 1, 0x56, 0xC0, (byte)(address >> 8), (byte)address, value);
        Thread.Sleep(10);
        if (Exchange(port, 1, 0x56, 0xA0, (byte)(address >> 8), (byte)address, 0)[0] != value)
        {
            throw new IOException($"EEPROM write did not verify at address {address}.");
        }
    }

    /// <summary>Exchanges a framed STK500v1 command and checks its response markers.</summary>
    private static byte[] Exchange(SerialPort port, int responseSize, params byte[] command)
    {
        byte[] request = [.. command, EndOfPacket];
        var response = new byte[responseSize + 2];
        port.Write(request, 0, request.Length);
        ReadExactly(port, response);
        if (response[0] != InSync || response[^1] != Ok)
        {
            throw new IOException($"ArduinoISP rejected command 0x{command[0]:X2}.");
        }

        return response[1..^1];
    }

    /// <summary>Reads the expected reply length, allowing the driver to return partial reads.</summary>
    private static void ReadExactly(SerialPort port, byte[] buffer)
    {
        for (int offset = 0; offset < buffer.Length;)
        {
            offset += port.Read(buffer, offset, buffer.Length - offset);
        }
    }
}
