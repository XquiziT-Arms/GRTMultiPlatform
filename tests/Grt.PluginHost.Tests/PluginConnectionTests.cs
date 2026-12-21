// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net.Sockets;
using System.Text.Json.Nodes;
using Grt.Core;
using Xunit;
using static Grt.PluginHost.Tests.TestClient;

namespace Grt.PluginHost.Tests;

public class PluginConnectionTests
{
    /// <summary>A listener whose every connection runs a CommandHandler on a fake workspace.</summary>
    sealed class Served : IAsyncDisposable
    {
        public readonly Workspace Ws = Fakes.Workspace();
        public readonly PluginListener Listener;
        public readonly List<PluginConnection> Connections = new();
        public int ClosedCount;
        readonly string? _unix;
        readonly CancellationTokenSource _cts = new();
        readonly Task _accept;

        public Served(string? unixPath = null)
        {
            _unix = unixPath;
            Listener = unixPath == null ? PluginListener.Tcp() : PluginListener.Unix(unixPath);
            _accept = AcceptLoop();
        }

        async Task AcceptLoop()
        {
            try
            {
                while (true)
                {
                    var stream = await Listener.Accept(_cts.Token);
                    var c = new PluginConnection(stream, new CommandHandler(Ws, ColorPresets.Default(), Fakes.Inline));
                    c.Closed += _ => Interlocked.Increment(ref ClosedCount);
                    lock (Connections) Connections.Add(c);
                    _ = c.Run(_cts.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException) { }
        }

        public Task<TestClient> Client() => _unix == null ? TestClient.Tcp(Listener.Port) : TestClient.Unix(_unix);

        public void Broadcast(byte[] message)
        {
            lock (Connections) foreach (var c in Connections) c.Send(message);
        }

        public async ValueTask DisposeAsync()
        {
            _cts.Cancel();
            Listener.Dispose();
            await _accept;
            Ws.Dispose();
        }
    }

    // Review Focus 1
    [Fact]
    public async Task ByteByByte_IsReassembled()
    {
        await using var s = new Served();
        using var c = await s.Client();
        foreach (var ch in """{"Get_ColorPresets":null}""")
        {
            c.Write(ch.ToString());
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }
        var r = await c.NextResult();
        Assert.Equal("Get_ColorPresets", Str(r, "command"));
        Assert.Equal("success", Str(r, "status"));
    }

    // Review Focus 1
    [Fact]
    public async Task TwoCommandsInOneWrite_AnsweredInOrder()
    {
        await using var s = new Served();
        using var c = await s.Client();
        c.Write("""{"Get_ColorPresets":null}{"Nope":null}{"Get_ColorPreset":{"ColorPresetId":"-1"}}""");
        Assert.Equal("Get_ColorPresets", Str(await c.NextResult(), "command"));
        var nope = await c.NextResult();
        Assert.Equal("Nope", Str(nope, "command"));
        Assert.Equal("error", Str(nope, "status"));
        var preset = await c.NextResult();
        Assert.Equal("Get_ColorPreset", Str(preset, "command"));
        Assert.Equal("success", Str(preset, "status"));
    }

    // Review Focus 4
    [Fact]
    public async Task EventsFromManyThreads_NeverInterleave()
    {
        await using var s = new Served();
        using var c = await s.Client();
        await c.Call("Get_TabList");   // the connection is registered
        var pad = new string('x', 4000);
        var senders = Enumerable.Range(0, 8).Select(t => Task.Run(() =>
        {
            for (int i = 0; i < 200; i++)
                s.Broadcast(Wire.Event("Test", new JsonObject { ["thread"] = t.ToString(), ["i"] = i.ToString(), ["pad"] = pad }));
        })).ToArray();
        for (int k = 0; k < 50; k++) c.Cmd("Get_ColorPresets");
        await Fakes.Within(Task.WhenAll(senders));

        var last = Enumerable.Repeat(-1, 8).ToArray();
        int events = 0, results = 0;
        while (events < 8 * 200 || results < 50)
        {
            var m = await c.Next() ?? throw new IOException("closed by host");
            if (m["Event_Test"] is JsonObject v)
            {
                int t = int.Parse(Str(v, "thread")), i = int.Parse(Str(v, "i"));
                Assert.Equal(last[t] + 1, i);
                Assert.Equal(4000, Str(v, "pad").Length);
                last[t] = i;
                events++;
            }
            else
            {
                Assert.Equal("success", Str(m["Result"]!.AsObject(), "status"));
                results++;
            }
        }
    }

    [Theory]
    [InlineData("""{"Get_TabList":nul}""")]
    [InlineData("garbage")]
    public async Task MalformedJson_ClosesOnlyThatConnection(string bad)
    {
        await using var s = new Served();
        using var victim = await s.Client();
        using var other = await s.Client();
        await victim.Call("Get_TabList");
        await other.Call("Get_TabList");

        victim.Write(bad);

        Assert.Equal("error", Str(await victim.NextResult(), "status"));
        await Fakes.Within(victim.ClosedByHost());
        await Fakes.Eventually(() => Volatile.Read(ref s.ClosedCount) == 1);
        Assert.Equal("success", Str(await other.Call("Get_TabList"), "status"));
    }

    [Fact]
    public async Task OversizeRequest_IsAnError_AndClosesOnlyThatConnection()
    {
        // A frame over MaxRequest is refused at the socket, not buffered to 16 MB.
        await using var s = new Served();
        using var victim = await s.Client();
        using var other = await s.Client();
        await other.Call("Get_TabList");

        victim.Write("{\"Get_TabList\":\"" + new string('a', PluginConnection.MaxRequest) + "\"}");

        var r = await victim.NextResult();
        Assert.Equal("error", Str(r, "status"));
        Assert.Contains("larger than", Str(r, "message"));
        await Fakes.Within(victim.ClosedByHost());
        Assert.Equal("success", Str(await other.Call("Get_TabList"), "status"));
    }

    [Fact]
    public async Task WrongShape_IsAnError_AndTheConnectionStays()
    {
        await using var s = new Served();
        using var c = await s.Client();
        c.Write("""{}""");
        var r = await c.NextResult();
        Assert.Equal("error", Str(r, "status"));
        Assert.Equal("", Str(r, "command"));
        Assert.Equal("bad request, not well formed", Str(r, "message"));
        Assert.Equal("success", Str(await c.Call("Get_TabList"), "status"));
    }

    [Fact]
    public async Task TwoKeyObject_AnswersTheFirstKey()
    {
        await using var s = new Served();
        using var c = await s.Client();
        c.Write("""{"Get_TabList":null,"Nope":null}""");
        var r = await c.NextResult();
        Assert.Equal("Get_TabList", Str(r, "command"));
        Assert.Equal("success", Str(r, "status"));
    }

    // Review Focus 2
    [Fact]
    public async Task DisconnectMidChunkStream_OthersUnaffected()
    {
        await using var s = new Served();
        var computed = Fakes.NextComputed(s.Ws);
        var doc = s.Ws.New();
        await Fakes.Within(computed);
        var ask = new JsonObject { ["tabhandle"] = doc.Handle.ToString() };

        using (var first = await s.Client())
        {
            var v = (await first.Call("Get_TabResults", ask.DeepClone().AsObject()))["values"]!.AsObject();
            await first.Call("Get_Chunk", new JsonObject { ["chunkStreamHandle"] = Str(v, "chunkStreamHandle"), ["chunkIndex"] = "0" });
        }
        await Fakes.Eventually(() => Volatile.Read(ref s.ClosedCount) == 1);

        using var second = await s.Client();
        var r = await second.Call("Get_TabResults", ask.DeepClone().AsObject());
        Assert.Equal("success", Str(r, "status"));
        var values = r["values"]!.AsObject();
        Assert.Equal("3", Str(values, "chunkCount"));
        for (int i = 0; i < 3; i++)
        {
            var chunk = await second.Call("Get_Chunk", new JsonObject
            {
                ["chunkStreamHandle"] = Str(values, "chunkStreamHandle"), ["chunkIndex"] = i.ToString(),
            });
            Assert.Equal("success", Str(chunk, "status"));
            Assert.Equal(i == 2 ? "true" : "false", Str(chunk["values"]!.AsObject(), "EOF"));
        }
    }

    [Fact]
    public async Task UnixSocket_ServesCommands_AndDisposeDeletesTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "grt-" + Guid.NewGuid().ToString("N")[..8] + ".sock");
        await using (var s = new Served(path))
        {
            Assert.Equal($"--ipcfile \"{path}\"", s.Listener.Arguments);
            Assert.Equal(0, s.Listener.Port);
            using var c = await s.Client();
            Assert.Equal("success", Str(await c.Call("Get_TabList"), "status"));
        }
        Assert.False(File.Exists(path));
    }

    /// <summary>A peer that never reads: every write and read waits until the stream is disposed.</summary>
    sealed class StuckStream : Stream
    {
        readonly TaskCompletionSource _gone = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Writes;
        /// <summary>The peer half-closes once a write is pending: reads end (0), the write never returns.</summary>
        public bool HalfClosed;
        /// <summary>Disposing doesn't unblock a pending write either.</summary>
        public bool WriteIgnoresDispose;

        async Task Hang()
        {
            await _gone.Task;
            throw new ObjectDisposedException(nameof(StuckStream));
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            Interlocked.Increment(ref Writes);
            if (WriteIgnoresDispose) await new TaskCompletionSource().Task;
            await Hang();
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (HalfClosed)
            {
                await Fakes.Eventually(() => Volatile.Read(ref Writes) > 0);
                return 0;
            }
            await Hang();
            return 0;
        }

        protected override void Dispose(bool disposing)
        {
            _gone.TrySetResult();
            base.Dispose(disposing);
        }

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    /// <summary>The send queue is bounded. Past the limit the connection is closed and logged, as a
    /// disconnect is, instead of growing memory while a hung plugin never reads.</summary>
    [Fact]
    public async Task PeerThatNeverReads_IsClosedPastTheQueueLimit()
    {
        using var ws = Fakes.Workspace();
        var stream = new StuckStream();
        var logged = new List<string>();
        var c = new PluginConnection(stream, new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline),
            log: m => { lock (logged) logged.Add(m); }, maxQueued: 4);
        int closed = 0;
        c.Closed += _ => Interlocked.Increment(ref closed);
        var run = c.Run(CancellationToken.None);
        var message = Wire.Event("TabComputed", new JsonObject { ["tabhandle"] = "1" });

        c.Send(message);
        await Fakes.Eventually(() => stream.Writes == 1);   // the writer holds one and is stuck in WriteAsync
        for (int i = 0; i < 4; i++) c.Send(message);        // the queue is now full, still open
        Assert.Equal(0, closed);

        c.Send(message);                                     // one past the limit

        await Fakes.Within(run);
        Assert.Equal(1, closed);
        Assert.Single(logged);
        Assert.Contains("4", logged[0]);
        c.Send(message);   // ignored once closed
        Assert.Equal(1, closed);
    }

    /// <summary>Review4 M2: a peer that half-closes and never reads its replies doesn't hold its slot for ever. Run
    /// waits a bounded time for the writer, then closes the connection.</summary>
    [Fact]
    public async Task PeerThatHalfClosesAndNeverReads_IsClosedAfterTheWriterDeadline()
    {
        using var ws = Fakes.Workspace();
        var stream = new StuckStream { HalfClosed = true, WriteIgnoresDispose = true };
        var c = new PluginConnection(stream, new CommandHandler(ws, ColorPresets.Default(), Fakes.Inline),
            log: null, maxQueued: 4, writerWait: TimeSpan.FromMilliseconds(200));
        int closed = 0;
        c.Closed += _ => Interlocked.Increment(ref closed);
        c.Send(Wire.Event("TabComputed", new JsonObject { ["tabhandle"] = "1" }));
        await Fakes.Within(c.Run(CancellationToken.None));
        Assert.Equal(1, closed);
    }

    [Fact]
    public void WriterWait_DefaultsToFiveSeconds() => Assert.Equal(TimeSpan.FromSeconds(5), PluginConnection.WriterWait);
}
