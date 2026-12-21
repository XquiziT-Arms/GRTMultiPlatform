// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Grt.PluginHost;

/// <summary>GRT plugin-IPC messages: <c>{"Name": payload}</c>; replies
/// <c>{"Result":{"command","status","values"}}</c>, errors <c>{"Result":{"command","status","message"}}</c>; events <c>{"Event_Name": {...}}</c>.</summary>
public static class Wire
{
    // Relaxed escaping keeps "½" and "²" raw, as GRT writes them.
    static readonly JsonSerializerOptions Options = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static byte[] Ok(string command, JsonNode? values) => Result(command, "success", values);

    public static byte[] Error(string command, string message) =>
        Bytes(new JsonObject
        {
            ["Result"] = new JsonObject { ["command"] = command, ["status"] = "error", ["message"] = message },
        });

    public static byte[] Event(string name, JsonObject values) => Bytes(new JsonObject { ["Event_" + name] = values });

    static byte[] Result(string command, string status, JsonNode? values) =>
        Bytes(new JsonObject
        {
            ["Result"] = new JsonObject { ["command"] = command, ["status"] = status, ["values"] = values },
        });

    static byte[] Bytes(JsonNode node) => Encoding.UTF8.GetBytes(node.ToJsonString(Options));

    /// <summary>Splits a message into its first key and that key's payload (an object or null).
    /// Further keys are ignored, as GRT does.</summary>
    public static (string Name, JsonObject? Payload) Parse(byte[] message)
    {
        KeyValuePair<string, JsonNode?> first;
        try
        {
            if (JsonNode.Parse(new ReadOnlySpan<byte>(message)) is not JsonObject obj)
                throw new FormatException("message is not a JSON object");
            // Duplicate keys surface as ArgumentException, either at parse time or when
            // the JsonObject's dictionary is built on first access (Count).
            if (obj.Count == 0) throw new FormatException("message has no keys");
            first = obj.First();
        }
        catch (ArgumentException)
        {
            throw new FormatException("message has duplicate keys");
        }
        var (name, payload) = first;
        return payload switch
        {
            null => (name, null),
            JsonObject o => (name, o),
            _ => throw new FormatException($"{name}: payload is not an object"),
        };
    }

    /// <summary>An int given as a JSON number or a numeric string; null if absent or not an int.</summary>
    public static int? Int(JsonObject? o, string key) =>
        o?[key] switch
        {
            JsonValue v when v.TryGetValue(out int i) => i,
            JsonValue v when v.TryGetValue(out string? s)
                && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int j) => j,
            _ => null,
        };

    /// <summary>A string value, or the JSON text of a non-string value; null if absent.</summary>
    public static string? Str(JsonObject? o, string key) =>
        o?[key] is JsonValue v ? (v.TryGetValue(out string? s) ? s : v.ToJsonString()) : null;

    public static string Bool(bool b) => b ? "true" : "false";
}
