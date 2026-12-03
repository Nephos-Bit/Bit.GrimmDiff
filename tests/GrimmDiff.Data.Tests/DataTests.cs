using GrimmDiff.Data.Adapters.Git;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Parsers;
using System.Diagnostics;
using System.Text;
using GrimmDiff.Data;
using GrimmDiff.Logic.Abstracts;

var repositoryPath = Path.Combine(AppContext.BaseDirectory, "GrimmDiff-utf8-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(repositoryPath);
try
{
    RunGit("init", "-q");
    RunGit("config", "user.name", "GrimmDiff Test");
    RunGit("config", "user.email", "test@example.com");

    const string fileName = "Änderung äöÖÜü.txt";
    const string umlauts = "Ä ä ö Ö Ü ü";
    var filePath = Path.Combine(repositoryPath, fileName);
    await File.WriteAllTextAsync(filePath, "vorher\n", new UTF8Encoding(false));
    RunGit("add", "--", fileName);
    RunGit("commit", "-q", "-m", "Initial");

    await File.WriteAllTextAsync(filePath, umlauts + "\n", new UTF8Encoding(false));
    var service = new GitCliDiffReaderAdapter();
    AssertDiff(await service.GetDiffAsync(repositoryPath, DiffScopeModel.WorkingTree), fileName, umlauts);
    RunGit("add", "--", fileName);
    AssertDiff(await service.GetDiffAsync(repositoryPath, DiffScopeModel.Staged), fileName, umlauts);
    RunGit("commit", "-q", "-m", "Umlaute");
    AssertDiff(await service.GetCommitDiffAsync(repositoryPath, "HEAD"), fileName, umlauts);

    const string untrackedName = "Neu Ü.txt";
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, untrackedName), umlauts + "\n", new UTF8Encoding(false));
    AssertDiff(await service.GetDiffAsync(repositoryPath, DiffScopeModel.WorkingTree), untrackedName, umlauts);

    await File.WriteAllTextAsync(Path.Combine(repositoryPath, ".env"), "TOKEN=not-for-transfer");
    await File.WriteAllBytesAsync(Path.Combine(repositoryPath, "binary.dat"), [0, 1, 2]);
    Directory.CreateDirectory(Path.Combine(repositoryPath, "tests"));
    Directory.CreateDirectory(Path.Combine(repositoryPath, "src", "App.Tests"));
    Directory.CreateDirectory(Path.Combine(repositoryPath, "src", "App"));
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "tests", "ServiceTests.cs"), "class ServiceTests {}");
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "src", "App.Tests", "App.Tests.csproj"), "<Project />");
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "src", "App", "ServiceTests.cs"), "class ServiceTests {}");
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "src", "App", "Service.cs"), "class Service {}");
    var inventory = await new GitCliRepoDashboardInventoryAdapter().ReadAsync(repositoryPath);
    if (!inventory.Files.Any(file => file.Path == fileName && file.Content.Contains(umlauts)) ||
        !inventory.Files.Any(file => file.Path == untrackedName) ||
        !inventory.Files.Any(file => file.Path == "src/App/Service.cs") ||
        inventory.Files.Any(file => file.Path is ".env" or "binary.dat" ||
                                    file.Path.Contains("Tests", StringComparison.Ordinal)) ||
        inventory.Exclusions.Count(item => item.EndsWith(": test-only path", StringComparison.Ordinal)) != 3 ||
        inventory.Exclusions.Count < 5)
        throw new Exception("Dashboard inventory must exclude test files before architecture analysis.");
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "tests", "ServiceTests.cs"),
        "class ServiceTests { void NewCase() {} }");
    var changedTests = await new GitCliRepoDashboardInventoryAdapter().ReadAsync(repositoryPath);
    if (changedTests.SnapshotId != inventory.SnapshotId)
        throw new Exception("Changes confined to excluded tests must not invalidate the production dashboard.");
    Console.WriteLine("PASS dashboard inventory excludes tests and sensitive files before analysis");

    Console.WriteLine("PASS UTF-8 diff content and file names in working tree, index, history, and untracked files");
}
finally
{
    foreach (var file in Directory.EnumerateFiles(repositoryPath, "*", SearchOption.AllDirectories))
        File.SetAttributes(file, FileAttributes.Normal);
    Directory.Delete(repositoryPath, true);
}

void RunGit(params string[] arguments)
{
    var start = new ProcessStartInfo("git")
    {
        WorkingDirectory = repositoryPath,
        RedirectStandardError = true,
        UseShellExecute = false,
        CreateNoWindow = true,
        StandardErrorEncoding = Encoding.UTF8
    };
    foreach (var argument in arguments) start.ArgumentList.Add(argument);
    using var process = Process.Start(start) ?? throw new Exception("Git could not be started.");
    var error = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new Exception($"Git {arguments[0]} failed: {error}");
}

static void AssertDiff(string diff, string fileName, string text)
{
    if (!UnifiedDiffParser.Parse(diff, DiffScopeModel.WorkingTree).Any(hunk =>
            hunk.FilePath == fileName && hunk.Content.Contains("+" + text, StringComparison.Ordinal)))
        throw new Exception($"Diff did not preserve UTF-8 text and file name: {diff}");
}
