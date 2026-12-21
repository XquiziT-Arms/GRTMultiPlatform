// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.App.Fields;

namespace Grt.App.ViewModels;

public sealed class FieldGroupViewModel
{
    public FieldGroupViewModel(FieldGroupDef def, IReadOnlyList<FieldViewModel> fields)
    {
        Def = def;
        Fields = fields;
        Title = Strings.Get(def.TitleKey);
    }

    public FieldGroupDef Def { get; }
    public string Title { get; }
    public IReadOnlyList<FieldViewModel> Fields { get; }
    public bool HasPicker => Def.DbTable != null;
}
