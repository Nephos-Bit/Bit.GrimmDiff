using System.IO;
using System.Text.RegularExpressions;
using GrimmDiff.Gui.Abstracts.Models;

namespace GrimmDiff.Gui.Services;

public static partial class ReleaseNotesReaderService
{
    [GeneratedRegex("\\A# GrimmDiff (?<version>\\d+\\.\\d+\\.\\d+(?:[-+][0-9A-Za-z.-]+)?)\\r?\\n")]
    private static partial Regex TitlePattern();

    [GeneratedRegex("^## (?<language>Deutsch|English)\\r?$", RegexOptions.Multiline)]
    private static partial Regex SectionPattern();

    [GeneratedRegex("^### (?<title>[^\\r\\n]+)\\r?$", RegexOptions.Multiline)]
    private static partial Regex EntryPattern();

    [GeneratedRegex("^#{1,6}\\s", RegexOptions.Multiline)]
    private static partial Regex UnexpectedHeadingPattern();

    public static ReleaseNotesModel? Read(string path)
    {
        try
        {
            return Parse(File.ReadAllText(path));
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public static ReleaseNotesModel? Parse(string content)
    {
        var title = TitlePattern().Match(content);
        if (!title.Success) return null;

        var sections = SectionPattern().Matches(content);
        if (sections.Count != 2) return null;
        if (!string.IsNullOrWhiteSpace(content[title.Length..sections[0].Index])) return null;
        var german = ParseEntries(SectionBody(content, sections[0], sections[1].Index));
        var english = ParseEntries(SectionBody(content, sections[1], content.Length));
        return sections[0].Groups["language"].Value == "Deutsch" && sections[1].Groups["language"].Value == "English" &&
               german is not null && english is not null
            ? new ReleaseNotesModel(title.Groups["version"].Value, german, english)
            : null;
    }

    private static string SectionBody(string content, Match section, int end)
    {
        return content[(section.Index + section.Length)..end].Trim();
    }

    private static IReadOnlyList<ReleaseNoteEntryModel>? ParseEntries(string section)
    {
        var headings = EntryPattern().Matches(section);
        if (headings.Count is < 3 or > 6 || !string.IsNullOrWhiteSpace(section[..headings[0].Index])) return null;

        var entries = new List<ReleaseNoteEntryModel>(headings.Count);
        for (var index = 0; index < headings.Count; index++)
        {
            var heading = headings[index];
            var end = index + 1 < headings.Count ? headings[index + 1].Index : section.Length;
            var description = section[(heading.Index + heading.Length)..end].Trim();
            var entryTitle = heading.Groups["title"].Value.Trim();
            if (entryTitle.Length == 0 || description.Length == 0 || UnexpectedHeadingPattern().IsMatch(description))
                return null;
            entries.Add(new ReleaseNoteEntryModel(entryTitle, description));
        }

        return entries;
    }
}
