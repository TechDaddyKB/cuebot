namespace Cuebot.Core.Transfer.Profile.Import;

public sealed partial class ProfileImportService
{
    /// <summary>Offers from all imports that still apply. The ledger stores no names or instructions.</summary>
    public async Task<IReadOnlyList<ImportedOffItem>> AwaitingSwitchAsync()
    {
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (!_ledger.HasItems) return [];
            var profile = ActiveProfile?.Invoke().Id;
            ThrowIfOtherProfile(profile);
            using var lease = _journal.Acquire();
            var offered = _ledger.Offered();
            if (offered.Count == 0) return [];
            var result = new List<ImportedOffItem>();
            var snapshot = _profile.Snapshot;
            var actions = snapshot.Actions.Where(a => a.Review?.FromProfile == true).Select(a => a.Id).ToHashSet();
            foreach (var a in snapshot.Actions)
                Add(a.Id, ActionStore.Id, TransferKind.Action, a.Name, a.Enabled);
            foreach (var c in _commands.Snapshot)
                Add(c.Id, ChatCommandStore.Id, TransferKind.Command, c.Name, c.Enabled);
            foreach (var g in snapshot.TimerGroups)
                Add(g.Id, TimerGroupStore.Id, TransferKind.TimerGroup, g.Name, g.Enabled);
            // Already switched on elsewhere or deleted.
            if (offered.Count > 0 && !_journal.NeedsRecovery) _ledger.Dismiss(offered.Keys);
            return result;

            void Add(Guid id, string store, TransferKind kind, string name, bool enabled)
            {
                if (enabled || offered.GetValueOrDefault(id) != store) return;
                offered.Remove(id);
                result.Add(new(kind, id, name, true, "", []) { ImportedActions = actions, ProfileId = profile });
            }
        }
        finally
        {
            _busy.Release();
        }
    }

    public async Task DismissAsync(ImportedOffItem item)
    {
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            ThrowIfOtherProfile(item.ProfileId);
            using var lease = _journal.Acquire();
            if (_journal.NeedsRecovery) throw new ImportStaleException();
            _ledger.Dismiss([item.Id]);
        }
        finally
        {
            _busy.Release();
        }
    }
}
