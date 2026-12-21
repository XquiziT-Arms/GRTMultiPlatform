// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using System.Windows.Input;
using Avalonia.Media;
using Grt.App.ViewModels;

namespace Grt.App.Views;

/// <summary>An appendix tab's header: icon, shortened title (full title as hover text) and the ✕ that closes it.
/// The template binds through Tab, so the label follows a rename.</summary>
public sealed record AppendixHeader(AppendixTabViewModel Tab, Geometry? Icon, ICommand Close)
{
    public string Title => Tab.Title;
    public string ShortTitle => Tab.ShortTitle;
}
