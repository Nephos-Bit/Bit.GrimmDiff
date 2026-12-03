namespace GrimmDiff.Logic.Abstracts.Policies;

public static class RepoDashboardSafetyPolicy
{
    public const string Version = "2026-12-v1";
    public const int MaximumFileCharacters = 100_000;
    public const int MaximumFileLines = 3_000;
    public const int MaximumTotalCharacters = 1_200_000;

    private static readonly string[] ProtectedNames =
        [".env", ".npmrc", ".netrc", ".pypirc", "credentials", "credentials.json", "secrets.json",
            "secret.json", "id_rsa", "id_ed25519", "wallet.dat"];
    private static readonly string[] ProtectedExtensions =
        [".pem", ".key", ".pfx", ".p12", ".kdbx", ".jks", ".keystore", ".cer", ".crt", ".der", ".ovpn"];
    private static readonly string[] ProtectedDirectories =
        [".git", ".aws", ".ssh", ".gnupg", ".azure", ".kube", "bin", "obj", "node_modules",
            "dist", "build", ".venv", "vendor"];

    private static readonly System.Text.RegularExpressions.Regex CredentialPattern = new(
        """(?im)(-----BEGIN [A-Z ]*PRIVATE KEY-----|\bAKIA[0-9A-Z]{16}\b|\bsk-[A-Za-z0-9_-]{20,}\b|^\s*(?:api[_-]?key|client[_-]?secret|password|access[_-]?token)\s*[:=]\s*["']?[^"'\s]{12,})""",
        System.Text.RegularExpressions.RegexOptions.Compiled,
        TimeSpan.FromMilliseconds(100));

    public static bool IsProtected(string relativePath)
    {
        var segments = relativePath.Replace('\\', '/').Split('/');
        var name = segments[^1];
        return segments.Any(segment => ProtectedDirectories.Contains(segment, StringComparer.OrdinalIgnoreCase)) ||
               ProtectedNames.Any(value => name.Equals(value, StringComparison.OrdinalIgnoreCase) ||
                                           name.StartsWith(value + ".", StringComparison.OrdinalIgnoreCase)) ||
               ProtectedExtensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
    }

    public static bool ContainsCredential(string content)
    {
        try { return CredentialPattern.IsMatch(content); }
        catch (System.Text.RegularExpressions.RegexMatchTimeoutException) { return true; }
    }
}
