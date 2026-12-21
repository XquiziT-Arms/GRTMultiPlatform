// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Text.Json;
using System.Text.Unicode;
using Grt.Core;

// GMP's LocaleFile does the reading and writing, so % escapes and the file layout stay as the
// translation editor has them. Texts written here are first translations (not Edited).
const string Usage = """
    usage:
      locale-texts english <translated-from.json> <out.json>
          every English text to translate, {id: text} (empty ones left out)
      locale-texts write <out.locale> <code> <texts.json>
          a whole language file from {id: text}
      locale-texts add <file.locale> <code> <id> <text> [<id> <text> ...]
          adds or replaces texts in a language file (a new file when there is none); checked texts are kept
    """;

try
{
    return Run(args);
}
catch (Exception e) when (e is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
{
    Console.Error.WriteLine("error: " + e.Message);
    return 1;
}

static int Run(string[] args)
{
switch (args.Length > 0 ? args[0] : "")
{
    case "english" when args.Length == 3:
    {
        var sorted = new SortedDictionary<string, string>(ReadJson(args[1]).Where(t => t.Value.Trim().Length > 0)
            .ToDictionary(t => t.Key, t => t.Value, StringComparer.Ordinal), StringComparer.Ordinal);
        File.WriteAllText(args[2], JsonSerializer.Serialize(sorted, new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.Create(UnicodeRanges.All),
        }));
        Console.WriteLine($"{sorted.Count} texts → {args[2]}");
        return 0;
    }
    case "write" when args.Length == 4:
        return Save(args[1], args[2], ReadJson(args[3]));
    case "add" when args.Length >= 5 && args.Length % 2 == 1:
    {
        var added = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 3; i + 1 < args.Length; i += 2)
            added[args[i]] = args[i + 1].Length > 0 ? args[i + 1] : throw new InvalidDataException(args[i] + " has no text");
        CheckIds(added.Keys);
        var file = File.Exists(args[1]) ? LocaleFile.Load(args[1]) : LocaleFile.FromTexts(args[2], added);
        if (file.Code != args[2]) throw new InvalidDataException($"{args[1]} is {file.Code}, not {args[2]}");
        // texts someone has checked (Edited) stay as they are, the rest become the new first translations
        foreach (var id in added.Keys.Where(id => file.Find(id)?.Edited == true))
            Console.WriteLine($"kept the checked text of {id}");
        file.Prefill(LocaleFile.FromTexts(args[2], added), _ => true);
        var written = file.Save(args[1]);
        Console.WriteLine($"{file.Code}: {file.Count} texts, {file.EditedCount} edited → {written}");
        return 0;
    }
    default:
        return Fail();
}
}

static int Save(string path, string code, IReadOnlyDictionary<string, string> texts)
{
    CheckIds(texts.Keys);
    var written = LocaleFile.FromTexts(code, texts).Save(path);
    var back = LocaleFile.Load(written);
    Console.WriteLine($"{back.Code}: {back.Count} texts, {back.EditedCount} edited → {written}");
    return back.Count == texts.Count ? 0 : 1;
}

// LocaleFile keeps only Group.kName ids and would drop the others without a word
static void CheckIds(IEnumerable<string> ids)
{
    var bad = ids.Where(id => id.IndexOf('.') is var dot && (dot <= 0 || dot + 1 >= id.Length || id[dot + 1] != 'k')).ToList();
    if (bad.Count > 0) throw new InvalidDataException("ids must be Group.kName: " + string.Join(", ", bad));
}

static Dictionary<string, string> ReadJson(string path) =>
    JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path))
    ?? throw new InvalidDataException(path + " is not {id: text}");

static int Fail()
{
    Console.Error.WriteLine(Usage);
    return 2;
}
