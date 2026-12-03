# GrimmDiff technical guide

## Requirements

- Windows 10 or later
- [Git for Windows](https://git-scm.com/download/win)
- .NET 11 SDK to build from source
- Optional: [Codex CLI](https://developers.openai.com/codex/cli/) signed in with ChatGPT for AI analysis

## Build from source

```powershell
git clone https://github.com/Nephos-Bit/Bit.GrimmDiff.git
cd Bit.GrimmDiff
dotnet run --project src/GrimmDiff.Gui
```

Run the test suite with:

```powershell
dotnet run --project tests/GrimmDiff.Logic.Tests
dotnet run --project tests/GrimmDiff.Data.Tests
dotnet run --project tests/GrimmDiff.Gui.Tests
```

To create a portable self-contained Windows archive:

```powershell
.\scripts\Publish-Portable.ps1
```

The archive is created under `artifacts/`.

## Create a release and updates

1. Choose a three-part SemVer version, for example `1.2.0`.
2. Before tagging, check `ReleaseNotes.md` against the changes since the last SemVer tag. Keep three to six matching entries in each language section; each entry needs a short `###` heading and an explanatory paragraph. Validate it with `./scripts/Test-ReleaseNotes.ps1 -Path "$PWD/ReleaseNotes.md" -Version 1.2.0`.
3. Create and push the matching tag: `git tag v1.2.0` and `git push origin v1.2.0`.
4. The GitHub Actions **Release** workflow builds the .NET 11 application, creates Velopack packages, and publishes the GitHub Release. It then prepares an empty bilingual notes file for the next patch version.
5. Download and test `GrimmDiff-Setup.exe` from the release. Future versions are then offered by the app on startup.

For a local package or a release recovery, install the matching Velopack CLI version and run:

```powershell
dotnet tool install -g vpk --version 1.2.161
$env:VPK_TOKEN = "<GitHub token with repository contents write access>"
.\scripts\Publish-Velopack.ps1 -Version 1.2.0 -VpkPath vpk
vpk upload github --repoUrl https://github.com/Nephos-Bit/Bit.GrimmDiff --outputDir .\artifacts\Releases --channel win --publish
```

The `Velopack` NuGet package and `vpk` must use the same version. Keep all generated update assets (`releases.win.json`, full and delta `.nupkg` files) attached to their GitHub Releases; renaming or deleting them breaks updates. Existing portable ZIP installs must be replaced once with `GrimmDiff-Setup.exe` before they can update themselves.

## Technology

- C# and .NET 11
- WPF
- Git CLI integration
- AvalonEdit and DiffPlex
- Codex CLI for optional AI analysis

## Repository dashboard

Open a Git repository, choose **Repository dashboard** in the left vertical toolbar, and start a scan manually. **Diff view** remains the default and has an adjacent toolbar button. The repository history panel stays visible in both views. The dashboard reads the current working tree, including non-ignored untracked files. It excludes protected paths, likely credentials, binary files, links, generated directories, and files over the transfer limits. The first dashboard scan requires a separate repository approval; this approval also covers eligible files added later and can be revoked in AI privacy settings. The scan does not run repository code. Codex receives only selected file contents through the existing read-only, web-disabled structured runner. Findings cite a file and line; data leaks and performance bottlenecks are static suspicions, not verified runtime measurements. Their expanded entries link evidenced source and target nodes to modules; unresolved targets are omitted, and older saved results can use their cited source path. Selecting a link returns to the module overview, highlights the module, and scrolls it into view. Complex module graphs are divided into semantic subgroups, with up to eight groups per level and twelve components at leaf level. Breadcrumbs allow direct navigation to any parent level; the detail layout uses at most four columns. Completed results, including the group hierarchy, are saved per repository under `%LOCALAPPDATA%\GrimmDiff\RepoDashboards`, outside the repository. Reopening a repository loads its saved result, then compares its snapshot with the current working tree; changes mark it stale until the next manual scan. The cache contains the analysis result, not the transferred source contents.

The graph groups files by project or package manifests, then by top-level directory when no manifest defines a module. A separate structured Codex pass names analyzed modules by their functional role; the card shows that name above its source area, and falls back to the directory name when naming fails. Evidenced cross-module connections determine the left-to-right layout and appear as arrows immediately; modules without evidenced connections are placed separately. The initial zoom fits all modules in the available graph viewport. Selecting a module highlights its arrows and filters the information pane to its related flows. Open it to inspect components laid out by their evidenced internal data flows, then select a component to filter its flows; use the breadcrumb trail to return directly to the module or group overview. Each flow in the information pane shows source and target, relation, then file-and-line evidence. Possible data leaks and performance suspicions appear in separate expandable lists before the architecture assessments. All findings expand in place to show detail, impact and file-and-line evidence. The information pane can be resized with the divider.

Test-only directories, test projects, and recognizable test files are excluded before content transfer and module detection. They remain visible as exclusions. The data-flow list starts collapsed and expands together with the selected flow detail. Dashboard caches from the previous format are ignored because their architecture summaries may include tests; run a manual scan to create a new result.
