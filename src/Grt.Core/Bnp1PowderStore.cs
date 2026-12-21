// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Xml.Linq;
using Grt.Engine;

namespace Grt.Core;

/// <summary>One powder in the BNP1 store. <paramref name="Source"/> is "fitted", "user" or one of <see cref="Bnp1Book"/>'s
/// starting sources (never saved; <paramref name="FittedFrom"/> is then the maker and name in the book, or in Gordon's
/// database for a powder that is not in it). "seeded from GRT" is only in files written by older versions: such an entry is
/// kept in the file but no longer used (a seed goes with the load).</summary>
public sealed record Bnp1Entry(Bnp1Base Base, double Ba, string Source, string? FittedFrom, DateTime Date)
{
    public const string SeededSource = "seeded from GRT";
    /// <summary>Kolbe's book value as it stands; no longer a starting entry (those are fitted or
    /// <see cref="BookLessSource"/>), kept so an older value still reads as starting.</summary>
    public const string BookSource = "book";
    /// <summary>A starting Ba fitted to the max loads of Hodgdon's 2024 and 2017 Annual Manuals (bnp1-hodgdon-fit.csv for
    /// Hodgdon's powders, bnp1-imr-winchester-fit.csv for IMR's and Winchester's, which those manuals also publish,
    /// bnp1-hodgdon-manual-fit.csv for powders not in Kolbe's book).</summary>
    public const string HodgdonSource = "Hodgdon load data";
    /// <summary>A starting Ba fitted to the max loads of Vihtavuori's 2026 Reloading Guide (bnp1-vihtavuori-fit.csv;
    /// N565, not in Kolbe's book, bnp1-vihtavuori-guide-fit.csv).</summary>
    public const string VihtavuoriSource = "Vihtavuori load data";
    /// <summary>A starting Ba fitted to the max loads of the Lyman Reloading Handbook, 44th edition (bnp1-lyman-fit.csv).</summary>
    public const string LymanSource = "Lyman load data";
    /// <summary>A starting Ba fitted to the max loads of Alliant's 2023 Reloader's Guide (bnp1-alliant-fit.csv).</summary>
    public const string AlliantSource = "Alliant load data";
    /// <summary>A starting Ba fitted to the max loads of the Western Powders Handloading Guide 8.0: Ramshot's powders
    /// (bnp1-western-fit.csv) and Accurate's (bnp1-accurate-fit.csv).</summary>
    public const string WesternSource = "Western load data";
    /// <summary>A starting Ba fitted to the max loads of Explosia's 2020 reloading guide, Lovex's powders
    /// (bnp1-explosia-fit.csv).</summary>
    public const string ExplosiaSource = "Explosia load data";
    /// <summary>A starting Ba fitted to the max loads of ADI's 2013 Handloaders' Guide (bnp1-adi-fit.csv).</summary>
    public const string AdiSource = "ADI load data";
    /// <summary>A starting Ba fitted to the max loads of Reload Swiss's 2025 load data guide, its own range tests
    /// (bnp1-reload-swiss-fit.csv).</summary>
    public const string ReloadSwissSource = "Reload Swiss load data";
    /// <summary>A starting Ba fitted to the max loads of Vectan's load data (bnp1-vectan-fit.csv).</summary>
    public const string VectanSource = "Vectan load data";
    /// <summary>A starting Ba fitted to the max loads of Somchem's online load data (somchemreload.com, fetched;
    /// bnp1-somchem-fit.csv).</summary>
    public const string SomchemSource = "Somchem load data";
    /// <summary>A starting Ba fitted to the max loads of RWS's online load data (bnp1-rws-fit.csv).</summary>
    public const string RwsSource = "RWS load data";
    /// <summary>A starting Ba fitted to the max loads of Shooters World's 2023 Reload Guide
    /// (bnp1-shooters-world-fit.csv).</summary>
    public const string ShootersWorldSource = "Shooters World load data";

    /// <summary>Every source of a starting Ba fitted to a maker's or a handbook's load data.</summary>
    public static readonly IReadOnlyList<string> LoadDataSources = [HodgdonSource, VihtavuoriSource, LymanSource,
        AlliantSource, WesternSource, ExplosiaSource, AdiSource, ReloadSwissSource, VectanSource, SomchemSource, RwsSource,
        ShootersWorldSource];
    /// <summary>A starting Ba of a powder no load data fits yet: Kolbe's book value less 3% (<see
    /// cref="Bnp1Book.BookLessFactor"/>), the book's vivacity taken as holding at the burn law's reference pressure.</summary>
    public const string BookLessSource = "book less 3%";
    /// <summary>A default Ba changed with the Editor's password (<see cref="Bnp1PowderStore.SetDefault"/>); never a User line.</summary>
    public const string EditedSource = "edited default";

    /// <summary>A User line's id in the store (made by <see cref="Bnp1PowderStore.SetLine"/>); null = not a line.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Id { get; init; }

    /// <summary>A User line's short name ("Krieger-1 284 Shehane"), which a load that uses it keeps; null = unnamed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; init; }

    /// <summary>The model's Covolume when this Ba was calibrated; null = not known (a typed Ba, or a line from before).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? Covolume { get; init; }

    /// <summary>The model's heat loss factor when this Ba was calibrated (1 = 100%); null = not known.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public double? HeatLoss { get; init; }

    /// <summary>A User line's own note; null = none (the list then shows the powder's, from the base table).</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Note { get; init; }

    /// <summary>When the line was last renamed or its note changed; null = never. <see cref="Date"/> stays the day its Ba was made, which decides
    /// the newest line; Extras ▸ Bring back changes… looks at the later of the two.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTime? NameDate { get; init; }

    /// <summary>The later of <see cref="Date"/> and <see cref="NameDate"/>.</summary>
    internal DateTime Changed => NameDate is { } n && n > Date ? n : Date;
}

/// <summary>Kolbe's powders (base and Ba each), one JSON file per user. Never touches GRT's database or load files.
/// Each powder has at most one default (<see cref="Default"/>: the starting value of <see cref="Bnp1Book"/>, not saved, or
/// the one the Editor put in its place) and any number of the user's own lines (<see cref="Lines"/>: typed or calibrated,
/// each with a name). A load uses the line picked for it, which its file keeps
/// (<see cref="Bnp1LoadBa"/>), else the default. A powder without a default: a load that already runs on a seed stays on it
/// (a line added later never changes a load that didn't pick it), another takes the newest User line (<see cref="Uses"/>).
/// With none of these the load is seeded:
/// Ba is found so BNP1 gives the load's GRT muzzle speed. A seed goes with the load: the load file keeps it (<see
/// cref="Bnp1LoadSeed"/>, put there by
/// <see cref="KeepSeedIn"/>), and memory keeps it under the powder and every engine input of the load (barrel, charge,
/// case, projectile, powder values), for the current <see cref="SeedSettings"/> (heat loss and covolume included), so a new barrel or
/// charge is seeded again and typing back an earlier value finds its seed without running it again. Never in this
/// store's file.</summary>
public sealed class Bnp1PowderStore
{
    const int Version = 2;
    const int MaxRuns = 40;
    const double SpeedTolerance = 0.0005;
    /// <summary>The most per-load seeds kept in memory; the oldest goes first.</summary>
    internal const int MaxSeeds = 256;

    static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    readonly string path;
    readonly object gate = new();
    // Writes take writeGate (always before gate) and go to disk one at a time, in order, outside gate; a write
    // changes the data only after the file has it. Readers take gate alone, so they never wait on the disk.
    readonly object writeGate = new();
    Data data = new();
    readonly Dictionary<string, TaskCompletionSource<Bnp1Powder?>> inflight = new();   // one seed per load at a time
    // the per-load seeds (null = the seed failed), never saved, for these SeedSettings; shared by the documents and the
    // bulk tools. seedOrder is their age, for MaxSeeds; generation counts the clears, so a seed made before one is not kept.
    readonly Dictionary<string, Bnp1Powder?> seeds = new();
    readonly Queue<string> seedOrder = new();
    int generation;
    Settings seedSettings = new();
    string seedText = LoadInputs.Of(SeedPart(new Settings()));   // SeedPart(seedSettings) as text, for a load's own seed
    // the file exists but could not be read (locked, no access): saving would wipe it, so a save reads it first
    bool unread;
    // the file is from before the User lines (Version 1): the first save keeps a copy of it
    bool oldFile;

    Bnp1PowderStore(string path) => this.path = path;

    /// <summary>Raised after a save (Set or a new seed), outside the lock.</summary>
    public event Action? Changed;

    /// <summary>The caller's settings; a seed runs GRT and BNP1 with a copy of these (model and resolver replaced).</summary>
    /// <remarks>Setting it forgets the seeds and failures when anything a seed uses changed (the heat loss, the covolume,
    /// an engine switch); a new model, Compare with GRT or resolver alone keeps them.</remarks>
    public Settings SeedSettings
    {
        get { lock (gate) return seedSettings; }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            lock (gate)
            {
                bool same = SeedPart(value) == SeedPart(seedSettings);
                seedSettings = value;
                if (same) return;
                seedText = LoadInputs.Of(SeedPart(value));
                seeds.Clear();
                seedOrder.Clear();
                generation++;
            }
        }
    }

    /// <summary>What of <paramref name="s"/> a seed's result depends on: all but the model, Compare and the resolver,
    /// which the seed replaces.</summary>
    static Settings SeedPart(Settings s) => s with { Model = InteriorModel.Grt, CompareGrt = false, Bnp1Powder = null };

    /// <summary>Replaces the GRT seeding (tests); null = the normal seed.</summary>
    internal Func<XDocument, Bnp1Powder?>? SeedFunc { get; set; }

    public static string DefaultFile() => Path.Combine(UserDb.DefaultFolder(), "bnp1-powders.json");

    /// <summary>The copy of a Version 1 file kept beside it before the first save with User lines.</summary>
    internal const string BeforeLinesName = "bnp1-powders before User lines.json";

    /// <summary>The same text as the file, written beside it at each save. A GMP from before the User lines keeps only one
    /// entry per powder when it saves the file; the other lines and the changed defaults then come back from here
    /// (<see cref="ParseWithCopy"/>).</summary>
    internal const string CopyName = "bnp1-powders User lines.json";

    sealed class FileModel
    {
        public int Version { get; set; } = Bnp1PowderStore.Version;
        /// <summary>Version 1's one entry per powder. Version 2 writes each powder's newest User line here too, so an older
        /// GMP still finds it, and the entries GMP keeps but no longer uses.</summary>
        public Dictionary<string, Bnp1Entry>? Powders { get; set; }
        /// <summary>Version 2: every User line, oldest first.</summary>
        public Dictionary<string, List<Bnp1Entry>>? Lines { get; set; }
        /// <summary>Version 2: the defaults changed with the Editor's password.</summary>
        public Dictionary<string, Bnp1Entry>? Defaults { get; set; }
    }

    /// <summary>What the file holds, by powder key. Never changed once it is the store's: a save changes a copy.</summary>
    sealed class Data
    {
        public readonly Dictionary<string, List<Bnp1Entry>> Lines = new();
        public readonly Dictionary<string, Bnp1Entry> Defaults = new();
        /// <summary>Entries kept in the file but not used: "seeded from GRT", a starting value an old version saved.</summary>
        public readonly Dictionary<string, Bnp1Entry> Unused = new();

        public Data Copy()
        {
            var d = new Data();
            foreach (var (k, l) in Lines) d.Lines[k] = [.. l];
            foreach (var (k, e) in Defaults) d.Defaults[k] = e;
            foreach (var (k, e) in Unused) d.Unused[k] = e;
            return d;
        }

        /// <summary>The powder's newest User line (the last one added of the same date); null when it has none.</summary>
        public Bnp1Entry? Newest(string k)
        {
            Bnp1Entry? best = null;
            foreach (var e in Lines.GetValueOrDefault(k) ?? [])
                if (best is null || e.Date >= best.Date) best = e;
            return best;
        }

        /// <summary>Puts the line in place of the one with its id, else adds it (with a new id when it has none).</summary>
        public Bnp1Entry Put(string k, Bnp1Entry e)
        {
            e = e with
            {
                Id = e.Id ?? Guid.NewGuid().ToString("N")[..12],
                Name = string.IsNullOrWhiteSpace(e.Name) ? null : e.Name.Trim(),
                Note = string.IsNullOrWhiteSpace(e.Note) ? null : e.Note.Trim(),
            };
            if (!Lines.TryGetValue(k, out var list)) Lines[k] = list = [];
            int i = list.FindIndex(x => x.Id == e.Id);
            if (i < 0) list.Add(e); else list[i] = e;
            return e;
        }

        /// <summary><see cref="Put"/>, but an entry without an id takes the place of the powder's last unnamed line, and a
        /// "seeded from GRT" one or a starting value is kept without being a line.</summary>
        public void PutUnnamed(string k, Bnp1Entry e)
        {
            if (e.Source == Bnp1Entry.SeededSource || Bnp1Book.IsStarting(e)) { Unused[k] = e; return; }
            Put(k, e.Id is null && e.Name is null && Lines.GetValueOrDefault(k)?.FindLast(x => x.Name is null) is { } old
                ? e with { Id = old.Id } : e);
        }

        public bool Drop(string k, Predicate<Bnp1Entry> which)
        {
            if (!Lines.TryGetValue(k, out var list) || list.RemoveAll(which) == 0) return false;
            if (list.Count == 0) Lines.Remove(k);
            return true;
        }
    }

    internal static string KeyOf(PowderName p) => (p.Maker + "|" + p.Name).ToLowerInvariant();

    /// <summary>The powder of a key (maker|name; no bar = no maker).</summary>
    internal static PowderName PowderOfKey(string key)
    {
        var bar = key.IndexOf('|');
        return new PowderName(bar < 0 ? "" : key[..bar], bar < 0 ? key : key[(bar + 1)..]);
    }

    /// <summary>The base Kolbe's model takes for a powder without an entry: the base table's
    /// (<see cref="Bnp1BaseTable.Current"/>), a user's copy "&lt;powder&gt; (…)" its parent's (the parent's entry first), a
    /// maker's code rule, Qex's guess last.</summary>
    public Bnp1BaseChoice BaseFor(PowderName p, double qex, bool inDb = false) =>
        BaseTable.Resolve(p, qex, parent => Get(parent)?.Base, inDb);

    Bnp1BaseTable? baseTable;

    /// <summary>The base table this store's seeds and the Kolbe powders list use: <see cref="Bnp1BaseTable.Current"/>
    /// unless set (tests). The starting values' base always follows <see cref="Bnp1BaseTable.Current"/>.</summary>
    public Bnp1BaseTable BaseTable
    {
        get => Volatile.Read(ref baseTable) ?? Bnp1BaseTable.Current;
        set => Volatile.Write(ref baseTable, value);
    }

    /// <summary>The base table changed (Kolbe powders ▸ Import… or a base edited with Edit database on):
    /// forgets the seeds in memory (they were seeded with the old base) and raises <see cref="Changed"/>, so the loads
    /// compute again.</summary>
    public void BaseTableChanged()
    {
        lock (gate)
        {
            seeds.Clear();
            seedOrder.Clear();
            generation++;
        }
        Changed?.Invoke();
    }

    static bool Usable(Bnp1Entry? e) => e is { Source: not null } && double.IsFinite(e.Ba) && e.Ba > 0 && Enum.IsDefined(e.Base);

    /// <summary>Reads the file. Missing = empty. Unreadable = a copy is kept as ".bad" and the store starts empty.</summary>
    public static Bnp1PowderStore Load(string path)
    {
        var store = new Bnp1PowderStore(path);
        try { store.ReadFile(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { store.unread = true; }
        return store;
    }

    /// <summary>Takes the file's usable entries. Missing = nothing. Unparsable = a ".bad" copy is kept and the store stays
    /// empty. A file that can't be read throws (IOException, UnauthorizedAccessException).</summary>
    void ReadFile()
    {
        if (!File.Exists(path)) return;
        string text = BoundedFile.ReadAllText(path);
        try
        {
            (data, int version) = ParseWithCopy(path, text);
            oldFile = version < Version;
        }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException)
        {
            try { File.Copy(path, path + ".bad", overwrite: true); } catch (Exception c) when (c is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary><see cref="Parse"/>, and for a file an older GMP saved over a Version 2 one: the lines and changed defaults of
    /// the copy beside it (<see cref="CopyName"/>), plus what the older GMP added or changed, as lines of their own. A line
    /// deleted there comes back: the older GMP showed one entry per powder, so its file can't tell a deleted line from one
    /// it never knew. A copy that can't be read is as none.</summary>
    static (Data Data, int Version) ParseWithCopy(string path, string text)
    {
        var (d, version) = Parse(text);
        if (version >= Version) return (d, version);
        var copy = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, CopyName);
        Data full;
        try
        {
            if (!File.Exists(copy)) return (d, version);
            (full, int copyVersion) = Parse(BoundedFile.ReadAllText(copy));
            if (copyVersion < Version) return (d, version);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return (d, version);
        }
        foreach (var (k, list) in d.Lines)
            foreach (var e in list)
                if (full.Lines.GetValueOrDefault(k)?.Any(x => (x.Base, x.Ba, x.Source, x.Date) == (e.Base, e.Ba, e.Source, e.Date)) != true)
                    full.Put(k, e);
        full.Unused.Clear();
        foreach (var (k, e) in d.Unused) full.Unused[k] = e;
        return (full, version);
    }

    /// <summary>The file's usable entries. A Version 1 file's entry of a powder becomes its one User line.</summary>
    static (Data Data, int Version) Parse(string text)
    {
        var model = JsonSerializer.Deserialize<FileModel>(text, Json) ?? throw new JsonException("empty");
        var d = new Data();
        foreach (var (key, list) in model.Lines ?? [])
            foreach (var e in list ?? [])
                if (Usable(e)) d.Put(key.ToLowerInvariant(), e.Id is null ? e with { Id = IdOf(key.ToLowerInvariant(), e) } : e);
        foreach (var (key, e) in model.Powders ?? [])
        {
            if (!Usable(e)) continue;
            var k = key.ToLowerInvariant();
            if (e.Source == Bnp1Entry.SeededSource || Bnp1Book.IsStarting(e)) d.Unused[k] = e;
            else if (model.Lines is null) d.Put(k, e with { Id = e.Id ?? IdOf(k, e) });
        }
        foreach (var (key, e) in model.Defaults ?? [])
            if (Usable(e)) d.Defaults[key.ToLowerInvariant()] = e;
        return (d, model.Lines is null ? 1 : model.Version);
    }

    /// <summary>The id of an entry saved before lines had one: from what it holds, so two copies of one file agree
    /// (Extras ▸ Bring back changes…).</summary>
    static string IdOf(string key, Bnp1Entry e) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Create(CultureInfo.InvariantCulture, $"{key}\n{e.Base}\n{e.Ba:R}\n{e.Source}\n{e.Date:O}"))))[..12].ToLowerInvariant();

    /// <summary>The powder's newest User line under <paramref name="key"/> (maker|name, lower case), else the old entry the
    /// file keeps without using it; null when none.</summary>
    public Bnp1Entry? Saved(string key)
    {
        lock (gate) { TryMergeUnread(); return data.Newest(key) ?? data.Unused.GetValueOrDefault(key); }
    }

    /// <summary>Another copy's newest User line of each powder, only read: a missing or unparsable file is empty and
    /// nothing is written beside it. Throws when the file can't be read.</summary>
    public static IReadOnlyDictionary<string, Bnp1Entry> ReadSaved(string path) =>
        ReadLines(path).GroupBy(x => x.Key).ToDictionary(g => g.Key, g => g.MaxBy(x => x.Line.Date).Line);

    /// <summary>Another copy's User lines (Extras ▸ Bring back changes…), read as <see cref="ReadSaved"/> does.</summary>
    public static IReadOnlyList<(string Key, Bnp1Entry Line)> ReadLines(string path)
    {
        if (!File.Exists(path)) return [];
        try { return ParseWithCopy(path, BoundedFile.ReadAllText(path)).Data.Lines.SelectMany(x => x.Value.Select(e => (x.Key, e))).ToList(); }
        catch (Exception e) when (e is JsonException or NotSupportedException or InvalidOperationException) { return []; }
    }

    /// <summary>Puts each entry in place of the User line with its id, else adds it, in one save (Extras ▸ Bring back
    /// changes…); the other lines stay. An entry without an id is saved as <see cref="Set"/> does. The number brought in.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public int BringIn(IReadOnlyCollection<(string Key, Bnp1Entry Entry)> powders)
    {
        var usable = powders.Where(x => Usable(x.Entry)).ToList();
        if (usable.Count == 0) return 0;
        Change(d => { foreach (var (k, e) in usable) d.PutUnnamed(k.ToLowerInvariant(), e); return true; });
        return usable.Count;
    }

    /// <summary>The powder's User lines, oldest first; [] when it has none.</summary>
    public IReadOnlyList<Bnp1Entry> Lines(PowderName p) => LinesOf(KeyOf(p));

    internal IReadOnlyList<Bnp1Entry> LinesOf(string key)
    {
        lock (gate) { TryMergeUnread(); return data.Lines.TryGetValue(key, out var l) ? [.. l] : []; }
    }

    /// <summary>Every powder's User lines by key (maker|name, lower case), oldest first.</summary>
    public IReadOnlyDictionary<string, IReadOnlyList<Bnp1Entry>> AllLines()
    {
        lock (gate) { TryMergeUnread(); return data.Lines.ToDictionary(x => x.Key, x => (IReadOnlyList<Bnp1Entry>)[.. x.Value]); }
    }

    /// <summary>Saves a User line: in place of the one with its <see cref="Bnp1Entry.Id"/>, else as a new one. The line as
    /// saved (with its id).</summary>
    /// <exception cref="ArgumentOutOfRangeException">Ba is not a positive finite number, or the base is unknown.</exception>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public Bnp1Entry SetLine(PowderName p, Bnp1Entry line)
    {
        if (!Usable(line)) throw new ArgumentOutOfRangeException(nameof(line), "Ba must be a positive number.");
        Bnp1Entry saved = line;
        Change(d => { saved = d.Put(KeyOf(p), line); return true; });
        return saved;
    }

    /// <summary>Deletes one User line. False when it is not there.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public bool RemoveLine(PowderName p, string id) => RemoveLines([(p, id)]) == 1;

    /// <summary>Deletes several User lines in one save. The number deleted.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public int RemoveLines(IEnumerable<(PowderName Powder, string Id)> lines)
    {
        int n = 0;
        var gone = lines.ToList();
        Change(d => { n = gone.Count(x => d.Drop(KeyOf(x.Powder), e => e.Id == x.Id)); return n > 0; });
        return n;
    }

    /// <summary>A name no other User line of the powder has: <paramref name="name"/>, else with " 2", " 3" … after it.</summary>
    public string FreeName(PowderName p, string name, string? exceptId = null)
    {
        name = name.Trim();
        var taken = Lines(p).Where(e => e.Id != exceptId && e.Name is not null).Select(e => e.Name!).ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        if (!taken.Contains(name)) return name;
        for (int i = 2; ; i++)
            if (!taken.Contains($"{name} {i}")) return $"{name} {i}";
    }

    /// <summary>The powder's default: the Editor's (<see cref="SetDefault"/>), else the starting value as issued
    /// (<see cref="Bnp1Book"/>); null when it has none (it is seeded per load). Its base is always the base table's.</summary>
    public Bnp1Entry? Default(PowderName p)
    {
        lock (gate) { TryMergeUnread(); return DefaultOf(KeyOf(p)); }
    }

    Bnp1Entry? DefaultOf(string k) =>
        data.Defaults.TryGetValue(k, out var e)
            ? BaseTable.Find(PowderOfKey(k)) is { } row && row.Base != e.Base ? e with { Base = row.Base } : e
            : Bnp1Book.GetKey(k);

    /// <summary>True when the Editor changed the powder's default.</summary>
    public bool IsDefaultEdited(PowderName p)
    {
        lock (gate) { TryMergeUnread(); return data.Defaults.ContainsKey(KeyOf(p)); }
    }

    /// <summary>Changes defaults (only with the Editor's password on: the caller checks), in one save; a null Ba puts the one
    /// as issued back. The number changed.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Ba is not a positive finite number, or the base is unknown.</exception>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public int SetDefaults(IEnumerable<(PowderName Powder, Bnp1Base Base, double? Ba)> changes)
    {
        var list = changes.ToList();
        var now = DateTime.UtcNow;
        Bnp1Entry Entry(Bnp1Base b, double ba) => new(b, ba, Bnp1Entry.EditedSource, null, now);
        if (list.Any(x => x.Ba is { } ba && !Usable(Entry(x.Base, ba)))) throw new ArgumentOutOfRangeException(nameof(changes), "Ba must be a positive number.");
        int n = 0;
        Change(d =>
        {
            n = 0;
            foreach (var (p, b, ba) in list)
            {
                var k = KeyOf(p);
                if (ba is { } v) { d.Defaults[k] = Entry(b, v); n++; }
                else if (d.Defaults.Remove(k)) n++;
            }
            return n > 0;
        });
        return n;
    }

    /// <summary><see cref="SetDefaults"/> for one powder.</summary>
    public void SetDefault(PowderName p, Bnp1Base kind, double? ba) => SetDefaults([(p, kind, ba)]);

    /// <summary>The powder's entry without a load: its default, else its newest User line, else null. What a load runs on is
    /// <see cref="For"/>: without a default it may be the load's seed.</summary>
    public Bnp1Entry? Get(PowderName p)
    {
        lock (gate) { TryMergeUnread(); return Find(KeyOf(p)); }
    }

    /// <summary><see cref="Get"/> by key (under the lock).</summary>
    Bnp1Entry? Find(string k) => DefaultOf(k) ?? data.Newest(k);

    /// <summary>Under gate: what a load without its own Ba runs on, as far as it is known without seeding: the powder's
    /// default; else the load's seed (the one its file keeps, else memory's; its source is
    /// <see cref="Bnp1Entry.SeededSource"/>); else the newest User line, unless the load ran on a seed before (its file
    /// keeps one made for another barrel, charge or setting) that can be made again. Null = seed it, or nothing.</summary>
    Bnp1Entry? Uses(XDocument load, string k, string sk)
    {
        if (DefaultOf(k) is { } d) return d;
        if ((Own(load, sk) ?? seeds.GetValueOrDefault(sk)) is { } seed)
            return new(seed.Base, seed.Ba, Bnp1Entry.SeededSource, null, DateTime.MinValue);
        return seeds.ContainsKey(sk) || !Bnp1LoadSeed.Has(load, k) ? data.Newest(k) : null;
    }

    /// <summary>What the load runs on, without seeding: its own Ba (<see cref="Bnp1LoadBa"/>), else the powder's default, else
    /// its seed (source <see cref="Bnp1Entry.SeededSource"/>) or the powder's newest User line. Null when it has no powder
    /// or is not seeded yet.</summary>
    public Bnp1Entry? For(XDocument load)
    {
        string k;
        try { k = KeyOf(PowderModel.From(load).Key); }
        catch (InvalidDataException) { return null; }
        if (Bnp1LoadBa.Read(load, k) is { } own) return own;
        lock (gate)
        {
            TryMergeUnread();
            if (DefaultOf(k) is { } d) return d;   // no seed key needed
        }
        if (SeedKey(load) is not var (_, sk)) return null;
        lock (gate) return Uses(load, k, sk);
    }

    /// <summary>The Ba already seeded for this load (same powder and engine inputs, current <see cref="SeedSettings"/>):
    /// the one the load file keeps, else the one in memory, without seeding; null when the load has its own Ba, the powder
    /// has a default, the load runs on a User line, was not seeded yet or its seed failed.</summary>
    public Bnp1Powder? SeededFor(XDocument load)
    {
        if (SeedKey(load) is not { } sk) return null;
        if (Bnp1LoadBa.Read(load, sk.Powder) is not null) return null;   // The load keeps its own Ba
        lock (gate)
        {
            TryMergeUnread();
            return Uses(load, sk.Powder, sk.Key) is { Source: Bnp1Entry.SeededSource } seed ? Of(seed) : null;
        }
    }

    /// <summary>Puts the User line a powder without a default runs on in the document after a Kolbe compute, so
    /// the load keeps it and gives the same results on another computer: no undo step, not marked changed (the next save
    /// writes it). Nothing when the document already keeps its own Ba for this powder (a store that differs since is the
    /// panel's note, never a silent change), the powder has a default or no User line, the load runs on its seed, or the
    /// document is locked. True when the document got it.</summary>
    public bool KeepBaIn(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Locked) return false;
        var xml = doc.Snapshot();
        string k;
        try { k = KeyOf(PowderModel.From(xml).Key); }
        catch (InvalidDataException) { return false; }
        if (Bnp1LoadBa.Read(xml, k) is not null) return false;
        lock (gate)
        {
            TryMergeUnread();
            if (DefaultOf(k) is not null || !data.Lines.ContainsKey(k)) return false;   // no seed key needed
        }
        if (SeedKey(xml) is not var (_, sk)) return false;
        Bnp1Entry? saved;
        lock (gate) saved = Uses(xml, k, sk);
        if (saved is null || !Bnp1LoadBa.Keeps(saved.Source)) return false;
        return Bnp1LoadBa.WriteQuiet(doc, saved, k);
    }

    /// <summary>Under gate: the seed the load file keeps, when it was made for this load and these settings.</summary>
    /// A seed made with another base than the powder takes now (the Qex guess of an older version, a base table
    /// changed since) is not used: the load is seeded again.
    Bnp1Powder? Own(XDocument load, string seedKey) =>
        Bnp1LoadSeed.Read(load, Bnp1LoadSeed.Check(seedKey, seedText)) is { } kept && kept.Base == SeedBase(load) ? kept : null;

    /// <summary>The base a seed of this load takes (<see cref="BaseFor"/>); Qex's guess when the load can't be read.</summary>
    Bnp1Base SeedBase(XDocument load)
    {
        try
        {
            var (_, p) = GrtLoad.Parse(load);
            return BaseFor(PowderModel.From(load).Key, p.Qex).Base;
        }
        catch (Exception e) when (e is not OperationCanceledException) { return Bnp1Base.Single; }
    }

    /// <summary>Puts the load's seed from memory in the document (on its thread, after a BNP1 compute), so the next
    /// save keeps it in the .grtload: no undo step, not marked changed. Nothing when the load runs on something else (its
    /// own Ba, the powder's default, a User line), the document already keeps this seed, the load was not seeded or the
    /// document is locked. True when the document got it.</summary>
    public bool KeepSeedIn(LoadDocument doc)
    {
        ArgumentNullException.ThrowIfNull(doc);
        if (doc.Locked || SeedKey(doc.Xml) is not var (k, sk)) return false;
        if (Bnp1LoadBa.Read(doc.Xml, k) is not null) return false;   // The load keeps its own Ba, no seed
        Bnp1Powder seed;
        string check;
        lock (gate)
        {
            if (TryMergeUnread() is not null) return false;   // the seed may stand in for a line in the file that can't be read
            if (Uses(doc.Xml, k, sk) is not { Source: Bnp1Entry.SeededSource }) return false;
            check = Bnp1LoadSeed.Check(sk, seedText);
            // A kept seed with another base (an older version's guess) gives way to the new one
            if (seeds.GetValueOrDefault(sk) is not { } known || Bnp1LoadSeed.Read(doc.Xml, check) is { } kept && kept.Base == known.Base)
                return false;
            seed = known;
        }
        return Bnp1LoadSeed.Write(doc, seed, check, k);
    }

    /// <summary>The powder key and the seed key (powder + the load's engine inputs); null when the load has no powder or
    /// can't be read.</summary>
    static (string Powder, string Key)? SeedKey(XDocument load)
    {
        string k;
        try { k = KeyOf(PowderModel.From(load).Key); }
        catch (InvalidDataException) { return null; }
        string inputs;
        try { inputs = LoadInputs.Fingerprint(load); }
        catch (Exception e) when (e is not OperationCanceledException) { inputs = "unreadable"; }
        return (k, k + "\n" + inputs);
    }

    /// <summary>Under gate: keeps a seed (or a failure), dropping the oldest beyond <see cref="MaxSeeds"/>.</summary>
    void Keep(string key, Bnp1Powder? seed)
    {
        if (!seeds.ContainsKey(key)) seedOrder.Enqueue(key);
        seeds[key] = seed;
        while (seedOrder.Count > MaxSeeds) seeds.Remove(seedOrder.Dequeue());
    }

    /// <summary>Saves an entry without choosing a line: in place of the powder's last unnamed User line, else as a new one
    /// (a named line is never overwritten). <see cref="SetLine"/> is the one that knows its line.</summary>
    /// <exception cref="ArgumentOutOfRangeException">Ba is not a positive finite number, or the base is unknown.</exception>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public void Set(PowderName p, Bnp1Entry e)
    {
        if (!Usable(e)) throw new ArgumentOutOfRangeException(nameof(e), "Ba must be a positive number.");
        Change(d => { d.PutUnnamed(KeyOf(p), e); return true; });
    }

    /// <summary>Deletes all the powder's User lines, so every load without its own Ba uses the default. False when it had none.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public bool Remove(PowderName p) => Remove([p]) == 1;

    /// <summary>The user's newest line (theirs or fitted) of each powder by key (maker|name, lower case).</summary>
    public IReadOnlyDictionary<string, Bnp1Entry> OwnEntries()
    {
        lock (gate) { TryMergeUnread(); return data.Lines.Keys.ToDictionary(k => k, k => data.Newest(k)!); }
    }

    /// <summary>How many old "seeded from GRT" entries the file still holds (GMP ignores them).</summary>
    public int OldSeededCount()
    {
        lock (gate) { TryMergeUnread(); return data.Unused.Values.Count(e => e.Source == Bnp1Entry.SeededSource); }
    }

    /// <summary>(Kolbe powders ▸ Remove old seeded entries): deletes only the old "seeded from GRT" lines from the
    /// file, in one save. No <see cref="Changed"/>: nothing used them. The number removed.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public int RemoveOldSeeded()
    {
        int n = 0;
        Change(d =>
        {
            var old = d.Unused.Where(x => x.Value.Source == Bnp1Entry.SeededSource).Select(x => x.Key).ToList();
            foreach (var k in old) d.Unused.Remove(k);
            return (n = old.Count) > 0;
        }, raise: false);
        return n;
    }

    /// <summary><see cref="Remove(PowderName)"/> for several powders in one save; one <see cref="Changed"/>. The number of
    /// powders that had User lines.</summary>
    /// <exception cref="IOException">The file could not be written, or could not be read at start (it is left alone).</exception>
    public int Remove(IEnumerable<PowderName> powders)
    {
        var keys = powders.Select(KeyOf).ToHashSet();
        int n = 0;
        Change(d => (n = keys.Count(d.Lines.Remove)) > 0);
        return n;
    }

    /// <summary>One save: <paramref name="change"/> (false = nothing to do) on a copy of the data, the file, then the copy in
    /// the data's place. Nothing changes when the write fails.</summary>
    bool Change(Func<Data, bool> change, bool raise = true)
    {
        lock (writeGate)
        {
            string text;
            Data next;
            lock (gate)
            {
                var blocked = TryMergeUnread();
                next = data.Copy();
                if (!change(next)) return false;
                if (blocked is not null) throw new IOException($"{path} could not be read, so it was not overwritten ({blocked.Message}).", blocked);
                text = Text(next);
            }
            Write(text);
            lock (gate) data = next;
        }
        if (raise) Changed?.Invoke();
        return true;
    }

    /// <summary>Retries a file that could not be read at start, so its lines are found before anything is seeded (under
    /// the lock; nothing can be saved meanwhile, so nothing is lost). The seeds made meanwhile stood in for lines nobody
    /// could see, so they go. What stopped it, while it still can't be read.</summary>
    Exception? TryMergeUnread()
    {
        if (!unread) return null;
        try
        {
            ReadFile();
            unread = false;
            seeds.Clear();
            seedOrder.Clear();
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e; }
    }

    static string Text(Data d)
    {
        var powders = new Dictionary<string, Bnp1Entry>(d.Unused);
        foreach (var k in d.Lines.Keys) powders[k] = d.Newest(k)!;
        return JsonSerializer.Serialize(new FileModel { Powders = powders, Lines = d.Lines, Defaults = d.Defaults.Count > 0 ? d.Defaults : null }, Json);
    }

    /// <summary>Under writeGate, outside gate: the atomic, flushed write, then the copy for after an older GMP
    /// (<see cref="CopyName"/>); the save stands when only the copy fails.</summary>
    void Write(string text)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(folder);
        var copy = Path.Combine(folder, BeforeLinesName);
        if (oldFile && File.Exists(path) && !File.Exists(copy)) File.Copy(path, copy);
        oldFile = false;
        AtomicFile.WriteAllText(path, text, new UTF8Encoding(false));
        try { AtomicFile.WriteAllText(Path.Combine(folder, CopyName), text, new UTF8Encoding(false)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The <see cref="Settings.Bnp1Powder"/> function: what the load runs on (<see cref="For"/>), else the Ba
    /// seeded from GRT for this load (kept in memory; never in
    /// this store's file). Null when the load has no powder or GRT can't run it. A new seed raises
    /// <see cref="Changed"/>, so the panels show it.</summary>
    public Bnp1Powder? Resolve(XDocument load)
    {
        if (SeedKey(load) is not var (k, sk)) return null;
        if (Bnp1LoadBa.Read(load, k) is { } loadsOwn) return Of(loadsOwn);   // The load's own Ba comes first
        TaskCompletionSource<Bnp1Powder?>? mine = null;
        Task<Bnp1Powder?> theirs;
        Settings settings;
        int gen;
        lock (gate)
        {
            TryMergeUnread();
            if (Uses(load, k, sk) is { } found) return Of(found);
            if (seeds.TryGetValue(sk, out var known)) return known;   // it failed, and there is no User line
            if (inflight.TryGetValue(sk, out var running)) theirs = running.Task;
            else { mine = inflight[sk] = new(); theirs = mine.Task; }
            settings = seedSettings;
            gen = generation;
        }
        // someone else is seeding this load: wait for that one (its exception, e.g. a cancel, is ours too)
        // (this blocks the calling thread for the other seed: Resolve is the engine's synchronous resolver and runs with
        // the compute on a pool thread, never on the UI thread)
        if (mine is null) return theirs.GetAwaiter().GetResult();

        // the seed runs outside the lock, so Get and Set stay quick meanwhile
        Bnp1Powder? seeded, result;
        bool kept = false;
        try
        {
            seeded = SeedFunc is { } f ? f(load) : Seed(load, settings, default);
            lock (gate)
            {
                inflight.Remove(sk);
                if (Uses(load, k, sk) is { } landed) result = Of(landed);   // a default or a line landed meanwhile: it wins
                else
                {
                    if (gen == generation) { Keep(sk, seeded); kept = seeded is not null; }   // else made with old settings: used once
                    result = seeded ?? (data.Newest(k) is { } line ? Of(line) : null);   // a load whose seed can't be made again
                }
            }
        }
        catch (Exception e)
        {
            lock (gate) inflight.Remove(sk);
            mine.SetException(e);
            throw;
        }
        mine.SetResult(result);
        if (kept) Changed?.Invoke();
        return result;
    }

    /// <summary>The resolver for bulk tools (Powder synthesis): <paramref name="s"/> with its store resolver replaced by
    /// <see cref="Resolve(XDocument, bool, CancellationToken)"/> without raising Changed, canceled by <paramref name="ct"/>.
    /// Settings whose resolver is not a store's <see cref="Resolve(XDocument)"/> come back unchanged.</summary>
    public static Settings InMemory(Settings s, CancellationToken ct = default) =>
        s.Bnp1Powder is { Target: Bnp1PowderStore store, Method.Name: nameof(Resolve) }
            ? s with { Bnp1Powder = load => store.Resolve(load, persist: false, ct) }
            : s;

    /// <summary><see cref="Resolve(XDocument)"/> when <paramref name="persist"/>. Otherwise (bulk tools, whose loads are
    /// not the user's): what the load runs on (<see cref="For"/>), else a new seed in the same memory as the documents' (a failed one is not
    /// run again until <see cref="SeedSettings"/> change), without <see cref="Changed"/> and without waiting for a
    /// document's seed. <paramref name="ct"/> stops a running seed (OperationCanceledException, not remembered as a
    /// failure).</summary>
    public Bnp1Powder? Resolve(XDocument load, bool persist, CancellationToken ct = default)
    {
        if (persist) return Resolve(load);
        ct.ThrowIfCancellationRequested();
        if (SeedKey(load) is not var (k, sk)) return null;
        if (Bnp1LoadBa.Read(load, k) is { } kept) return Of(kept);   // The load's own Ba comes first
        Settings settings;
        int gen;
        lock (gate)
        {
            TryMergeUnread();
            if (Uses(load, k, sk) is { } found) return Of(found);
            if (seeds.TryGetValue(sk, out var known)) return known;   // it failed, and there is no User line
            settings = seedSettings;
            gen = generation;
        }
        Bnp1Powder? seeded;
        try { seeded = SeedFunc is { } f ? f(load) : Seed(load, settings, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception)
        {
            lock (gate) if (gen == generation) Keep(sk, null);
            throw;
        }
        lock (gate)
        {
            // a default or a line landed meanwhile, or a document seeded it
            if (Uses(load, k, sk) is { } landed) return Of(landed);
            if (gen == generation) Keep(sk, seeded);   // else made with old settings: use it, don't keep it
            return seeded ?? (data.Newest(k) is { } line ? Of(line) : null);
        }
    }

    /// <summary>The load's powder before any fit or edit of the user's: its default (<see cref="Default"/>),
    /// else the Ba seeded from Gordon's model for this load (the one the load file or memory keeps, else seeded now and
    /// kept in memory like <see cref="Resolve(XDocument, bool, CancellationToken)"/>). The User lines and the load's own Ba
    /// are skipped: Powder Calibration starts its fit here, so a fit never builds on the last one. Null when the load has
    /// no powder or the seed fails.</summary>
    public Bnp1Powder? Original(XDocument load, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if (SeedKey(load) is not var (k, sk)) return null;
        Settings settings;
        int gen;
        lock (gate)
        {
            TryMergeUnread();
            if (DefaultOf(k) is { } shipped) return Of(shipped);
            if (Own(load, sk) is { } own) return own;
            if (seeds.TryGetValue(sk, out var known)) return known;
            settings = seedSettings;
            gen = generation;
        }
        Bnp1Powder? seeded;
        try { seeded = SeedFunc is { } f ? f(load) : Seed(load, settings, ct); }
        catch (OperationCanceledException) { throw; }
        catch (Exception) { return null; }
        lock (gate)
        {
            if (gen != generation) return seeded;
            if (seeds.TryGetValue(sk, out var first)) return first;
            Keep(sk, seeded);
            return seeded;
        }
    }

    static Bnp1Powder Of(Bnp1Entry e) => new(e.Base, e.Ba, e.Source == Bnp1Entry.SeededSource);

    /// <summary>A seed trial's BNP1 result as the relative speed error against <paramref name="target"/>: -1 for "too
    /// slow" (no muzzle speed), null when the trial failed.</summary>
    internal static double? Outcome(Result r, double target)
    {
        if (r.Bnp1TimedOut) return -1;   // the bullet never left the barrel: too slow
        if (r.invalidPressure || r.invalidPropellant) return null;
        // A Ba too low to move the bullet is invalid data with no muzzle speed: that is "too slow", not a failure.
        if (!(r.MuzzleVelocity > 0)) return r.invalidData ? -1 : null;
        return r.MuzzleVelocity / target - 1;
    }

    /// <summary>Finds Ba (bracket x0.25..x4 of the load's GRT Ba, bisection on log Ba) so BNP1's muzzle speed equals GRT's.</summary>
    Bnp1Powder? Seed(XDocument load, Settings caller, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        double target, ba0;
        Bnp1Base baseKind;
        try
        {
            var grt = Interior.Run(load, caller with { Model = InteriorModel.Grt, Bnp1Powder = null });
            if (grt.invalidData || grt.invalidPressure || grt.invalidPropellant || !(grt.MuzzleVelocity > 0)) return null;
            target = grt.MuzzleVelocity;
            var (_, p) = GrtLoad.Parse(load);
            ba0 = p.Ba;
            baseKind = BaseFor(PowderModel.From(load).Key, p.Qex).Base;   // The base table before Qex's guess
        }
        catch (Exception e) when (e is not OperationCanceledException) { return null; }
        if (!(ba0 > 0) || !double.IsFinite(ba0)) return null;

        int runs = 0;
        double? Diff(double ba)
        {
            runs++;
            ct.ThrowIfCancellationRequested();
            var trial = new Bnp1Powder(baseKind, ba, true);
            return Outcome(Interior.Run(load, caller with { Model = InteriorModel.Bnp1, Bnp1Powder = _ => trial }), target);
        }

        double lo = Math.Log(ba0 * 0.25), hi = Math.Log(ba0 * 4);
        if (Diff(Math.Exp(lo)) is not { } dLo || Diff(Math.Exp(hi)) is not { } dHi) return null;
        if (Math.Abs(dLo) <= SpeedTolerance) return new(baseKind, Math.Exp(lo), true);
        if (Math.Abs(dHi) <= SpeedTolerance) return new(baseKind, Math.Exp(hi), true);
        if (Math.Sign(dLo) == Math.Sign(dHi)) return null;
        while (runs < MaxRuns)
        {
            double mid = (lo + hi) / 2;
            if (Diff(Math.Exp(mid)) is not { } d) return null;
            if (Math.Abs(d) <= SpeedTolerance) return new(baseKind, Math.Exp(mid), true);
            if (Math.Sign(d) == Math.Sign(dLo)) lo = mid; else hi = mid;
        }
        return null;
    }
}
