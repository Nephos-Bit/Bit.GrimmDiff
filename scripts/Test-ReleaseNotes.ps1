param(
    [Parameter(Mandatory)]
    [string]$Path,
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+([\-+][0-9A-Za-z.-]+)?$')]
    [string]$Version
)

$ErrorActionPreference = "Stop"
$content = Get-Content -LiteralPath $Path -Raw
$title = [regex]::Match($content, "\A# GrimmDiff $([regex]::Escape($Version))\r?\n")
if (-not $title.Success) {
    throw "Release notes must start with '# GrimmDiff $Version'."
}

$sections = [regex]::Matches($content, '(?m)^## (Deutsch|English)\r?$')
if ($sections.Count -ne 2 -or $sections[0].Groups[1].Value -ne 'Deutsch' -or $sections[1].Groups[1].Value -ne 'English') {
    throw "Release notes must contain one Deutsch and one English section in that order."
}
if (-not [string]::IsNullOrWhiteSpace($content.Substring($title.Length, $sections[0].Index - $title.Length))) {
    throw "Release notes must start with the language sections after the title."
}

for ($index = 0; $index -lt $sections.Count; $index++) {
    $section = $sections[$index]
    $end = if ($index -eq $sections.Count - 1) { $content.Length } else { $sections[$index + 1].Index }
    $body = $content.Substring($section.Index + $section.Length, $end - ($section.Index + $section.Length))
    $entries = [regex]::Matches($body, '(?m)^### (?<title>[^\r\n]+)\r?$')
    if ($entries.Count -lt 3 -or $entries.Count -gt 6) {
        throw "Each language section must contain 3 to 6 entries with ### headings."
    }
    if (-not [string]::IsNullOrWhiteSpace($body.Substring(0, $entries[0].Index))) {
        throw "Each language section must start with an entry heading."
    }
    for ($entryIndex = 0; $entryIndex -lt $entries.Count; $entryIndex++) {
        $entry = $entries[$entryIndex]
        $entryEnd = if ($entryIndex -eq $entries.Count - 1) { $body.Length } else { $entries[$entryIndex + 1].Index }
        $description = $body.Substring($entry.Index + $entry.Length, $entryEnd - ($entry.Index + $entry.Length)).Trim()
        if ([string]::IsNullOrWhiteSpace($entry.Groups['title'].Value) -or
            [string]::IsNullOrWhiteSpace($description) -or
            $description -match '(?m)^#{1,6}\s') {
            throw "Every release note entry needs a heading and an explanatory paragraph."
        }
    }
}
