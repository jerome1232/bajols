using System.Buffers.Binary;
using Bajols.Protocol;

namespace Bajols.Communication;

/// <summary>Immutable camera state for the preview window. Times refer to receipt at the station.</summary>
public sealed record CameraView(bool Available, string Status, ReadOnlyMemory<byte> Jpeg,
    DateTimeOffset? Received, bool Recording, string? Folder, int Saved, string? Error);

/// <summary>One connection's paced JPEG transfer and optional archive. Only one shot is ever in flight.</summary>
public sealed class DiveCamera
{
    private readonly object gate = new();
    private readonly byte[] buffer = new byte[ushort.MaxValue];
    private readonly TimeProvider clock;
    private CameraView view = new(false, "Waiting for camera", default, null, false, null, 0, null);
    private Task save = Task.CompletedTask;
    private uint id;
    private int length, attempts;
    private byte resolution = 1;
    private int seconds = 5;
    private long started, requested;
    private bool active, closed, captureNow = true;

    internal DiveCamera(TimeProvider clock) => this.clock = clock;

    /// <summary>Latest complete shot, transfer progress and recording status.</summary>
    public CameraView View
    {
        get
        {
            lock (gate)
            {
                return view;
            }
        }
    }

    /// <summary>Change the capture interval and size. A size change cancels the partial shot.</summary>
    public void Configure(byte size, int intervalSeconds)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, (byte)2);
        ArgumentOutOfRangeException.ThrowIfLessThan(intervalSeconds, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(intervalSeconds, 300);
        lock (gate)
        {
            if (size != resolution)
            {
                active = false;
                resolution = size;
                captureNow = true;
            }

            seconds = intervalSeconds;
        }
    }

    /// <summary>Save subsequent completed JPEGs in a unique directory for this connection.</summary>
    public void Record(string root)
    {
        lock (gate)
        {
            if (!view.Available || closed || view.Recording)
            {
                return;
            }
            string folder = view.Folder ?? Path.Combine(root, $"{clock.GetUtcNow():yyyyMMdd-HHmmss}Z-{Guid.NewGuid():N}");
            view = view with { Folder = folder, Recording = true, Error = null };
        }
    }

    /// <summary>Finish any pending file and continue previewing.</summary>
    public void StopRecording()
    {
        lock (gate)
        {
            view = view with { Recording = false };
        }
    }

    internal void Enable()
    {
        lock (gate)
        {
            if (!closed && !view.Available)
            {
                view = view with { Available = true, Status = "Camera ready" };
            }
        }
    }

    internal PhotoRequest? Next()
    {
        lock (gate)
        {
            if (!view.Available || closed || !save.IsCompleted)
            {
                return null;
            }
            long now = clock.GetTimestamp();
            if (!active)
            {
                if (!captureNow && clock.GetElapsedTime(started, now).TotalSeconds < seconds)
                {
                    return null;
                }
                if (id == uint.MaxValue)
                {
                    return null;
                }
                captureNow = false;
                id++;
                started = now;
                length = attempts = 0;
                active = true;
                view = view with { Status = $"Capturing photo {id}" };
            }

            if (attempts != 0 && clock.GetElapsedTime(requested, now).TotalMilliseconds < 200)
            {
                return null;
            }
            // Startup includes sensor settling. Later chunks only need RF retries.
            if (attempts >= (length == 0 ? 20 : 6))
            {
                Drop("Photo timed out");
                return null;
            }

            attempts++;
            requested = now;
            return new(id, (ushort)length, resolution);
        }
    }

    private void Drop(string reason)
    {
        active = false;
        view = view with { Status = reason };
    }

    internal void Accept(PhotoChunk chunk)
    {
        lock (gate)
        {
            if (!active || closed || attempts == 0 || chunk.Id != id || chunk.Offset != length)
            {
                return;
            }
            if (chunk.State == 2 || chunk.Data.Length > buffer.Length - length)
            {
                Drop("Capture failed · try a smaller resolution");
                return;
            }

            chunk.Data.Span.CopyTo(buffer.AsSpan(length));
            length += chunk.Data.Length;
            attempts = 0;
            if (chunk.State == 0)
            {
                view = view with { Status = $"Receiving photo {id} · {length:N0} bytes" };
                return;
            }

            active = false;
            // Some camera FIFOs include a dummy byte before SOI.
            var bytes = buffer.AsSpan(0, length);
            int start = bytes.IndexOf((ReadOnlySpan<byte>)[0xff, 0xd8]);
            if (start < 0 || !MatchesSize(bytes[start..], resolution))
            {
                Drop("Invalid JPEG or unexpected resolution");
                return;
            }

            var jpeg = bytes[start..].ToArray();
            var time = clock.GetUtcNow();
            view = view with { Jpeg = jpeg, Received = time, Status = $"Photo {id} · {jpeg.Length:N0} bytes" };
            if (view.Recording && view.Folder is string folder)
            {
                string path = Path.Combine(folder, $"{time:yyyyMMdd-HHmmss-fff}Z-{id:D8}.jpg");
                // Disk latency never blocks the BCP reader. Next waits for this write.
                save = Task.Run(() => SaveAsync(path, jpeg));
            }
        }
    }

    // Check the baseline JPEG dimensions before handing a remote image to the UI.
    private static bool MatchesSize(ReadOnlySpan<byte> jpeg, byte size)
    {
        if (jpeg.Length < 12 || jpeg[1] != 0xd8 || jpeg[^2] != 0xff || jpeg[^1] != 0xd9)
        {
            return false;
        }
        int width = 160 << size;
        for (int i = 2; i + 9 < jpeg.Length && jpeg[i] == 0xff;)
        {
            int segment = BinaryPrimitives.ReadUInt16BigEndian(jpeg[(i + 2)..]);
            if (segment < 2 || i + 2 + segment > jpeg.Length)
            {
                return false;
            }
            if (jpeg[i + 1] == 0xc0)
            {
                return segment >= 8 && BinaryPrimitives.ReadUInt16BigEndian(jpeg[(i + 5)..]) == width * 3 / 4 &&
                    BinaryPrimitives.ReadUInt16BigEndian(jpeg[(i + 7)..]) == width;
            }

            i += 2 + segment;
        }

        return false;
    }

    private async Task SaveAsync(string path, byte[] jpeg)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            await File.WriteAllBytesAsync(path + ".part", jpeg);
            File.Move(path + ".part", path);
            lock (gate)
            {
                view = view with { Saved = view.Saved + 1 };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            lock (gate)
            {
                view = view with { Recording = false, Error = $"Recording stopped · {ex.Message}" };
            }
        }
    }

    internal Task Close()
    {
        lock (gate)
        {
            closed = true;
            active = false;
            view = view with { Available = false, Recording = false, Status = "Disconnected", Jpeg = default, Received = null };
            return save;
        }
    }
}
