using GrimmDiff.Gui.Abstracts.Models;

namespace GrimmDiff.Gui.Abstracts.Services;

public interface IUserDialogService
{
    string? SelectRepository();
    string? Ask(string title, string prompt);
    bool Confirm(string title, string message);
    void ShowInformation(string title, string message);
    void ShowReleaseNotes(string title, IReadOnlyList<ReleaseNoteEntryModel> notes);
}
