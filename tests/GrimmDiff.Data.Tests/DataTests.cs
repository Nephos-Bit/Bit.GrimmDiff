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
        !inventory.FilePaths.Contains("src/App/Service.cs") ||
        !inventory.FilePaths.Contains("tests/ServiceTests.cs") ||
        !inventory.FilePaths.Contains(".env") ||
        inventory.Exclusions.Count(item => item.EndsWith(": test-only path", StringComparison.Ordinal)) != 3 ||
        inventory.Exclusions.Count < 5)
        throw new Exception("Dashboard inventory must exclude test files before architecture analysis.");
    await File.WriteAllTextAsync(Path.Combine(repositoryPath, "tests", "ServiceTests.cs"),
        "class ServiceTests { void NewCase() {} }");
    var changedTests = await new GitCliRepoDashboardInventoryAdapter().ReadAsync(repositoryPath);
    if (changedTests.SnapshotId != inventory.SnapshotId)
        throw new Exception("Changes confined to excluded tests must not invalidate the production dashboard.");
    Console.WriteLine("PASS dashboard inventory excludes tests and sensitive files before analysis");

    var projectMap = new GitCliRepoProjectMapAdapter();
    var currentMap = await projectMap.ReadAsync(repositoryPath, null);
    if (!currentMap.Paths.Contains("tests/ServiceTests.cs") || !currentMap.Paths.Contains(".env") ||
        !currentMap.ChangedPaths.Contains("tests/ServiceTests.cs") ||
        !currentMap.ChangedPaths.Contains(untrackedName))
        throw new Exception("The local project map must include tests, protected paths and current changes.");
    var commitMap = await projectMap.ReadAsync(repositoryPath, "HEAD");
    if (!commitMap.ChangedPaths.Contains(fileName) || commitMap.ChangedPaths.Contains(untrackedName))
        throw new Exception("Commit highlighting must use the selected commit, not current changes.");
    var sourceReader = new RepoSourceReaderAdapter();
    var source = await sourceReader.ReadAsync(repositoryPath, fileName, 1);
    if (source.Text != umlauts + "\n" || source.TargetLine != 1 || source.IsExcerpt)
        throw new Exception("The source preview must read the current file at the requested line.");
    foreach (var rejected in new[] { ".env", "../outside.txt", "binary.dat" })
    {
        try
        {
            await sourceReader.ReadAsync(repositoryPath, rejected, 1);
            throw new Exception("Unsafe or binary source was previewed: " + rejected);
        }
        catch (InvalidOperationException) { }
    }
    File.Delete(filePath);
    var deletedMap = await projectMap.ReadAsync(repositoryPath, null);
    if (deletedMap.Paths.Contains(fileName) || !deletedMap.ChangedPaths.Contains(fileName))
        throw new Exception("A deleted file must be marked as a change outside the current file tree.");
    Console.WriteLine("PASS project map change contexts and guarded source preview");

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
