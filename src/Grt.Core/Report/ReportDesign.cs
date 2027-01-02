// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

namespace Grt.Core.Report;

/// <summary>A designed report (GMP's own): named sections of chosen values, saved as a <c>.gmpreport</c>
/// JSON file by <see cref="ReportDesigns"/>. The App turns it into report markup.</summary>
public sealed class ReportDesign
{
    public string Name { get; set; } = "";
    public List<ReportSection> Sections { get; set; } = [];

    public ReportDesign Clone() => new() { Name = Name, Sections = Sections.Select(s => s.Clone()).ToList() };
}

/// <summary>A heading and its items, laid out <see cref="Columns"/> label/value pairs per row (1-3).</summary>
public sealed class ReportSection
{
    public const int MaxColumns = 3;
    int _columns = 1;

    public string Heading { get; set; } = "";
    public int Columns { get => _columns; set => _columns = Math.Clamp(value, 1, MaxColumns); }
    public List<ReportItem> Items { get; set; } = [];
    /// <summary>Each label column's width in percent of the page (1-100); null = automatic.</summary>
    public int? LabelWidth { get => _label; set => _label = Percent(value); }
    /// <summary>Each value column's width in percent of the page (1-100); null = automatic.</summary>
    public int? ValueWidth { get => _value; set => _value = Percent(value); }
    int? _label, _value;
    /// <summary>The section starts on a new printed (PDF) page; nothing changes on screen. Left out of the file when off,
    /// so a design without page breaks is written as before.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NewPage { get; set; }

    static int? Percent(int? value) => value is { } v ? Math.Clamp(v, 1, 100) : null;

    public ReportSection Clone() => new()
    {
        Heading = Heading, Columns = Columns, LabelWidth = LabelWidth, ValueWidth = ValueWidth, NewPage = NewPage, Items = Items.Select(i => i.Clone()).ToList(),
    };
}

/// <summary>One value: <see cref="Key"/> names it (<c>field:caliber.casevol</c>, <c>result:MaxPressure</c>,
/// <c>file:name</c>, <c>load:ladderlist</c>, <c>notes</c>, <c>image:drawing</c>, <c>picture:&lt;name&gt;</c>,
/// <c>text</c>); a key this version doesn't know is kept and skipped. <see cref="Label"/> and <see cref="Decimals"/>
/// override the panel's (null: as the panel).</summary>
public sealed class ReportItem
{
    /// <summary>A line of fixed text: <see cref="Label"/> on the left, <see cref="Text"/> on the right (the CIP legends).</summary>
    public const string TextKey = "text";

    public string Key { get; set; } = "";
    public string? Label { get; set; }
    public int? Decimals { get; set; }
    /// <summary>A <see cref="TextKey"/> item's text; <c>**//x//**</c> in it prints bold italic, nothing else is markup.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? Text { get; set; }
    /// <summary>A new printed (PDF) page starts at this item; nothing changes on screen. Left out of the file
    /// when off, so a design without item page breaks is written as before.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool NewPage { get; set; }
    /// <summary>A <c>tabs:marked</c> item: every printed tab after the first starts a new printed (PDF) page; nothing
    /// changes on screen. Left out of the file when off.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
    public bool EachTabNewPage { get; set; }

    public ReportItem Clone() => new() { Key = Key, Label = Label, Decimals = Decimals, Text = Text, NewPage = NewPage, EachTabNewPage = EachTabNewPage };
}
