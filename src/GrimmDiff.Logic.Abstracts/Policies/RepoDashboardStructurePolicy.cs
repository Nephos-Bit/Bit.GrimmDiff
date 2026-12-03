namespace GrimmDiff.Logic.Abstracts.Policies;

public static class RepoDashboardStructurePolicy
{
    private static readonly HashSet<string> TestDirectories = new(StringComparer.OrdinalIgnoreCase)
    {
        "test", "tests", "__tests__", "spec", "specs", "e2e", "testdata", "test-data",
        "test_data", "__fixtures__", "integration-tests", "integration_tests", "unit-tests",
        "unit_tests"
    };

    private static readonly string[] TestProjectSuffixes =
        [".test", ".tests", ".spec", ".specs", "-test", "-tests", "_test", "_tests"];
    private static readonly string[] PascalTestSuffixes = ["Test", "Tests", "Spec", "Specs"];

    public static bool IsTestPath(string relativePath)
    {
        var segments = relativePath.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length == 0) return false;
        if (segments[..^1].Any(IsTestDirectory)) return true;

        var file = segments[^1];
        var stem = Path.GetFileNameWithoutExtension(file);
        if (TestProjectSuffixes.Any(suffix => stem.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) ||
            stem.StartsWith("test_", StringComparison.OrdinalIgnoreCase) ||
            stem.EndsWith("_test", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("test", StringComparison.OrdinalIgnoreCase) ||
            stem.Equals("tests", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("conftest.py", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("pytest.ini", StringComparison.OrdinalIgnoreCase) ||
            file.Equals(".coveragerc", StringComparison.OrdinalIgnoreCase)) return true;

        var extension = Path.GetExtension(file);
        if (extension is ".cs" or ".fs" or ".vb" or ".java" or ".kt" or ".swift")
            return PascalTestSuffixes.Any(suffix => stem.EndsWith(suffix, StringComparison.Ordinal));
        return false;
    }

    private static bool IsTestDirectory(string segment) =>
        TestDirectories.Contains(segment) || TestProjectSuffixes.Any(suffix =>
            segment.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) ||
        PascalTestSuffixes.Any(suffix =>
            segment.EndsWith(suffix, StringComparison.Ordinal));
}
