// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Grt.PluginHost.Tests;

/// <summary>Plays a plugin: connects, writes raw bytes or commands, and reads whole messages.</summary>
public sealed class TestClient : IDisposable
{
    readonly Socket _socket;
    readonly Channel<JsonObject?> _in = Channel.CreateUnbounded<JsonObject?>();   // null = closed by host

    /// <summary>Events that NextResult/NextEvent skipped, in arrival order.</summary>
    public List<JsonObject> Events { get; } = new();

    TestClient(Socket socket)
    {
        _socket = socket;
        _ = Task.Run(ReadLoop);
    }

    public static async Task<TestClient> Tcp(int port)
    {
        var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        await s.ConnectAsync(IPAddress.Loopback, port);
        return new TestClient(s);
    }

    public static async Task<TestClient> Unix(string path)
    {
        var s = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
        await s.ConnectAsync(new UnixDomainSocketEndPoint(path));
        return new TestClient(s);
    }

    async Task ReadLoop()
    {
        var framer = new JsonFramer();
        var buf = new byte[64 * 1024];
        try
        {
            while (true)
            {
                int n = await _socket.ReceiveAsync(buf, SocketFlags.None);
                if (n == 0) break;
                foreach (var m in framer.Push(buf.AsSpan(0, n)))
                    _in.Writer.TryWrite((JsonObject)JsonNode.Parse(Encoding.UTF8.GetString(m))!);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException or JsonException or InvalidDataException) { }
        _in.Writer.TryWrite(null);
        _in.Writer.TryComplete();
    }

    public void Write(string raw) => _socket.Send(Encoding.UTF8.GetBytes(raw));

    public void Cmd(string name, JsonObject? payload = null) => Write(new JsonObject { [name] = payload }.ToJsonString());

    /// <summary>The next message, or null when the host has closed the connection.</summary>
    public async Task<JsonObject?> Next(double seconds = 10)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
        try { return await _in.Reader.ReadAsync(cts.Token); }
        catch (ChannelClosedException) { return null; }
        catch (OperationCanceledException) { throw new TimeoutException($"no message within {seconds} s"); }
    }

    public async Task<JsonObject> NextResult()
    {
        while (true)
        {
            var m = await Next() ?? throw new IOException("closed by host");
            if (m["Result"] is JsonObject r) return r;
            Events.Add(m);
        }
    }

    public async Task<JsonObject> Call(string name, JsonObject? payload = null)
    {
        Cmd(name, payload);
        return await NextResult();
    }

    public async Task<JsonObject> NextEvent(string name)
    {
        var key = "Event_" + name;
        int i = Events.FindIndex(e => e.ContainsKey(key));
        if (i >= 0)
        {
            var kept = Events[i];
            Events.RemoveAt(i);
            return kept[key]!.AsObject();
        }
        while (true)
        {
            var m = await Next() ?? throw new IOException("closed by host");
            if (m[key] is JsonObject v) return v;
            Events.Add(m);
        }
    }

    public async Task ClosedByHost()
    {
        while (await Next() != null) { }
    }

    public static string Str(JsonObject o, string key) => (string)o[key]!;

    public void Dispose() => _socket.Dispose();
}
