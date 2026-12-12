using System.Collections;
using System.Windows.Input;
using System.Windows.Threading;
using Sacc.App.Infrastructure;
using Sacc.Core.Model;

namespace Sacc.App.ViewModels;

/// <summary>Kept for source compatibility; the kit save model is now global (Save all kits + autosave).</summary>
public enum SaveChoice { Save, Discard, Cancel }

/// <summary>
/// Kit saving: every kit shares one "unsaved changes" flag. "Save all kits" writes them all at once, and — unless kit
/// autosave is turned off — a timer saves them automatically ten minutes after the last change, first showing a
/// sixty-second countdown the user can stop. No per-kit prompt or revert any more.
/// </summary>
public sealed partial class MainViewModel
{
    private readonly Func<string, SaveChoice> _confirmSave;   // no longer used for kits; kept so the constructor is unchanged

    private bool _kitsDirty;

    /// <summary>True when any kit has edits not yet written to disk. (Name kept for existing bindings and callers.)</summary>
    public bool KitEditorDirty
    {
        get => _kitsDirty;
        private set
        {
            if (!Set(ref _kitsDirty, value)) return;
            Raise(nameof(KitDirtyLabel));
            CommandManager.InvalidateRequerySuggested();
        }
    }

    public string KitDirtyLabel => _kitsDirty ? "● Unsaved changes" : "";

    /// <summary>Whether kit edits save automatically ten minutes after the last change (a persisted setting).</summary>
    public bool KitAutosave
    {
        get => Settings.KitAutosave;
        set
        {
            if (value == Settings.KitAutosave) return;
            Settings.KitAutosave = value;
            Raise();
            Save();
            if (value) { if (KitEditorDirty) RestartAutosaveTimer(); }
            else _autosaveTimer?.Stop();
        }
    }

    /// <summary>Set by the view: show the 60-second autosave countdown. Returns true to save now, false to postpone.</summary>
    public Func<bool>? AutosaveConfirm { get; set; }

    private DispatcherTimer? _autosaveTimer;
    private bool _autosavePromptOpen;

    private ICommand? _saveKit;
    public ICommand SaveKitCommand => _saveKit ??= new RelayCommand(SaveAllKits, () => KitEditorDirty);

    /// <summary>A kit changed: raise the shared unsaved flag and restart the autosave countdown from now.</summary>
    public void MarkKitDirty()
    {
        KitEditorDirty = true;
        RestartAutosaveTimer();
    }

    /// <summary>Write every kit to disk and clear the unsaved flag.</summary>
    public void SaveAllKits()
    {
        Save();
        MarkKitsSaved();
        Status = "Saved all kits.";
    }

    /// <summary>Clear the unsaved flag and stop the autosave countdown — the kits are on disk now.</summary>
    private void MarkKitsSaved()
    {
        KitEditorDirty = false;
        _autosaveTimer?.Stop();
    }

    private void RestartAutosaveTimer()
    {
        if (!Settings.KitAutosave) return;
        _autosaveTimer ??= BuildAutosaveTimer();
        _autosaveTimer.Stop();
        _autosaveTimer.Start();   // ten minutes from now
    }

    private DispatcherTimer BuildAutosaveTimer()
    {
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMinutes(10) };
        timer.Tick += (_, _) => AutosaveDue();
        return timer;
    }

    private void AutosaveDue()
    {
        _autosaveTimer?.Stop();
        if (_autosavePromptOpen || !Settings.KitAutosave || !KitEditorDirty) return;
        _autosavePromptOpen = true;
        try
        {
            // The view shows a 60-second countdown: true = save now (or it ran out), false = the user stopped it.
            if (AutosaveConfirm?.Invoke() ?? true)
            {
                if (KitEditorDirty) SaveAllKits();
            }
            else
            {
                RestartAutosaveTimer();   // postponed — ask again after another idle stretch
            }
        }
        finally
        {
            _autosavePromptOpen = false;
        }
    }

    // ---- compatibility shims for the old per-kit model (now global + autosave) ----

    /// <summary>Always proceeds: there's no per-kit leave prompt any more (autosave / Save all cover persistence).</summary>
    public bool FlushKitEditsForNavigation() => true;

    /// <summary>Clear the unsaved flag without writing — for when a kit is removed (its deletion is saved separately).</summary>
    private void ClearKitDirty() => KitEditorDirty = false;

    // ---- Locations: delete the whole (multi-)selection, after a confirm.

    /// <summary>Delete the selected location(s) after confirming; falls back to the single selected row.</summary>
    public void DeleteBookmarks(IList? selected)
    {
        var doomed = selected?.Cast<Bookmark>().ToList() ?? new List<Bookmark>();
        if (doomed.Count == 0 && SelectedBookmark != null) doomed.Add(SelectedBookmark);
        if (doomed.Count == 0) return;

        var msg = doomed.Count == 1
            ? $"Delete location '{doomed[0].Name}'?"
            : $"Delete these {doomed.Count} locations?";
        if (!_confirm(msg)) return;

        foreach (var b in doomed) Bookmarks.Remove(b);
        Save();
        Status = doomed.Count == 1 ? $"Deleted location '{doomed[0].Name}'." : $"Deleted {doomed.Count} locations.";
    }
}
