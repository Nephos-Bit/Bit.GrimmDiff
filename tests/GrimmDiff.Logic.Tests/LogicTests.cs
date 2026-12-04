using System.IO;
using System.Text.Json;
using GrimmDiff.Data.Abstracts;
using GrimmDiff.Gui;
using GrimmDiff.Logic;
using GrimmDiff.Logic.Abstracts;
using GrimmDiff.Data;
using GrimmDiff.Data.Abstracts.Models;
using GrimmDiff.Data.Adapters.Codex;
using GrimmDiff.Gui.Models;
using GrimmDiff.Gui.Models.Rendering;
using GrimmDiff.Gui.Renderers;
using GrimmDiff.Gui.Services;
using GrimmDiff.Gui.ViewModels;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Parsers;
using GrimmDiff.Logic.Abstracts.Policies;
using GrimmDiff.Logic.Processors.DiffAnalysis;
using GrimmDiff.Logic.Tests;
using GrimmDiff.Logic.UseCases;

var failures = new List<string>();

void Test(string name, Action action)
{
    try
    {
        action();
        Console.WriteLine($"PASS {name}");
    }
    catch (Exception ex)
    {
        failures.Add($"{name}: {ex.Message}");
        Console.Error.WriteLine($"FAIL {name}: {ex.Message}");
    }
}

Test("release notes parse bilingual sections", () =>
{
    const string notes = """
                         # GrimmDiff 1.2.3

                         ## Deutsch

                         ### Neue Ansicht

                         Änderungen werden übersichtlicher angezeigt.

                         ### Verbesserte Update-Hinweise

                         Neue Versionen sind leichter zu erkennen.

                         ### Fehlerbehebungen

                         Wichtige Fehler wurden behoben.

                         ## English

                         ### New view

                         Changes are easier to inspect.

                         ### Improved update notices

                         New versions are easier to notice.

                         ### Bug fixes

                         Important bugs have been fixed.
                         """;
    var parsed = ReleaseNotesReaderService.Parse(notes) ?? throw new Exception("Expected valid release notes.");
    if (parsed.Version != "1.2.3" || parsed.ForLanguage("Deutsch").Count != 3 ||
        parsed.ForLanguage("Deutsch")[0].Title != "Neue Ansicht" ||
        parsed.ForLanguage("Deutsch")[0].Description != "Änderungen werden übersichtlicher angezeigt." ||
        parsed.ForLanguage("English")[0].Title != "New view")
        throw new Exception("Expected localized, structured notes.");
});
Test("release notes reject malformed content", () =>
{
    const string notes = """
                         # GrimmDiff 1.2.3

                         ## Deutsch

                         ### Ein Punkt

                         Nur eine Beschreibung.

                         ## English

                         ### One item

                         Only one description.
                         """;
    if (ReleaseNotesReaderService.Parse(notes) is not null) throw new Exception("Expected malformed notes to be ignored.");
});
Test("release notes require a description for every heading", () =>
{
    const string notes = """
                         # GrimmDiff 1.2.3

                         ## Deutsch

                         ### Erste Änderung

                         Eine Erklärung.

                         ### Zweite Änderung

                         ### Dritte Änderung

                         Eine weitere Erklärung.

                         ## English

                         ### First change

                         An explanation.

                         ### Second change

                         Another explanation.

                         ### Third change

                         One more explanation.
                         """;
    if (ReleaseNotesReaderService.Parse(notes) is not null)
        throw new Exception("Expected entries without explanations to be rejected.");
});
Test("ticket links resolve all supported providers", () =>
{
    var cases = new[]
    {
        (TicketLinkProviderModel.Jira, "https://company.atlassian.net", "Fix PROJ-42 now", "https://company.atlassian.net/browse/PROJ-42"),
        (TicketLinkProviderModel.GitHub, "https://github.com/org/repo", "Fixes #42", "https://github.com/org/repo/issues/42"),
        (TicketLinkProviderModel.GitLab, "https://gitlab.com/group/project", "Fixes #42", "https://gitlab.com/group/project/-/issues/42"),
        (TicketLinkProviderModel.AzureDevOps, "https://dev.azure.com/org/project", "Fix AB#42", "https://dev.azure.com/org/project/_workitems/edit/42")
    };
    foreach (var item in cases)
    {
        var parts = TicketLinkResolver.Split(item.Item3, new TicketLinkSettingsModel(item.Item1, item.Item2));
        var link = parts.OfType<TicketCommitSubjectPartModel>().SingleOrDefault();
        if (link?.Url != item.Item4) throw new Exception($"Unexpected {item.Item1} URL.");
    }
});
Test("ticket links preserve text and reject invalid configuration", () =>
{
    var links = TicketLinkResolver.Split("PROJ-1 and PROJ-2", new TicketLinkSettingsModel(TicketLinkProviderModel.Jira,
        "https://company.atlassian.net/"));
    if (links.OfType<TicketCommitSubjectPartModel>().Count() != 2 || links[0].Text != "PROJ-1" ||
        links[^1].Text != "PROJ-2") throw new Exception("Expected every matching ticket to become a link.");
    var plain = TicketLinkResolver.Split("Fixes #42", new TicketLinkSettingsModel(TicketLinkProviderModel.GitHub,
        "http://github.com/org/repo"));
    if (plain.Count != 1 || plain[0] is not PlainCommitSubjectPartModel) throw new Exception("Expected invalid URL to stay plain.");
    var untrusted = TicketLinkResolver.Split("Fixes #42", new TicketLinkSettingsModel(TicketLinkProviderModel.GitHub,
        "https://github-login.example/org/repo"));
    if (untrusted.Count != 1 || untrusted[0] is not PlainCommitSubjectPartModel)
        throw new Exception("Expected untrusted host to stay plain.");
    var credentialed = TicketLinkResolver.Split("Fixes #42", new TicketLinkSettingsModel(TicketLinkProviderModel.GitHub,
        "https://token@github.com/org/repo"));
    if (credentialed.Count != 1 || credentialed[0] is not PlainCommitSubjectPartModel)
        throw new Exception("Expected URL credentials to stay plain.");
});
Test("ticket links support safe custom patterns", () =>
{
    var settings = new TicketLinkSettingsModel(TicketLinkProviderModel.Jira, "https://company.atlassian.net",
        "(?<id>FEATURE-\\d+)");
    var linked = TicketLinkResolver.Split("Implements FEATURE-17", settings).OfType<TicketCommitSubjectPartModel>().SingleOrDefault();
    if (linked?.Url != "https://company.atlassian.net/browse/FEATURE-17")
        throw new Exception("Expected custom ticket pattern to use its id capture.");
    var invalid = TicketLinkResolver.Split("Implements FEATURE-17", settings with { Pattern = "FEATURE-\\d+" });
    if (invalid[0] is not PlainCommitSubjectPartModel || TicketLinkResolver.IsValidPattern(TicketLinkProviderModel.Jira, "FEATURE-\\d+"))
        throw new Exception("Expected a custom pattern without id capture to stay plain.");
    var bracketed = TicketLinkResolver.Split("Implements [abc-123]", settings with
    {
        Pattern = "\\[(?<id>[A-Za-z]+-\\d+)\\]"
    }).OfType<TicketCommitSubjectPartModel>().SingleOrDefault();
    if (bracketed?.Url != "https://company.atlassian.net/browse/abc-123")
        throw new Exception("Expected bracketed ticket pattern to use its id capture.");
});
Test("custom ticket links allow a configured internal host", () =>
{
    var custom = new TicketLinkSettingsModel(TicketLinkProviderModel.Custom, "https://jira/browse",
        "\\[(?<id>[A-Za-z]+-\\d+)\\]");
    var linked = TicketLinkResolver.Split("Fixes [ABC-123]", custom).OfType<TicketCommitSubjectPartModel>().SingleOrDefault();
    if (linked?.Url != "https://jira/browse/ABC-123")
        throw new Exception("Expected custom provider to append the captured id.");
    if (TicketLinkResolver.IsValidBaseUrl(TicketLinkProviderModel.Custom, "https://localhost/tickets") ||
        TicketLinkResolver.IsValidPattern(TicketLinkProviderModel.Custom, null))
        throw new Exception("Expected custom provider to reject local hosts and missing patterns.");
});
Test("settings pages use the shared base type", () =>
{
    var pageTypes = new[]
    {
        typeof(AppearanceSettingsViewModel), typeof(MascotSettingsViewModel), typeof(AiAccountSettingsViewModel), typeof(AiPrivacySettingsViewModel), typeof(AiPromptSettingsViewModel),
        typeof(TicketLinksSettingsViewModel), typeof(AboutSettingsViewModel)
    };
    if (pageTypes.Any(type => !type.IsSubclassOf(typeof(SettingsPageViewModelBase))))
        throw new Exception("Expected every settings page to use the shared base type.");
});
Test("legacy preferences disable ticket links", () =>
{
    var preferences = new AppPreferencesModel([]);
    if (preferences.TicketLinkConfiguration.Provider != TicketLinkProviderModel.Disabled)
        throw new Exception("Expected missing ticket-link preferences to remain disabled.");
    var legacy = JsonSerializer.Deserialize<AppPreferencesModel>("{\"RecentRepositories\":[]}");
    if (legacy is null || !legacy.MascotsEnabled || legacy.MascotId != "moss")
        throw new Exception("Expected old preferences to keep the original mascot enabled.");
});

const string diff =
    "diff --git a/src/Foo.cs b/src/Foo.cs\nindex 123..456 100644\n--- a/src/Foo.cs\n+++ b/src/Foo.cs\n@@ -4,2 +4,3 @@ class Foo\n-  void Run() {}\n+  // SharedProcessor process data\n+  void ProcessData() {}\ndiff --git a/src/Bar.cs b/src/Bar.cs\nindex 123..456 100644\n--- a/src/Bar.cs\n+++ b/src/Bar.cs\n@@ -1 +1 @@\n-// old\n+// SharedProcessor process data\n";
Test("parser returns hunks", () =>
{
    var hunks = UnifiedDiffParser.Parse(diff, DiffScopeModel.WorkingTree);
    if (hunks.Count != 2 || hunks[0].FilePath != "src/Foo.cs") throw new Exception("Unexpected hunk parse result.");
});
Test("parser retains file changes without text hunks", () =>
{
    const string source =
        "diff --git a/assets/logo.png b/assets/logo.png\nnew file mode 100644\nindex 0000000..1234567\nBinary files /dev/null and b/assets/logo.png differ\n";
    var hunks = UnifiedDiffParser.Parse(source, DiffScopeModel.WorkingTree);
    if (hunks.Count != 1 || hunks[0].Header != "File metadata" || !hunks[0].Content.Contains("Binary files"))
        throw new Exception("Expected binary file change.");
});
Test("heuristic groups related text", () =>
{
    var result = new LocalHeuristicDiffAnalysisService()
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Groups.Count != 1) throw new Exception("Expected semantic group.");
});
Test("unrelated hunks fall back to separate groups", () =>
{
    const string source =
        "diff --git a/a.cs b/a.cs\n@@ -1 +1 @@\n+// network transport\ndiff --git a/b.cs b/b.cs\n@@ -1 +1 @@\n+// invoice ledger\n";
    var result = new LocalHeuristicDiffAnalysisService()
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, source, "de")).GetAwaiter().GetResult();
    if (result.Groups.Count < 2) throw new Exception("Expected fallback grouping.");
});
Test("groups interface and implementation", () =>
{
    const string source =
        "diff --git a/src/Contracts/IManufacturerService.cs b/src/Contracts/IManufacturerService.cs\n@@ -0,0 +1,5 @@\n+public interface IManufacturerService\n+{\n+    List<string> GetManufacturerNames();\n+}\ndiff --git a/src/Services/ManufacturerService.cs b/src/Services/ManufacturerService.cs\n@@ -0,0 +1,5 @@\n+public sealed class ManufacturerService : IManufacturerService\n+{\n+    public List<string> GetManufacturerNames() => [];\n+}\n";
    var result = new LocalHeuristicDiffAnalysisService()
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, source, "en")).GetAwaiter().GetResult();
    if (result.Groups.Count != 1 || !result.Groups[0].Description.Contains("contract") ||
        !result.Groups[0].Description.Contains("implementation"))
        throw new Exception("Expected interface and implementation group.");
});
Test("Codex provider maps every hunk", () =>
{
    var client = new FakeCodexCliClient([
        """{"groups":[{"title":"Processor","description":"Updates the shared processor.","hunkIds":["H0001","H0002"],"confidence":0.9,"reviewStatus":"good","reviewHint":null}]}"""
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService())
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Codex || result.Groups.Count != 1 || result.Groups[0].Hunks.Count != 2 ||
        !client.Schemas[0].Contains("\"enum\"") ||
        !client.Schemas[0].Contains("H0002") || result.Groups[0].Review?.Status != DiffGroupReviewStatusModel.Good)
        throw new Exception("Expected validated Codex grouping with constrained ids.");
});
Test("Codex provider extracts JSON and normalizes hunk ids", () =>
{
    var client = new FakeCodexCliClient([
        """
        diagnostic line
        {"groups":[{"title":"Processor","description":"Updates the shared processor.","hunkIds":["h1","2"],"confidence":0.9,"reviewStatus":"ok","reviewHint":"Add a boundary test for null input."}]}
        """
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService())
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Codex || result.Groups[0].Hunks.Count != 2 ||
        result.Groups[0].Review?.Hint != "Add a boundary test for null input.")
        throw new Exception("Expected tolerant final-message parsing.");
});
Test("invalid Codex assignment uses heuristic fallback", () =>
{
    var client = new FakeCodexCliClient([
        """{"groups":[{"title":"Invalid","description":"Duplicates a hunk.","hunkIds":["H0001","H0001"],"confidence":0.8,"reviewStatus":"good","reviewHint":null}]}"""
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService())
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Heuristic || string.IsNullOrWhiteSpace(result.Diagnostic))
        throw new Exception("Expected visible heuristic fallback.");
});
Test("large Codex analysis merges chunk groups", () =>
{
    var client = new FakeCodexCliClient([
        """{"groups":[{"title":"First","description":"Updates the first part.","hunkIds":["H0001"],"confidence":0.8,"reviewStatus":"good","reviewHint":null}]}""",
        """{"groups":[{"title":"Second","description":"Updates the second part.","hunkIds":["H0002"],"confidence":0.8,"reviewStatus":"ok","reviewHint":"Add a regression test."}]}""",
        """{"groups":[{"title":"Processor","description":"Updates the shared processor.","groupIds":["G0001","G0002"],"confidence":0.9,"reviewStatus":"warning","reviewHint":"Validate processor input before use."}]}"""
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService(), 250)
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Codex || result.Groups.Count != 1 || result.Groups[0].Hunks.Count != 2 ||
        client.Prompts.Count != 3 || result.Groups[0].Review?.Status != DiffGroupReviewStatusModel.Warning ||
        result.Groups[0].Review?.Hint != "Validate processor input before use.")
        throw new Exception("Expected lossless multi-stage grouping.");
});
Test("Codex provider rejects review status without required hint", () =>
{
    var client = new FakeCodexCliClient([
        """{"groups":[{"title":"Processor","description":"Updates the shared processor.","hunkIds":["H0001","H0002"],"confidence":0.9,"reviewStatus":"warning","reviewHint":null}]}"""
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService())
        .AnalyzeAsync(new DiffAnalysisRequestModel(".", DiffScopeModel.WorkingTree, diff, "en")).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Heuristic || result.Groups.Any(group => group.Review is not null))
        throw new Exception("Expected invalid review to use the unreviewed heuristic fallback.");
});
Test("Codex client enforces Luna and safe execution", () =>
{
    var runner = new RecordingProcessRunner(new CodexProcessResultModel(0, "{}", string.Empty));
    var client = new CodexCliStructuredRunnerAdapter(runner);
    _ = client.RunStructuredAsync("prompt", "{}", TimeSpan.FromSeconds(1)).GetAwaiter().GetResult();
    var request = runner.LastRequest ?? throw new Exception("Expected process request.");
    if (!request.Arguments.Contains("gpt-6-luna") || !request.Arguments.Contains("read-only") ||
        !request.Arguments.Contains("approval_policy=\"never\"") ||
        !request.Arguments.Contains("web_search=\"disabled\"") ||
        !request.Arguments.Contains("--skip-git-repo-check") ||
        !request.Arguments.Contains("--output-last-message"))
        throw new Exception("Missing safe Codex arguments or final-message output.");
    if (!request.EnvironmentVariablesToRemove.Contains("OPENAI_API_KEY") ||
        !request.EnvironmentVariablesToRemove.Contains("CODEX_API_KEY") ||
        !request.EnvironmentVariablesToRemove.Contains("CODEX_ACCESS_TOKEN"))
        throw new Exception("Expected API credentials to be removed.");
    if (!runner.SchemaExistedDuringRun) throw new Exception("Expected output schema file.");
    if (!runner.SchemaWasValidJsonDuringRun || runner.SchemaHadUtf8BomDuringRun)
        throw new Exception("Expected BOM-free UTF-8 JSON schema.");
    if (request.Arguments.Contains("-C"))
        throw new Exception("Codex must not receive a repository working-directory argument.");
});
Test("protected diff files stay local", () =>
{
    const string mixed =
        "diff --git a/.env b/.env\n@@ -0,0 +1 @@\n+PASSWORD=secret\ndiff --git a/src/App.cs b/src/App.cs\n@@ -0,0 +1 @@\n+class App {}\n";
    var client = new FakeCodexCliClient([
        """{"groups":[{"title":"App","description":"Adds the app.","hunkIds":["H0001"],"confidence":0.9,"reviewStatus":"good","reviewHint":null}]}"""
    ]);
    var result = new CodexCliDiffAnalysisAdapter(client, client, new LocalHeuristicDiffAnalysisService())
        .AnalyzeAsync(new DiffAnalysisRequestModel("repo", DiffScopeModel.WorkingTree, mixed, "en")).GetAwaiter().GetResult();
    if (client.Prompts.Single().Contains("PASSWORD=secret") || result.Hunks.Count != 2 || result.Groups.Count < 2)
        throw new Exception("Protected files must remain in the local result only.");
});
Test("AI safety policy excludes sensitive binary and oversized changes", () =>
{
    var large = new string('x', AiDiffSafetyPolicy.MaximumRemoteHunkCharacters + 1);
    var source =
        $"diff --git a/.aws/credentials b/.aws/credentials\n@@ -0,0 +1 @@\n+SECRET=value\ndiff --git a/assets/logo.png b/assets/logo.png\nBinary files a/assets/logo.png and b/assets/logo.png differ\ndiff --git a/src/Large.cs b/src/Large.cs\n@@ -0,0 +1 @@\n+{large}\ndiff --git a/src/Safe.cs b/src/Safe.cs\n@@ -0,0 +1 @@\n+class Safe {{}}\n";
    var assessment = AiDiffSafetyPolicy.Assess(source, DiffScopeModel.WorkingTree);
    if (assessment.Preview.TransferableSections != 1 || assessment.Preview.ExcludedSections != 3 ||
        assessment.TransferableHunks.Single().FilePath != "src/Safe.cs")
        throw new Exception("Expected only safe bounded text to be transferable.");
});
Test("AI analysis preview matches the provider safety policy", () =>
{
    var diffs = new FakeDiffReader("", "diff --git a/.env b/.env\n@@ -0,0 +1 @@\n+TOKEN=secret\n", "");
    var provider = new RecordingAnalysisProvider();
    var preview = new DiffAnalysisService(diffs, provider, provider)
        .PreviewAiAsync(new DiffAnalysisQueryModel("repo", null, "en", true)).GetAwaiter().GetResult();
    if (preview.TotalSections != 1 || preview.TransferableSections != 0 || preview.ExcludedSections != 1)
        throw new Exception("Expected a transparent local-only preview.");
});
Test("Codex client rejects API key authentication", () =>
{
    var runner = new RecordingProcessRunner(new CodexProcessResultModel(0, "Logged in using an API key", string.Empty));
    var status = new CodexCliClientAdapter(runner).GetStatusAsync().GetAwaiter().GetResult();
    if (status.Kind != CodexCliStatusKindModel.ApiKeyAuthentication)
        throw new Exception("Expected API-key authentication rejection.");
});
Test("analysis use case combines staged and working diffs", () =>
{
    var diffs = new FakeDiffReader("staged", "working", "historical");
    var provider = new RecordingAnalysisProvider();
    var result = new DiffAnalysisService(diffs, provider, provider)
        .AnalyzeAsync(new DiffAnalysisQueryModel("repo", null, "en", true)).GetAwaiter().GetResult();
    if (result.Source != DiffAnalysisSourceModel.Heuristic || provider.Requests.Single().Diff != "stagedworking")
        throw new Exception("Expected combined current diff.");
});
Test("analysis use case loads historical diff only", () =>
{
    var diffs = new FakeDiffReader("staged", "working", "historical");
    var provider = new RecordingAnalysisProvider();
    _ = new DiffAnalysisService(diffs, provider, provider)
        .AnalyzeAsync(new DiffAnalysisQueryModel("repo", "abc", "de", false)).GetAwaiter().GetResult();
    if (provider.Requests.Single().Diff != "historical" || provider.Requests.Single().Scope != DiffScopeModel.Historical)
        throw new Exception("Expected historical diff.");
});
Test("diff renderer marks added removed and changed words", () =>
{
    var hunk = new DiffHunkModel("src/Foo.cs", DiffScopeModel.WorkingTree, "@@ -1 +1 @@",
        "-return oldValue;\n+return newValue;\n context", 1, 1);
    var page = DiffRenderer.CreatePage([hunk]);
    if (!page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.RemovedLine) ||
        !page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.AddedLine))
        throw new Exception("Expected line markers.");
    if (!page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.RemovedWord) ||
        !page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.AddedWord))
        throw new Exception("Expected word markers.");
});
Test("diff renderer maps real source line numbers to each diff line", () =>
{
    var hunk = new DiffHunkModel("src/Foo.cs", DiffScopeModel.WorkingTree, "@@ -4,2 +7,3 @@",
        "-old\n context\n+new", 4, 7);
    var page = DiffRenderer.CreatePage([hunk]);
    if (page.LineNumbers.Count != 4 || page.LineNumbers[1] != new DiffLineNumbersModel(4, null) ||
        page.LineNumbers[2] != new DiffLineNumbersModel(5, 7) || page.LineNumbers[3] != new DiffLineNumbersModel(null, 8))
        throw new Exception("Expected source line numbers beside diff lines.");
});
Test("diff renderer left-aligns indented source lines", () =>
{
    var hunk = new DiffHunkModel("src/Foo.cs", DiffScopeModel.WorkingTree, "@@ -1,2 +1,2 @@",
        "-        oldValue\n+      newValue\n     unchangedValue", 1, 1);
    var page = DiffRenderer.CreatePage([hunk]);
    if (page.Text.Replace(Environment.NewLine, "\n") != "@@ -1,2 +1,2 @@\n-    oldValue\n+  newValue\n unchangedValue\n")
        throw new Exception("Expected diff content to keep relative indentation while shifting it left.");
});
Test("diff renderer handles unicode word changes", () =>
{
    var hunk = new DiffHunkModel("src/Text.cs", DiffScopeModel.WorkingTree, "@@ -1 +1 @@",
        "-string title = \"Überblick\";\n+string title = \"Übersicht\";", 1, 1);
    var page = DiffRenderer.CreatePage([hunk]);
    if (!page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.RemovedWord) ||
        !page.Markers.Any(marker => marker.Kind == DiffHighlightKindModel.AddedWord))
        throw new Exception("Expected unicode word markers.");
});
Test("diff renderer pages large hunks without dropping content", () =>
{
    var content = string.Join('\n',
        Enumerable.Range(0, DiffRenderer.MaximumPageLines + 25).Select(index => $"+line {index}"));
    var hunk = new DiffHunkModel("src/Large.cs", DiffScopeModel.WorkingTree, "@@ -0,0 +1,2025 @@", content, 0, 1);
    var first = DiffRenderer.CreatePage([hunk]);
    if (first.NextPage is null || !first.Text.Contains("+line 0"))
        throw new Exception("Expected a first page and continuation.");
    var second = DiffRenderer.CreatePage([hunk], first.NextPage);
    if (!second.Text.Contains($"+line {DiffRenderer.MaximumPageLines - 1}") &&
        !second.Text.Contains($"+line {DiffRenderer.MaximumPageLines}"))
        throw new Exception("Expected remaining diff lines.");
});
Test("diff renderer bounds an initial 20000 line page", () =>
{
    var content = string.Join('\n', Enumerable.Range(0, 20_000).Select(index => $"+line {index}"));
    var page = DiffRenderer.CreatePage([
        new DiffHunkModel("src/Huge.cs", DiffScopeModel.WorkingTree, "@@ -0,0 +1,20000 @@", content, 0, 1)
    ]);
    if (page.NextPage is null || page.Text.Count(character => character == '\n') > DiffRenderer.MaximumPageLines)
        throw new Exception("Expected a bounded initial page.");
});
Test("render document preserves marker offsets when appending a page", () =>
{
    var first = new DiffRenderPageModel("+one\n", [new DiffTextMarkerModel(0, 4, DiffHighlightKindModel.AddedLine)],
        [new DiffLineNumbersModel(null, 1)], new DiffPageCursorModel(0, 1));
    var second = new DiffRenderPageModel("-two\n", [new DiffTextMarkerModel(0, 4, DiffHighlightKindModel.RemovedLine)],
        [new DiffLineNumbersModel(2, null)], null);
    var document = DiffRenderDocumentModel.FromPage(first).Append(second);
    if (document.Text != "+one\n-two\n" || document.Markers.Last().Offset != 5 ||
        document.LineNumbers.Last() != new DiffLineNumbersModel(2, null) || document.NextPage is not null)
        throw new Exception("Expected appended render document.");
});
Test("dashboard excludes credentials and validates AI evidence", () =>
{
    if (!RepoDashboardSafetyPolicy.IsProtected("src/.env.local") ||
        !RepoDashboardSafetyPolicy.ContainsCredential("password=abcdefghijklmnop") ||
        RepoDashboardSafetyPolicy.IsProtected("src/Service.cs"))
        throw new Exception("Dashboard safety policy did not identify sensitive content and paths.");
    var file = new RepoDashboardFileModel("src/Service.cs", "class Service {}\nclass Store {}");
    var inventory = RepoDashboardHierarchyBuilder.Prepare(
        new RepoDashboardInventoryModel("C:/repo", "snapshot", 1, [file], []));
    var client = new FakeCodexCliClient([
        """
        {"currentArchitecture":"Service to store","recommendedArchitecture":"Separate persistence","nodes":[{"id":"service","label":"Service","kind":"service","path":"src/Service.cs","line":1},{"id":"invented","label":"Invented","kind":"service","path":"missing.cs","line":1}],"edges":[{"sourceId":"service","targetId":"invented","label":"calls","path":"src/Service.cs","line":1}],"insights":[{"kind":"performance","title":"Repeated load","detail":"Possible repeated work","impact":"May slow requests","path":"src/Service.cs","line":2,"sourceId":"service","targetId":""},{"kind":"leak","title":"Unsupported target","detail":"Possible flow","impact":"Unknown","path":"src/Service.cs","line":2,"sourceId":"service","targetId":"invented"},{"kind":"leak","title":"Unsupported","detail":"No evidence","impact":"Unknown","path":"src/Service.cs","line":99,"sourceId":"service","targetId":""}]}
        """,
        """{"modules":[{"moduleId":"src","name":"Application Operations"},{"moduleId":"missing","name":"Invented Module"}]}"""
    ]);
    var result = new CodexRepoDashboardAdapter(client, client).AnalyzeAsync(inventory, "en")
        .GetAwaiter().GetResult();
    if (result.Nodes.Count != 1 || result.Edges.Count != 0 || result.Insights.Count != 2 ||
        result.Insights[0].SourceNodeId != "0:service" || result.Insights[0].TargetNodeId is not null ||
        result.Insights[1].SourceNodeId != "0:service" || result.Insights[1].TargetNodeId is not null ||
        result.AnalyzedFiles != 1 || !client.Prompts.First().Contains("src/Service.cs") ||
        !client.Prompts.First().Contains("\"moduleId\":\"src\"", StringComparison.Ordinal) ||
        result.ModuleNames.Count != 1 || result.ModuleNames[0].Name != "Application Operations" ||
        !client.Prompts.Last().Contains("MODULE_CATALOG_JSON", StringComparison.Ordinal))
        throw new Exception("Dashboard must retain only source-backed AI findings.");
    using var schema = JsonDocument.Parse(client.Schemas.First());
    if (!schema.RootElement.GetProperty("properties").TryGetProperty("nodes", out _) ||
        !schema.RootElement.GetProperty("properties").GetProperty("insights").GetProperty("items")
            .GetProperty("properties").TryGetProperty("sourceId", out _))
        throw new Exception("Dashboard must request a structured graph response.");
});
Test("dashboard structure distinguishes test paths from production code", () =>
{
    var excluded = new[]
    {
        "tests/GrimmDiff.Logic.Tests/LogicTests.cs", "src/App.Tests/App.Tests.csproj",
        "src/App/ServiceTests.cs", "src/ui/Card.test.tsx", "src/pkg/worker_test.go",
        "src/pkg/test_worker.py", "src/test/java/App.java", "src/IntegrationTests/Runner.cs",
        ".github/workflows/test.yml"
    };
    var included = new[] { "src/contest/Result.cs", "src/TestAdapter.cs", "src/App/Service.cs" };
    if (excluded.Any(path => !RepoDashboardStructurePolicy.IsTestPath(path)) ||
        included.Any(RepoDashboardStructurePolicy.IsTestPath))
        throw new Exception("Test detection must not hide production files with similar names.");
});
Test("dashboard summarizes large repositories without claiming complete flows", () =>
{
    var files = new[]
    {
        new RepoDashboardFileModel("src/One.cs", new string('a', 70_000)),
        new RepoDashboardFileModel("src/Two.cs", new string('b', 70_000))
    };
    var client = new FakeCodexCliClient([
        """
        {"currentArchitecture":"First module","recommendedArchitecture":"First improvement","nodes":[{"id":"one","label":"One","kind":"module","path":"src/One.cs","line":1}],"edges":[],"insights":[]}
        """,
        """
        {"currentArchitecture":"Second module","recommendedArchitecture":"Second improvement","nodes":[{"id":"two","label":"Two","kind":"module","path":"src/Two.cs","line":1}],"edges":[],"insights":[]}
        """,
        """{"currentArchitecture":"Two modules","recommendedArchitecture":"Separate boundaries"}""",
        """{"modules":[{"moduleId":"src","name":"Source Processing"}]}"""
    ]);
    var inventory = RepoDashboardHierarchyBuilder.Prepare(
        new RepoDashboardInventoryModel("C:/repo", "snapshot", 2, files, []));
    var result = new CodexRepoDashboardAdapter(client, client).AnalyzeAsync(inventory, "en")
        .GetAwaiter().GetResult();
    if (client.Prompts.Count != 4 || result.Nodes.Count != 2 || result.CurrentArchitecture != "Two modules" ||
        result.ModuleNames.Single().Name != "Source Processing" ||
        result.Diagnostic?.Contains("cross-part", StringComparison.Ordinal) != true)
        throw new Exception("Large repositories must be summarized with explicit cross-part coverage limits.");
});
Test("dashboard hierarchy groups files by manifests and keeps external systems separate", () =>
{
    var inventory = new RepoDashboardInventoryModel("C:/repo", "snapshot", 5,
        [new("src/App/App.csproj", "<Project />"), new("src/App/Client.cs", "class Client {}"),
            new("src/Data/Data.csproj", "<Project />"), new("src/Data/Store.cs", "class Store {}"),
            new("docs/guide.md", "Guide")], []);
    var evidence = new RepoDashboardEvidenceModel("src/App/Client.cs", 1);
    var result = new RepoDashboardResultModel("snapshot", DateTimeOffset.UtcNow, "", "",
        [new("client", "Client", "service", evidence),
            new("store", "Store", "adapter", new RepoDashboardEvidenceModel("src/Data/Store.cs", 1)),
            new("remote", "Remote API", "external service", evidence)], [], [], 5, 5, [], null)
    {
        ModuleNames = [new RepoDashboardModuleNameModel("src/App", "Application Workflow"),
            new RepoDashboardModuleNameModel("unknown", "Unsupported Name")]
    };
    var hierarchy = RepoDashboardHierarchyBuilder.Attach(inventory, result);
    if (!hierarchy.Modules.Any(module => module.Id == "src/App" && module.FileCount == 2 &&
                                          module.Label == "Application Workflow" && module.RootPath == "src/App") ||
        !hierarchy.Modules.Any(module => module.Id == "src/Data" && module.FileCount == 2) ||
        !hierarchy.Modules.Any(module => module.Id == "docs" && module.FileCount == 1) ||
        !hierarchy.Modules.Any(module => module.Id == "@external") ||
        hierarchy.Nodes.Single(node => node.Id == "client").ModuleId != "src/App" ||
        hierarchy.Nodes.Single(node => node.Id == "store").ModuleId != "src/Data" ||
        hierarchy.Nodes.Single(node => node.Id == "remote").ModuleId != "@external")
        throw new Exception("Module boundaries must follow manifests, directory fallback and external nodes.");
});
Test("dashboard separates source areas below a root package manifest", () =>
{
    var inventory = new RepoDashboardInventoryModel("C:/repo", "snapshot", 3,
        [new("package.json", "{}"), new("src/components/Button.tsx", "export const Button = 1"),
            new("src/services/api.ts", "export const api = 1")], []);
    var prepared = RepoDashboardHierarchyBuilder.Prepare(inventory);
    if (!prepared.Modules.Any(module => module.Id == "src/components") ||
        !prepared.Modules.Any(module => module.Id == "src/services") ||
        prepared.Files.Single(file => file.Path == "src/services/api.ts").ModuleId != "src/services")
        throw new Exception("A root manifest must not collapse distinct source areas into one module.");
});
Test("dashboard detail hierarchy keeps hundreds of components reachable in small levels", () =>
{
    var module = new RepoDashboardModuleModel("src/App", "Application", "src/App", 300);
    var evidence = new RepoDashboardEvidenceModel("src/App/Main.cs", 1);
    var nodes = Enumerable.Range(0, 300).Select(index =>
        new RepoDashboardNodeModel($"node:{index}", $"Component {index}", "service", evidence)
        { ModuleId = module.Id }).ToArray();
    var edges = Enumerable.Range(0, 299).Select(index =>
        new RepoDashboardEdgeModel($"node:{index}", $"node:{index + 1}", "calls", evidence)).ToArray();
    var groups = RepoDashboardGroupingPolicy.Build([module], nodes, edges, "en");
    var roots = groups.Where(group => group.ParentId is null).ToArray();
    if (roots.Length is < 2 or > RepoDashboardGroupingPolicy.MaximumVisibleGroups ||
        roots.SelectMany(group => group.NodeIds).Distinct().Count() != nodes.Length)
        throw new Exception("The first level must contain a complete, bounded partition.");
    foreach (var group in groups)
    {
        var children = groups.Where(child => child.ParentId == group.Id).ToArray();
        if (children.Length == 0 && group.NodeIds.Count > RepoDashboardGroupingPolicy.MaximumVisibleComponents)
            throw new Exception("A leaf must fit in the detail view.");
        if (children.Length > RepoDashboardGroupingPolicy.MaximumVisibleGroups ||
            children.Length > 0 && !children.SelectMany(child => child.NodeIds)
                .OrderBy(id => id).SequenceEqual(group.NodeIds.OrderBy(id => id)))
            throw new Exception("Nested groups must cover their parent without losing components.");
    }
    var invalid = new[]
    {
        new RepoDashboardGroupSuggestionModel(module.Id, "Duplicate A", nodes.Take(150).Select(node => node.Id).ToArray()),
        new RepoDashboardGroupSuggestionModel(module.Id, "Duplicate B", nodes.Take(150).Select(node => node.Id).ToArray())
    };
    var fallback = RepoDashboardGroupingPolicy.Build([module], nodes, edges, "en", invalid);
    if (!fallback.Select(group => group.Id).SequenceEqual(groups.Select(group => group.Id)))
        throw new Exception("Invalid AI assignments must leave the local hierarchy intact.");
});
Test("dashboard group names use AI suggestions with local membership checks", () =>
{
    var module = new RepoDashboardModuleModel("src/App", "Application", "src/App", 16);
    var nodes = Enumerable.Range(0, 16).Select(index =>
        new RepoDashboardNodeModel($"node:{index}", $"Component {index}", "service",
            new RepoDashboardEvidenceModel($"src/App/{(index < 8 ? "Users" : "Orders")}/Part{index}.cs", 1))
        { ModuleId = module.Id }).ToArray();
    var result = new RepoDashboardResultModel("snapshot", DateTimeOffset.UtcNow, "", "",
        nodes, [], [], 16, 16, [], null) { Modules = [module] };
    var local = RepoDashboardGroupingPolicy.Build([module], nodes, [], "en");
    var suggestions = local.Select(group => new
    {
        moduleId = module.Id,
        name = group.Area.Contains("Users") ? "Account Operations" : "Order Handling",
        nodeIds = group.NodeIds
    }).ToArray();
    var client = new FakeCodexCliClient([JsonSerializer.Serialize(new { groups = suggestions })]);
    var proposed = new CodexRepoDashboardGroupNamingAdapter(client).SuggestAsync(result, local, "en")
        .GetAwaiter().GetResult();
    var named = RepoDashboardGroupingPolicy.Build([module], nodes, [], "en", proposed);
    if (named.Count != 2 || !named.Any(group => group.Label == "Account Operations") ||
        !named.Any(group => group.Label == "Order Handling") ||
        !client.Prompts.Single().Contains("COMPONENTS_JSON", StringComparison.Ordinal))
        throw new Exception("The semantic names must accompany source-based group membership.");
});
Test("dashboard group names distinguish paths and accept nested names without repartitioning", () =>
{
    var module = new RepoDashboardModuleModel("src/App", "Application", "src/App", 4);
    var nodes = new[]
    {
        new RepoDashboardNodeModel("user:a", "User editor", "viewmodel",
            new RepoDashboardEvidenceModel("src/App/Users/ViewModel/UserEditor.cs", 1)) { ModuleId = module.Id },
        new RepoDashboardNodeModel("user:b", "User list", "viewmodel",
            new RepoDashboardEvidenceModel("src/App/Users/ViewModel/UserList.cs", 1)) { ModuleId = module.Id },
        new RepoDashboardNodeModel("order:a", "Order editor", "viewmodel",
            new RepoDashboardEvidenceModel("src/App/Orders/ViewModel/OrderEditor.cs", 1)) { ModuleId = module.Id },
        new RepoDashboardNodeModel("order:b", "Order list", "viewmodel",
            new RepoDashboardEvidenceModel("src/App/Orders/ViewModel/OrderList.cs", 1)) { ModuleId = module.Id }
    };
    var groups = new[]
    {
        new RepoDashboardGroupModel("users", module.Id, null, "ViewModel", "src/App/Users/ViewModel",
            ["user:a", "user:b"]),
        new RepoDashboardGroupModel("orders", module.Id, null, "ViewModel", "src/App/Orders/ViewModel",
            ["order:a", "order:b"]),
        new RepoDashboardGroupModel("user-editor", module.Id, "users", "Funktionsbereich 1",
            "src/App/Users/ViewModel", ["user:a"]),
        new RepoDashboardGroupModel("user-list", module.Id, "users", "Funktionsbereich 2",
            "src/App/Users/ViewModel", ["user:b"])
    };
    var fallback = RepoDashboardGroupNamingPolicy.Apply(groups, [module], nodes, []);
    if (fallback[0].Label == fallback[1].Label || fallback[0].Label == "ViewModel" ||
        fallback[2].Label.StartsWith("Funktionsbereich", StringComparison.Ordinal))
        throw new Exception("Repeated generic group names need distinguishable local descriptions.");
    var suggestions = new[]
    {
        new RepoDashboardGroupSuggestionModel(module.Id, "User administration", ["user:a", "user:b"]),
        new RepoDashboardGroupSuggestionModel(module.Id, "Order processing", ["order:a", "order:b"]),
        new RepoDashboardGroupSuggestionModel(module.Id, "Edit user", ["user:a"]),
        new RepoDashboardGroupSuggestionModel(module.Id, "List users", ["user:b"])
    };
    var response = suggestions.Select(item => new
    {
        moduleId = item.ModuleId, name = item.Name, nodeIds = item.NodeIds
    }).ToArray();
    var client = new FakeCodexCliClient([JsonSerializer.Serialize(new { groups = response })]);
    var result = new RepoDashboardResultModel("snapshot", DateTimeOffset.UtcNow, "", "",
        nodes, [], [], 4, 4, [], null) { Modules = [module] };
    var parsed = new CodexRepoDashboardGroupNamingAdapter(client).SuggestAsync(result, groups, "en")
        .GetAwaiter().GetResult();
    var named = RepoDashboardGroupNamingPolicy.Apply(groups, [module], nodes, parsed);
    if (named[0].Label != "User administration" || named[1].Label != "Order processing" ||
        named[2].Label != "Edit user" || named[3].Label != "List users" ||
        named.Where((group, index) => group.Id != groups[index].Id ||
            !group.NodeIds.SequenceEqual(groups[index].NodeIds)).Any())
        throw new Exception("Suggested names must label exact local groups at every level.");
    if (!client.Prompts.Single().Contains("parentId", StringComparison.Ordinal))
        throw new Exception("The naming request must include nested candidate groups.");
});
Environment.ExitCode = failures.Count == 0 ? 0 : 1;
