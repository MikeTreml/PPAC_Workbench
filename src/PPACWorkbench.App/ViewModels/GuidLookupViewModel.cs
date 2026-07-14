using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PPACWorkbench.App.Services;
using PPACWorkbench.Core.Lookup;
using PPACWorkbench.Core.RunHistory;

namespace PPACWorkbench.App.ViewModels;

public sealed partial class GuidLookupViewModel(
    GuidLookupService lookupService,
    WorkbenchSession session,
    RunHistoryStore historyStore) : OperationViewModel(session, historyStore)
{
    [ObservableProperty]
    private string inputText = "";

    public ObservableCollection<GuidLookupMatch> Matches { get; } = [];

    [RelayCommand]
    private async Task SearchAsync()
    {
        var guids = GuidLookupService.ExtractGuids(InputText);
        if (guids.Count == 0)
        {
            Status = "No GUIDs found in the input text";
            Log(Status);
            return;
        }

        await RunOperationAsync("lookup.guids", "Searching GUIDs", async ct =>
        {
            Matches.Clear();

            // 1. Tenant environment inventory (pac admin list) - resolves environment / organization
            //    ids without a Dataverse connection. Uses the already-loaded list; Refresh to populate.
            if (Session.Environments.Count == 0)
            {
                Log("Environment list is empty - load environments (Refresh) to resolve environment ids");
            }

            var inventoryMatches = GuidLookupService.MatchEnvironmentInventory(Session.Environments, guids);
            foreach (var match in inventoryMatches)
            {
                Matches.Add(match);
            }

            // 2. Dataverse tables (pac env fetch) - only when an environment is selected. A failure
            //    here (auth, no access) must not discard the inventory matches above.
            if (SelectedEnvironment is { } selected)
            {
                var environment = selected.EnvironmentUrl ?? selected.EnvironmentId;
                Log($"Searching {guids.Count} GUID(s) across Dataverse tables in {environment}");
                try
                {
                    foreach (var match in await lookupService.LookupAsync(environment, guids, CreateLogProgress(), ct))
                    {
                        Matches.Add(match);
                    }
                }
                catch (Exception ex)
                {
                    Log($"Dataverse table lookup failed: {ex.Message}");
                }
            }
            else
            {
                Log("No environment selected - skipped Dataverse table lookup (env/org ids still resolved above)");
            }

            var matchedGuids = Matches.Select(match => match.Value).ToHashSet();
            foreach (var guid in guids.Where(guid => !matchedGuids.Contains(guid)))
            {
                Log($"No match for {guid}");
            }

            return $"{matchedGuids.Count} of {guids.Count} GUID(s) matched ({Matches.Count} total matches)";
        });
    }
}
