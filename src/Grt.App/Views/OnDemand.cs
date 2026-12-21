// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Metadata;

namespace Grt.App.Views;

/// <summary>Builds its <see cref="Template"/> the first time <see cref="When"/> is true and keeps it from then on.
/// A grid row holds every editor and button a field can have, but most rows use two or three of them; building the
/// rest only to hide them made the first show of a tab slow. The built control keeps its own
/// IsVisible binding, so it shows and hides exactly as before. With nothing built it takes no room.</summary>
public sealed class OnDemand : Decorator
{
    public static readonly StyledProperty<bool> WhenProperty =
        AvaloniaProperty.Register<OnDemand, bool>(nameof(When));

    public bool When { get => GetValue(WhenProperty); set => SetValue(WhenProperty, value); }

    IDataTemplate? _template;

    [Content]
    public IDataTemplate? Template { get => _template; set { _template = value; Realize(); } }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == WhenProperty) Realize();
    }

    void Realize()
    {
        if (When && Child == null && _template != null) Child = _template.Build(DataContext);
    }
}
