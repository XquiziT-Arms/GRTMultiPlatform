// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Grt.PluginHost;

/// <summary>One plugin socket. Reads and frames messages and answers them in order. Every outgoing
/// message (replies and events from any thread) goes through one queue and one writer, so messages
/// never interleave. The queue is bounded: replies and events share it, so dropping old messages could
/// lose a reply a plugin waits for; a peer that falls MaxQueued messages behind is closed instead, as a disconnect.</summary>
public sealed class PluginConnection : IDisposable
{
    readonly Stream _stream;
    readonly CommandHandler _handler;
    readonly Channel<byte[]> _out;
    readonly Action<string>? _log;
    readonly int _maxQueued;
    readonly TimeSpan _writerWait;
    volatile Task? _writer;
    int _disposed;
    int _completed;

    /// <summary>Unread messages a connection may queue before it is closed (one TabDataChange per keystroke,
    /// one WindowMoved per pixel of a drag: a plugin stuck on a dialog falls behind fast).</summary>
    public const int MaxQueued = 10_000;

    /// <summary>Largest request accepted: every command is a few hundred bytes (Load_File
    /// carries a path), so 1 MB is generous; a larger frame is answered with an error and closes the connection.</summary>
    public const int MaxRequest = 1024 * 1024;

    /// <param name="log">Told why the connection closed when the peer stopped reading.</param>
    public PluginConnection(Stream stream, CommandHandler handler, Action<string>? log = null)
        : this(stream, handler, log, MaxQueued) { }

    /// <summary>How long Run waits, once the peer stops sending, for the queued replies to be written (review4 M2):
    /// a peer that half-closes and never reads would otherwise hold its connection slot for ever.</summary>
    public static readonly TimeSpan WriterWait = TimeSpan.FromSeconds(5);

    internal PluginConnection(Stream stream, CommandHandler handler, Action<string>? log, int maxQueued,
        TimeSpan? writerWait = null)
    {
        _writerWait = writerWait ?? WriterWait;
        _stream = stream;
        _handler = handler;
        _log = log;
        _maxQueued = maxQueued;
        _out = Channel.CreateBounded<byte[]>(new BoundedChannelOptions(maxQueued)
        {
            SingleReader = true, FullMode = BoundedChannelFullMode.Wait,   // Wait: TryWrite fails when full
        });
    }

    /// <summary>Raised once when the connection ends, whatever the reason.</summary>
    public event Action<PluginConnection>? Closed;

    /// <summary>Queues a message; ignored once the connection is closed or draining. A full queue closes it.</summary>
    public void Send(byte[] message)
    {
        if (_out.Writer.TryWrite(message) || Interlocked.Exchange(ref _completed, 1) != 0) return;
        _out.Writer.TryComplete();   // later sends are ignored
        Report($"plugin connection closed: it stopped reading ({_maxQueued} messages unsent)");
        // Closed runs off this thread: senders loop over connection lists that its handlers change.
        ThreadPool.QueueUserWorkItem(_ => Close());
    }

    void Report(string message)
    {
        try { _log?.Invoke(message); }
        catch (Exception) { /* a faulty logger must not reach the sender */ }
    }

    void Complete()
    {
        Volatile.Write(ref _completed, 1);
        _out.Writer.TryComplete();
    }

    /// <summary>Serves until the peer disconnects, sends malformed JSON, or ct is canceled. Never throws.</summary>
    public async Task Run(CancellationToken ct)
    {
        using var reg = ct.Register(Dispose);
        var writer = _writer = WriteLoop();
        try
        {
            await ReadLoop();
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException) { }
        finally
        {
            Complete();
            // flushes a final error reply before the socket closes; bounded, as a peer that never reads would
            // keep WriteAsync waiting for ever. Dispose closes the stream, which ends the writer.
            try { await writer.WaitAsync(_writerWait); }
            catch (TimeoutException) { }
            Dispose();
        }
    }

    /// <summary>Stops accepting messages and returns a task that completes once those already queued have
    /// been written (or the connection died). It does not close the connection; Dispose does.</summary>
    public Task Drain()
    {
        Complete();
        return _writer ?? Task.CompletedTask;
    }

    async Task ReadLoop()
    {
        var framer = new JsonFramer(MaxRequest);
        var buf = new byte[16 * 1024];
        while (true)
        {
            int n = await _stream.ReadAsync(buf);
            if (n == 0) return;
            List<byte[]> messages;
            try { messages = framer.Push(buf.AsSpan(0, n)); }
            catch (InvalidDataException e)
            {
                Send(Wire.Error("", e.Message));
                return;
            }
            foreach (var m in messages)
            {
                string name;
                JsonObject? payload;
                try { (name, payload) = Wire.Parse(m); }
                catch (JsonException)
                {
                    Send(Wire.Error("", "bad request, not well formed"));
                    return;
                }
                catch (FormatException)
                {
                    Send(Wire.Error("", "bad request, not well formed"));
                    continue;
                }
                Send(await _handler.Handle(name, payload));
            }
        }
    }

    async Task WriteLoop()
    {
        try
        {
            await foreach (var m in _out.Reader.ReadAllAsync().ConfigureAwait(false))
            {
                await _stream.WriteAsync(m).ConfigureAwait(false);
                await _stream.FlushAsync().ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException)
        {
            Dispose();   // a dead writer ends the reader too
        }
    }

    public void Dispose() => Close();

    void Close()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        Complete();
        _stream.Dispose();
        Closed?.Invoke(this);
    }
}
