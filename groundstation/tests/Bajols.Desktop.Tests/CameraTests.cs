using Bajols.Communication;
using Bajols.GroundStation;
using Bajols.Protocol;
using Bajols.Simulator;
using SkiaSharp;
using Xunit;

namespace Bajols.Desktop.Tests;

/// <summary>Exercise the simulated JPEG source over the encoded duplex transport.</summary>
public sealed class CameraTests
{
    private sealed class Clock : TimeProvider
    {
        public long Now { get; set; }
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => Now;
    }

    /// <summary>Simulated camera captures cycle through distinct underwater cartoons.</summary>
    [Fact]
    public void SimulatedCameraCyclesThroughUnderwaterScenes()
    {
        uint[] ids = [1, 2, 3];
        byte[][] frames = ids.Select(id => CameraTestCard.Create(0, id)).ToArray();
        Assert.False(frames[0].SequenceEqual(frames[1]));
        Assert.False(frames[1].SequenceEqual(frames[2]));
        Assert.False(frames[2].SequenceEqual(frames[0]));
        foreach (byte[] frame in frames)
        {
            using var image = SKBitmap.Decode(frame);
            Assert.NotNull(image);
            Assert.Equal(160, image.Width);
            Assert.Equal(120, image.Height);
        }
    }

    /// <summary>Lost, duplicated and stale responses cannot advance the requested byte offset.</summary>
    [Fact]
    public async Task RetryAndCadence()
    {
        var clock = new Clock();
        var camera = new DiveCamera(clock);
        Assert.Null(camera.Next());
        camera.Enable();
        var request = new PhotoRequest(1, 0, 1);
        Assert.Equal(request, camera.Next());
        clock.Now = 199;
        Assert.Null(camera.Next());
        clock.Now = 200;
        Assert.Equal(request, camera.Next());
        var bytes = CameraTestCard.Create(1, 1);
        var first = new PhotoChunk(1, 0, 0, bytes.AsMemory(0, 84));
        camera.Accept(first);
        Assert.Equal(request with { Offset = 84 }, camera.Next());
        camera.Accept(first);
        camera.Accept(first with { Id = 2, Offset = 84 });
        clock.Now = 400;
        for (int i = 84; i < bytes.Length; i += 84)
        {
            Assert.Equal(request with { Offset = (ushort)i }, camera.Next());
            int count = Math.Min(84, bytes.Length - i);
            byte state = i + count == bytes.Length ? (byte)1 : (byte)0;
            camera.Accept(new PhotoChunk(1, (ushort)i, state, bytes.AsMemory(i, count)));
        }

        Assert.Equal(bytes, camera.View.Jpeg.ToArray());
        clock.Now = 4999;
        Assert.Null(camera.Next());
        clock.Now = 5000;
        Assert.Equal(new PhotoRequest(2, 0, 1), camera.Next());
        camera.Configure(2, 10);
        Assert.Equal(new PhotoRequest(3, 0, 2), camera.Next());
        camera.Accept(new PhotoChunk(3, 0, 2, default));
        Assert.Equal(bytes, camera.View.Jpeg.ToArray());
        await camera.Close();
        Assert.Null(camera.Next());
    }

    /// <summary>A file in place of the output directory stops recording without killing preview.</summary>
    [Fact]
    public async Task RecordingFailureIsVisible()
    {
        string file = Path.GetTempFileName();
        try
        {
            var camera = new DiveCamera(TimeProvider.System);
            camera.Enable();
            camera.Record(file);
            var bytes = CameraTestCard.Create(1, 1);
            for (int i = 0; i < bytes.Length; i += 84)
            {
                Assert.NotNull(camera.Next());
                int count = Math.Min(84, bytes.Length - i);
                camera.Accept(new PhotoChunk(1, (ushort)i, i + count == bytes.Length ? (byte)1 : (byte)0,
                    bytes.AsMemory(i, count)));
            }

            await Until(() => camera.View.Error != null);
            Assert.False(camera.View.Recording);
            Assert.Equal(0, camera.View.Saved);
            Assert.Equal(bytes, camera.View.Jpeg.ToArray());
            await camera.Close();
        }
        finally
        {
            File.Delete(file);
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        while (!condition())
        {
            await Task.Delay(25, deadline.Token);
        }
    }

    /// <summary>The default shot and a resized shot both survive a complete link and disk round trip.</summary>
    [Fact]
    public async Task RecordAndResize()
    {
        var root = Directory.CreateTempSubdirectory();
        try
        {
            var peer = new SimulatedVehicle { Camera = CameraTestCard.Create };
            var link = new SimulatorTransport(vehicle: peer);
            await using var client = new VehicleClient(link, SimulatedVehicle.DefaultVehicleId, () => null, () => BuoyancyTarget.Neutral);
            await client.ConnectAsync(TestContext.Current.CancellationToken);
            var camera = client.Camera;
            await Until(() => camera.View.Available);
            camera.Record(root.FullName);
            await Until(() => camera.View.Saved == 1);
            var folder = camera.View.Folder!;
            var first = Assert.Single(Directory.GetFiles(folder));
            using var bitmap = SKBitmap.Decode(first);
            Assert.Equal(320, bitmap.Width);
            Assert.Equal(240, bitmap.Height);
            Assert.Equal(CameraTestCard.Create(1, 1), await File.ReadAllBytesAsync(first, TestContext.Current.CancellationToken));
            camera.Configure(0, 1);
            await Until(() => camera.View.Saved >= 3);
            await client.DisconnectAsync();
            Assert.False(camera.View.Recording);
            Assert.False(camera.View.Available);
            Assert.Empty(Directory.GetFiles(folder, "*.part"));
            Assert.Equal(camera.View.Saved, Directory.GetFiles(folder, "*.jpg").Length);
            foreach (string file in Directory.GetFiles(folder).Where(file => file != first))
            {
                using var resized = SKBitmap.Decode(file);
                Assert.Equal(160, resized.Width);
                Assert.Equal(120, resized.Height);
            }
        }
        finally
        {
            root.Delete(true);
        }
    }
}
