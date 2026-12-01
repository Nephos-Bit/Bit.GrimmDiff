using System.Windows;
using GrimmDiff.Gui.Abstracts.Models;
using GrimmDiff.Gui.Abstracts.Services;
using GrimmDiff.Gui.Views.Dialogs;
using Microsoft.Win32;

namespace GrimmDiff.Gui.Services;

public sealed class WpfUserDialogService : IUserDialogService
{
    public string? SelectRepository()
    {
        var dialog = new OpenFolderDialog { Title = "Open Git repository" };
        return dialog.ShowDialog() == true ? dialog.FolderName : null;
    }

    public string? Ask(string title, string prompt)
    {
        return InputDialogView.Ask(title, prompt);
    }

    public bool Confirm(string title, string message)
    {
        return MessageBox.Show(message, title, MessageBoxButton.YesNo,
            MessageBoxImage.Information) == MessageBoxResult.Yes;
    }

    public void ShowInformation(string title, string message)
    {
        MessageBox.Show(message, title, MessageBoxButton.OK,
            MessageBoxImage.Information);
    }

    public void ShowReleaseNotes(string title, IReadOnlyList<ReleaseNoteEntryModel> notes)
    {
        ReleaseNotesDialogView.Show(title, notes);
    }
}
