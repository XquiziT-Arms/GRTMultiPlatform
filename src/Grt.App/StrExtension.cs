// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;

namespace Grt.App;

/// <summary>XAML: <c>Text="{l:Str Key}"</c> with <c>xmlns:l="using:Grt.App"</c>. A menu item's header and a
/// button's content keep their Alt letter ("_Save"); every other reader (a tooltip) gets the text without it.</summary>
public sealed class StrExtension : MarkupExtension
{
    public StrExtension(string key) => Key = key;
    public string Key { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var text = Strings.Get(Key);
        var target = serviceProvider.GetService(typeof(IProvideValueTarget)) as IProvideValueTarget;
        return KeepsAccessKey(target?.TargetObject, target?.TargetProperty) ? text : Strings.WithoutAccessKey(text);
    }

    /// <summary>A MenuItem's Header and a Button's Content show the Alt letter; anything else would show the "_".</summary>
    internal static bool KeepsAccessKey(object? target, object? property) =>
        (target, PropertyName(property)) is (MenuItem, "Header") or (Button, "Content");

    static string? PropertyName(object? property) => property switch
    {
        AvaloniaProperty p => p.Name,
        PropertyInfo p => p.Name,
        // Compiled XAML's CLR property (no reflection on the object, so GMP Web's trimmed static build keeps it)
        Avalonia.Data.Core.IPropertyInfo p => p.Name,
        _ => null,
    };
}
