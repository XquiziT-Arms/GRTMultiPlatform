// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Grt.Core;

namespace Grt.App.Services;

/// <summary>The start-up portable question (<see cref="PortableStart.Plan"/>) and what its answer does. Asked before
/// the main window and any user file, so the answer decides which folder the app then reads.</summary>
public static class PortableQuestions
{
    public sealed record Prompt(string Title, string Message, string[] Buttons);

    public static Prompt Question(PortablePlan plan) => plan.Ask switch
    {
        PortableAsk.CopyLocal => new(Strings.Get("Portable_Title"), Strings.Format("Portable_CopyLocal", plan.From!),
            [Strings.Get("Portable_Copy"), Strings.Get("Portable_StartEmpty")]),
        PortableAsk.CarryOver => new(Strings.Get("Portable_Title"), Strings.Format("Portable_CarryOver", plan.From!),
            [Strings.Get("Portable_Copy"), Strings.Get("Portable_DontCopy")]),
        _ => new(Strings.Get("Portable_Title"), Strings.Get("Portable_Choose"),
            [Strings.Get("Portable_Local"), Strings.Get("Portable_Portable")]),
    };

    /// <summary>The user folder whose session (GUI language) the question <paramref name="plan"/> is shown with:
    /// the data it offers to copy, else the installed <paramref name="localFolder"/>.</summary>
    public static string SessionFolder(PortablePlan plan, string localFolder) => plan.Ask switch
    {
        PortableAsk.CopyLocal => plan.From!,
        PortableAsk.CarryOver => Path.Combine(plan.From!, UserDb.PortableFolderName),
        _ => localFolder,
    };

    /// <summary>Does what <paramref name="button"/> (0 or 1, -1 = closed without an answer: ask again next start) says.
    /// Returns why a copy or the folder failed, or null.</summary>
    public static string? Apply(PortablePlan plan, int button, string appDir, string localFolder)
    {
        if (button < 0) return null;
        try
        {
            switch (plan.Ask)
            {
                case PortableAsk.CopyLocal when button == 0:
                    PortableStart.CopyLocal(plan.From!, Path.Combine(appDir, UserDb.PortableFolderName));
                    break;
                case PortableAsk.CarryOver when button == 0:
                    PortableStart.CarryOver(plan.From!, appDir);
                    break;
                case PortableAsk.CarryOver when !Directory.Exists(Path.Combine(appDir, UserDb.PortableFolderName)):
                case PortableAsk.ChooseMode when button == 0:
                    PortableStart.Decline(appDir, localFolder);
                    break;
                case PortableAsk.ChooseMode:
                    PortableStart.MakePortable(appDir);
                    break;
            }
            return null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }
}
