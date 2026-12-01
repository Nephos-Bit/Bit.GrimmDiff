namespace GrimmDiff.Gui.Abstracts.Models;

public sealed record ReleaseNotesModel(string Version, IReadOnlyList<ReleaseNoteEntryModel> German,
    IReadOnlyList<ReleaseNoteEntryModel> English)
{
    public IReadOnlyList<ReleaseNoteEntryModel> ForLanguage(string language)
    {
        return language == "Deutsch" ? German : English;
    }
}
