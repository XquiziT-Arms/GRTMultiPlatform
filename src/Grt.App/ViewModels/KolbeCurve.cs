// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.ComponentModel;
using Grt.Core;

namespace Grt.App.ViewModels;

/// <summary>What the propellant window's vivacity chart needs to draw Kolbe's curve (it always drew
/// Gordon's), and its details to list Kolbe's values: whether Kolbe's model is in use, and a powder's
/// Kolbe values. It follows a model switch and a changed Ba
/// while the window is open (the one from Extras stays open beside the loads).</summary>
public sealed class KolbeCurve : IDisposable
{
    readonly Func<bool> _on, _compare;
    readonly Func<Bnp1PowderStore?> _store;
    readonly Bnp1PowderViewModel? _load;
    readonly INotifyPropertyChanged? _model;
    readonly Bnp1PowderStore? _followed;
    readonly Action<Action> _post;

    /// <param name="on">Kolbe's model is in use (Compare counts too).</param>
    /// <param name="load">A load's picker: the load's own Kolbe values, so its powder's curve is the one the results show.</param>
    /// <param name="model">Announces a switch of the model (MainWindowViewModel.Bnp1Model).</param>
    /// <param name="compare">Compare with Gordon's Reloading Tool is on: the details list both models' values.</param>
    /// <param name="post">To the UI thread: the store can change on a worker (a seed).</param>
    public KolbeCurve(Func<bool> on, Func<Bnp1PowderStore?> store, Bnp1PowderViewModel? load = null,
        INotifyPropertyChanged? model = null, Action<Action>? post = null, Func<bool>? compare = null)
    {
        (_on, _store, _load, _model, _post, _compare) = (on, store, load, model, post ?? (a => a()), compare ?? (() => false));
        if (_model != null) _model.PropertyChanged += OnModelChanged;
        _followed = store();
        if (_followed != null) _followed.Changed += OnStoreChanged;
    }

    /// <summary>The model was switched or a powder's Kolbe values changed.</summary>
    public event Action? Changed;

    public bool IsOn => _on();

    /// <summary>Compare is on while Kolbe's model is in use.</summary>
    public bool Compares => _on() && _compare();

    /// <summary>Kolbe's values of the powder in <paramref name="entry"/> (a database entry as a load): the load's own when
    /// it is the load's powder, else the saved or starting ones. Its ChartBa is null when there are none yet.</summary>
    public Bnp1PowderViewModel For(LoadDocument entry) =>
        _load is { Powder: { } mine } && mine.Equals(Bnp1PowderViewModel.PowderOf(entry))
            ? _load
            : new Bnp1PowderViewModel(entry, _store) { IsVisible = true };

    void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainWindowViewModel.Bnp1Model) or nameof(MainWindowViewModel.CompareGrt)) Changed?.Invoke();
    }

    void OnStoreChanged() => _post(() => Changed?.Invoke());

    public void Dispose()
    {
        if (_model != null) _model.PropertyChanged -= OnModelChanged;
        if (_followed != null) _followed.Changed -= OnStoreChanged;
    }
}
