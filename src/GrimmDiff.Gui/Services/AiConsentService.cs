using System.IO;
using System.Security.Cryptography;
using GrimmDiff.Gui.Abstracts.Services;
using GrimmDiff.Gui.ViewModels;
using GrimmDiff.Logic.Abstracts.Models;
using GrimmDiff.Logic.Abstracts.Policies;

namespace GrimmDiff.Gui.Services;

public sealed class AiConsentService(PreferencesStateService preferences, IUserDialogService dialogs,
    WorkspaceStatusViewModel status)
{
    public bool ShowRiskNotice()
    {
        var german = preferences.Language == "Deutsch";
        var confirmation = dialogs.Ask(german ? "KI-Risikohinweis" : "AI risk notice", german
            ? "Die Anwendung hat Zugriff auf das von dir geöffnete lokale Git-Repository. Diff-Analyse und Dashboard benötigen getrennte KI-Freigaben. Die Diff-Analyse zeigt vor jedem Lauf die übertragbaren Abschnitte. Das Dashboard sendet nach einmaliger Repository-Freigabe auch künftig hinzugefügte zulässige Quelltextdateien; geschützte und zu große Dateien bleiben ausgeschlossen. Die KI läuft im angemeldeten ChatGPT-Workspace und hat keinen freien Lesezugriff auf weitere Repository-Dateien. Freigaben sind widerrufbar.\n\nTippe ACCEPT, um die Anwendung zu verwenden."
            : "The application can access the local Git repository you open. Diff analysis and the dashboard require separate AI approvals. Diff analysis previews transferable sections before each run. After one-time repository approval, the dashboard also sends eligible source files added later; protected and oversized files remain excluded. AI runs in your signed-in ChatGPT workspace and has no unrestricted access to other repository files. Approvals can be revoked.\n\nType ACCEPT to use the application.");
        if (!string.Equals(confirmation, "ACCEPT", StringComparison.Ordinal)) return false;
        preferences.SetAiRiskNoticeAccepted();
        return true;
    }

    public bool Approve(string repositoryPath, AiAnalysisPreviewModel preview)
    {
        var repositoryId = RepositoryIdentity(repositoryPath);
        if (preferences.Approvals.Any(approval => approval.RepositoryId == repositoryId &&
                                                  approval.ProviderId == "ChatGPT Codex CLI" &&
                                                  approval.SafetyPolicyVersion == AiDiffSafetyPolicy.Version)) return true;

        var confirmation = dialogs.Ask("AI analysis",
            $"This repository approval permits optional processing by the signed-in ChatGPT workspace. This analysis will transfer {preview.TransferableSections} changed section(s), up to {preview.TransferableCharacters:N0} characters. {preview.ExcludedSections} section(s) are excluded and stay local. Approval is invalidated when repository configuration, provider, or the safety policy changes. Type ALLOW to approve this repository.");
        if (!string.Equals(confirmation, "ALLOW", StringComparison.Ordinal))
        {
            status.Message = "AI analysis was not approved.";
            return false;
        }

        var root = Path.GetFullPath(repositoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var approvals = preferences.Approvals.Where(approval =>
            !approval.RepositoryId.StartsWith(root + "|", StringComparison.OrdinalIgnoreCase)).ToList();
        approvals.Add(new AiRepositoryApprovalModel(repositoryId, "ChatGPT Codex CLI",
            AiDiffSafetyPolicy.Version, DateTimeOffset.UtcNow));
        preferences.SetApprovals(approvals);
        return true;
    }

    public bool ApproveDashboard(RepoDashboardInventoryModel inventory)
    {
        const string provider = "ChatGPT Codex CLI Dashboard";
        var repositoryId = RepositoryIdentity(inventory.RepositoryPath);
        if (preferences.Approvals.Any(approval => approval.RepositoryId == repositoryId &&
                                                  approval.ProviderId == provider &&
                                                  approval.SafetyPolicyVersion == RepoDashboardSafetyPolicy.Version)) return true;

        var german = preferences.Language == "Deutsch";
        var message = german
            ? $"Die Dashboard-Analyse sendet Quelltext an deinen angemeldeten ChatGPT-Workspace. Jetzt: {inventory.Files.Count} von {inventory.CandidateFiles} Dateien, bis zu {inventory.TransferCharacters:N0} Zeichen; {inventory.Exclusions.Count} Dateien bleiben ausgeschlossen. Diese einmalige Freigabe gilt auch für künftig hinzugefügte zulässige Dateien in diesem Repository. Du kannst sie in den Einstellungen widerrufen. Tippe ALLOW zur Freigabe."
            : $"Dashboard analysis sends source text to your signed-in ChatGPT workspace. Now: {inventory.Files.Count} of {inventory.CandidateFiles} files, up to {inventory.TransferCharacters:N0} characters; {inventory.Exclusions.Count} files are excluded. This one-time approval also covers eligible files added later to this repository. You can revoke it in settings. Type ALLOW to approve.";
        if (!string.Equals(dialogs.Ask(german ? "Dashboard-KI-Freigabe" : "Dashboard AI approval", message),
                "ALLOW", StringComparison.Ordinal))
        {
            status.Message = german ? "Dashboard-KI nicht freigegeben." : "Dashboard AI was not approved.";
            return false;
        }
        var root = Path.GetFullPath(inventory.RepositoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var approvals = preferences.Approvals.Where(approval =>
            !(approval.RepositoryId.StartsWith(root + "|", StringComparison.OrdinalIgnoreCase) &&
              approval.ProviderId == provider)).ToList();
        approvals.Add(new AiRepositoryApprovalModel(repositoryId, provider,
            RepoDashboardSafetyPolicy.Version, DateTimeOffset.UtcNow));
        preferences.SetApprovals(approvals);
        return true;
    }

    public void Revoke(string repositoryPath)
    {
        var root = Path.GetFullPath(repositoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        preferences.SetApprovals(preferences.Approvals.Where(approval =>
            !approval.RepositoryId.StartsWith(root + "|", StringComparison.OrdinalIgnoreCase)).ToList());
        status.Message = preferences.Language == "Deutsch"
            ? "Die KI-Freigabe für dieses Repository wurde widerrufen."
            : "AI approval for this repository was revoked.";
    }

    private static string RepositoryIdentity(string repositoryPath)
    {
        var root = Path.GetFullPath(repositoryPath)
            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var config = Path.Combine(root, ".git", "config");
        var configHash = File.Exists(config)
            ? Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(config)))
            : "NO_CONFIG";
        return $"{root}|{configHash}";
    }
}
