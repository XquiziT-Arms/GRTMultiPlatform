// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.PluginHost;

/// <summary>Splits a byte stream into top-level JSON objects by brace depth, ignoring braces
/// inside strings. GRT's IPC has no message delimiter (spec "Wire").</summary>
public sealed class JsonFramer
{
    readonly int _max;
    readonly List<byte> _buf = new();
    int _depth;
    bool _inString, _escape;

    public JsonFramer(int maxMessage = 16 * 1024 * 1024) => _max = maxMessage;

    /// <summary>Feeds bytes; returns every object completed by them, in order.</summary>
    public List<byte[]> Push(ReadOnlySpan<byte> data)
    {
        var done = new List<byte[]>();
        foreach (byte b in data)
        {
            if (_depth == 0)
            {
                if (b == (byte)'{') { _depth = 1; _buf.Add(b); continue; }
                if (b is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n' or 0) continue;
                throw new InvalidDataException($"unexpected byte 0x{b:X2} between messages");
            }
            _buf.Add(b);
            if (_buf.Count > _max) throw new InvalidDataException($"message larger than {_max} bytes");
            if (_inString)
            {
                if (_escape) _escape = false;
                else if (b == (byte)'\\') _escape = true;
                else if (b == (byte)'"') _inString = false;
            }
            else if (b == (byte)'"') _inString = true;
            else if (b == (byte)'{') _depth++;
            else if (b == (byte)'}' && --_depth == 0)
            {
                done.Add(_buf.ToArray());
                _buf.Clear();
            }
        }
        return done;
    }
}
