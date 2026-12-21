// Copyright © 2026 XquiziT Arms. Licensed under the GNU General Public License v3.0; see LICENSE and NOTICE.

using Xunit;

namespace Grt.App.Tests;

/// <summary>"We need a short explanation of the limits of lumped parameter internal ballistics models."
/// The formalism help page has a section on where lumped models are weakest, after Limits.</summary>
public sealed class LumpedModelHelpTests
{
    static readonly string Page = Path.Combine(AppContext.BaseDirectory, "help", "en", "doku", "formalism.txt");

    [Fact]
    public void FormalismHelp_ExplainsTheLimitsOfLumpedModels()
    {
        var text = File.ReadAllText(Page);
        int limits = text.IndexOf("===== Limits =====", StringComparison.Ordinal);
        int section = text.IndexOf("===== Where lumped models are weakest =====", StringComparison.Ordinal);
        int related = text.IndexOf("===== Related =====", StringComparison.Ordinal);
        Assert.True(limits >= 0 && section > limits && related > section, $"Limits {limits}, section {section}, Related {related}");

        var body = text[section..related];
        foreach (var point in new[] { "lumped-parameter", "small arms", "not full", "compressed", "ball (spherical)", "published data", "[[en:doku:modellimits|" })
            Assert.Contains(point, body, StringComparison.Ordinal);
    }

    /// <summary>Kolbe's article has its own page, listed on the start page; our own check stands below it under its own heading.</summary>
    [Fact]
    public void ModelLimitsPage_HasTheArticleItsAuthorAndOurCheckApart()
    {
        var dir = Path.GetDirectoryName(Page)!;
        var text = File.ReadAllText(Path.Combine(dir, "modellimits.txt"));
        int author = text.IndexOf("By Geoffrey Kolbe", StringComparison.Ordinal);
        int article = text.IndexOf("remarkably successful for big guns", StringComparison.Ordinal);
        int references = text.IndexOf("===== References =====", StringComparison.Ordinal);
        int check = text.IndexOf("===== GMP's own check =====", StringComparison.Ordinal);
        Assert.True(author >= 0 && article > author && references > article && check > references,
            $"author {author}, article {article}, references {references}, check {check}");
        Assert.DoesNotContain("556", text[..check], StringComparison.Ordinal);
        Assert.DoesNotContain('\u200b', text);
        Assert.Contains("[[en:doku:modellimits|", File.ReadAllText(Path.Combine(dir, "start.txt")), StringComparison.Ordinal);
    }
}
