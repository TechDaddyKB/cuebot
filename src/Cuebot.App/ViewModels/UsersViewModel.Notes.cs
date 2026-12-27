using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Users;

namespace Cuebot.App.ViewModels;

/// <summary>The streamer's private title and note for the selected viewer.</summary>
public sealed partial class UsersViewModel
{
    private readonly ViewerNotes? _notes;
    private ViewerRef? _noteOf;
    private ViewerNote? _loadedNote;

    [ObservableProperty] private bool _showsNote;
    [ObservableProperty] private string _noteOwner = "";
    [ObservableProperty] private string _noteTitle = "";
    [ObservableProperty] private string _noteText = "";

    /// <summary>Adds viewers with a note who have not chatted since: an imported note has to be found too.</summary>
    private IReadOnlyCollection<UserRecord> WithNotes(IReadOnlyCollection<UserRecord> seen)
    {
        if (_notes?.List() is not { Count: > 0 } notes) return seen;
        var known = seen.Select(u => u.Key).ToHashSet(StringComparer.Ordinal);
        return [.. seen, .. notes.Select(n => new UserRecord { Platform = AccountLinks.DisplayName(n.Platform), UserId = n.UserId, UserName = n.UserName }).Where(u => !known.Contains(u.Key))];
    }

    private void SelectNoteOf(UserRowViewModel? row)
    {
        if (_notes is null || _refilling && row is null) return;   // the list is filled again after each chat message
        if (row is not { User: { UserId.Length: > 0 } user })
        {
            (_noteOf, ShowsNote) = (null, false);
            return;
        }
        // Same viewer: what is being typed stays.
        if (_noteOf is { } now && now.UserId == user.UserId && string.Equals(now.Platform, user.Platform, StringComparison.OrdinalIgnoreCase)) return;
        _noteOf = new(user.Platform, user.UserId, user.UserName);
        LoadNote();
        NoteOwner = "Note about " + (row.Name.Length > 0 ? row.Name : user.UserId);
        ShowsNote = true;
    }

    private void LoadNote()
    {
        _loadedNote = _notes!.Get(_noteOf!.Platform, _noteOf.UserId);
        NoteTitle = _loadedNote?.Title ?? "";
        NoteText = _loadedNote?.Note ?? "";
    }

    /// <summary>Changed somewhere else, by an import for example: shown, unless something else is typed here.</summary>
    private void OnNotesChanged()
    {
        if (_noteOf is not null && NoteTitle == (_loadedNote?.Title ?? "") && NoteText == (_loadedNote?.Note ?? "")) LoadNote();
        ScheduleUsersRefresh();
    }

    [RelayCommand]
    private void SaveNote()
    {
        if (_notes is null || _noteOf is not { } viewer) return;
        _notes.Set(viewer.Platform, viewer.UserId, viewer.UserName, NoteTitle, NoteText);
        LoadNote();
        UsersStatus = _loadedNote is null ? "No note is kept now." : "Saved the note.";
    }
}
