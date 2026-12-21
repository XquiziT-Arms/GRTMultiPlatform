// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text.Json.Nodes;
using Grt.Core;
using Grt.Engine;

namespace Grt.PluginHost;

/// <summary>Answers one connection's commands. Chunk streams are snapshots owned by this handler, so a
/// recompute or a closed tab never changes an open stream, and a disconnect frees them.</summary>
public sealed class CommandHandler
{
    public const int ChunkSize = 24;
    public const int MaxOpenStreams = 16;
    static int _lastStream;

    readonly Workspace _ws;
    readonly ColorPresets _colors;
    readonly Func<Action, Task> _invoke;
    readonly string _windowHandle;
    readonly Func<(int Left, int Top, int Width, int Height)> _windowBounds;
    readonly Dictionary<int, ResultPoint[]> _streams = new();
    readonly List<int> _order = new();   // open handles, oldest first

    /// <param name="windowBounds">The main window's bounds for Get_WindowSize; all zero without a window.</param>
    public CommandHandler(Workspace ws, ColorPresets colors, Func<Action, Task> invoke, long windowHandle = 0,
        Func<(int Left, int Top, int Width, int Height)>? windowBounds = null)
    {
        _windowHandle = windowHandle.ToString(CultureInfo.InvariantCulture);
        _windowBounds = windowBounds ?? (() => (0, 0, 0, 0));
        _ws = ws;
        _colors = colors;
        _invoke = invoke;
    }

    /// <summary>Tests: stands in for File.Exists in Load_File.</summary>
    internal Func<string, bool> FileExists { get; set; } = File.Exists;

    sealed class CommandException(string message) : Exception(message);

    /// <summary>The reply to one command; errors become status "error" replies, never exceptions.</summary>
    public async Task<byte[]> Handle(string name, JsonObject? payload)
    {
        try
        {
            return name.ToLowerInvariant() switch
            {
                "get_tablist" => Wire.Ok(name, new JsonArray(_ws.Documents.Select(d => (JsonNode)TabListEntry(d)).ToArray())),
                "get_tabontop" => Wire.Ok(name, Tab(_ws, _ws.OnTop ?? throw new CommandException("no tab"))),
                "get_tab" => Wire.Ok(name, Tab(_ws, Doc(payload))),
                "get_tabresults" => Wire.Ok(name, TabResults(Doc(payload))),
                "get_tabdata" => Wire.Ok(name, TabDataOf(payload)),
                "get_windowsize" => Wire.Ok(name, WindowSize()),
                "get_chunk" => Wire.Ok(name, Chunk(payload)),
                "close_chunkstream" => Wire.Ok(name, CloseStream(payload)),
                "get_colorpresets" => Wire.Ok(name, new JsonArray(_colors.All
                    .Select(p => (JsonNode)new JsonObject { ["ColorPresetId"] = S(p.Id), ["ColorPresetName"] = p.Name }).ToArray())),
                "get_colorpreset" => Wire.Ok(name, Preset(payload)),
                "load_file" => Wire.Ok(name, await LoadFile(payload)),
                _ => Wire.Error(name, "unknown command, class or method"),
            };
        }
        catch (Exception e)
        {
            return Wire.Error(name, e.Message);
        }
    }

    static string S(int v) => v.ToString(CultureInfo.InvariantCulture);

    public static JsonObject Tab(Workspace ws, LoadDocument d) => new()
    {
        ["tabhandle"] = S(d.Handle),
        ["ontop"] = Wire.Bool(ws.OnTop == d),
        ["changed"] = Wire.Bool(d.Changed),
        ["locked"] = Wire.Bool(d.Locked),
        ["caption"] = d.Caption,
        ["file"] = d.Path == null ? "" : Path.GetFullPath(d.Path).Replace('\\', '/'),
    };

    /// <summary>Get_TabList only: GRT puts the window handle first in each entry (Get_Tab has none).</summary>
    JsonObject TabListEntry(LoadDocument d)
    {
        var entry = new JsonObject { ["windowhandle"] = _windowHandle };
        foreach (var (k, v) in Tab(_ws, d)) entry[k] = v?.DeepClone();
        return entry;
    }

    LoadDocument Doc(JsonObject? p)
    {
        var h = Wire.Int(p, "tabhandle") ?? throw new CommandException("invalid tabhandle");
        return _ws.Find(h) ?? throw new CommandException($"invalid tabhandle {h}");
    }

    /// <summary>GRT spells this command's missing-handle error "invalid tab handle".</summary>
    JsonObject TabDataOf(JsonObject? p)
    {
        if (Wire.Int(p, "tabhandle") == null) throw new CommandException("invalid tab handle");
        var d = Doc(p);
        return new JsonObject { ["tabhandle"] = S(d.Handle), ["data"] = TabData.Of(d) };
    }

    /// <summary>GRT capitalises Left only.</summary>
    JsonObject WindowSize()
    {
        var (left, top, width, height) = _windowBounds();
        return new JsonObject
        {
            ["windowhandle"] = _windowHandle,
            ["Left"] = S(left),
            ["top"] = S(top),
            ["width"] = S(width),
            ["height"] = S(height),
        };
    }

    JsonObject TabResults(LoadDocument d)
    {
        var st = _ws.StateOf(d);
        if (st?.Error != null) throw new CommandException(st.Error);
        var r = st?.Outcome?.Main ?? throw new CommandException("no results yet");
        var points = r.Points.ToArray();
        int handle = Interlocked.Increment(ref _lastStream);
        lock (_streams)
        {
            while (_order.Count >= MaxOpenStreams)   // plugins that never Close_ChunkStream: drop the oldest
            {
                _streams.Remove(_order[0]);
                _order.RemoveAt(0);
            }
            _streams[handle] = points;
            _order.Add(handle);
        }
        var reply = new JsonObject
        {
            ["tabhandle"] = S(d.Handle),
            ["chunked"] = Wire.Bool(true),
            ["chunkStreamHandle"] = S(handle),
            ["chunkCount"] = S((points.Length + ChunkSize - 1) / ChunkSize),
            ["data"] = ResultFormat.Summary(r),
        };
        if (r.ModelLabel.Length > 0) reply["model"] = r.ModelLabel;   // BNP1 numbers say so; a GRT reply is unchanged
        return reply;
    }

    ResultPoint[] Stream(JsonObject? p, out int handle)
    {
        handle = Wire.Int(p, "chunkStreamHandle") ?? throw new CommandException("invalid chunk stream handle");
        lock (_streams)
            return _streams.TryGetValue(handle, out var points) ? points : throw new CommandException("invalid chunk stream handle");
    }

    JsonObject Chunk(JsonObject? p)
    {
        var points = Stream(p, out int handle);
        int count = (points.Length + ChunkSize - 1) / ChunkSize;
        var i = Wire.Int(p, "chunkIndex") ?? throw new CommandException("invalid chunk index");
        if (i < 0 || i >= count) throw new CommandException($"invalid chunk index {i}");
        var data = points.Skip(i * ChunkSize).Take(ChunkSize).Select(pt => (JsonNode)ResultFormat.Point(pt)).ToArray();
        return new JsonObject
        {
            ["chunkStreamHandle"] = S(handle),
            ["chunkIndex"] = S(i),
            ["EOF"] = Wire.Bool(i == count - 1),
            ["data"] = new JsonArray(data),
        };
    }

    JsonNode? CloseStream(JsonObject? p)
    {
        Stream(p, out int handle);
        lock (_streams)
        {
            _streams.Remove(handle);
            _order.Remove(handle);
        }
        return null;
    }

    JsonObject Preset(JsonObject? p)
    {
        var id = Wire.Int(p, "ColorPresetId") ?? throw new CommandException("invalid ColorPresetId");
        var preset = id == -1 ? _colors.Current : _colors.Find(id) ?? throw new CommandException("invalid ColorPresetId");
        var values = new JsonObject();
        foreach (var (k, v) in preset.Values) values[k] = v;
        return new JsonObject
        {
            ["Name"] = preset.Name,
            ["ColoredTabPanel"] = Wire.Bool(preset.ColoredTabPanel),
            ["ColoredScrollbars"] = Wire.Bool(preset.ColoredScrollbars),
            ["ColoredWindowBg"] = Wire.Bool(preset.ColoredWindowBg),
            ["ColorValues"] = values,
        };
    }

    /// <summary>GRT's Load_File opens a .grtload only (doku plugin-api-cmd-load_file). Any local account can send it
    /// (Threat model), so the path is made full and other file types are refused. The existence
    /// check (which can stall on a dead network share) and the read and parse run on the thread pool; the caller's
    /// thread (the UI thread in the App) only compares paths with the open tabs, and invoke adds the tab.</summary>
    async Task<JsonNode?> LoadFile(JsonObject? p)
    {
        var raw = Wire.Str(p, "filepath");
        if (string.IsNullOrWhiteSpace(raw)) throw new CommandException("filepath missing");
        if (IsNetworkOrDevice(raw)) throw new CommandException($"network and device paths are not opened: {raw}");
        var path = await Task.Run(() =>
        {
            var full = Path.GetFullPath(raw);
            if (IsNetworkOrDevice(full)) throw new CommandException($"network and device paths are not opened: {full}");
            if (!GrtLoadFile.IsLoadPath(full))
                throw new CommandException($"not a .grtload or .gmpload file: {full}");
            if (!FileExists(full)) throw new CommandException($"file not found: {full}");
            return full;
        });
        var doc = _ws.FindPath(path) == null ? await Task.Run(() => GrtLoadFile.Open(path)) : null;
        await _invoke(() =>
        {
            // already open (or opened meanwhile): only put its tab on top, as GRT does
            if (_ws.FindPath(path) is { } open) _ws.SetOnTop(open);
            else if (doc != null) _ws.Add(doc);
            else _ws.Open(path);   // closed meanwhile: read it here after all
        });
        return null;
    }

    /// <summary>\\server\share, //server/share, \\?\ and \\.\ paths. On Windows, even checking such a file sends the
    /// user's login hash to that server, so a plugin message must not reach one.</summary>
    static bool IsNetworkOrDevice(string path) =>
        path.Length >= 2 && (path[0] == '\\' || path[0] == '/') && (path[1] == '\\' || path[1] == '/');
}
