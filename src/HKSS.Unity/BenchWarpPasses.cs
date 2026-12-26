using System;
using System.Collections.Generic;
using System.Linq;
using HKSS.Core;

namespace HKSS.Unity;

internal static class BenchWarpPasses
{
    private static readonly Dictionary<string, ExtraCheckEntry> ActiveBenches = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<long> Passes = new();
    private static readonly HashSet<long> Reported = new();

    internal static void Load(RunState state)
    {
        ActiveBenches.Clear();
        Passes.Clear();
        Reported.Clear();
        foreach (long id in state.BenchChecks)
        {
            if (ExtraChecksCatalog.TryGetById(id, out ExtraCheckEntry? entry)
                && entry is { Kind: ExtraCheckKind.Bench } && entry.Game == HkssPlugin.ThisGame)
                ActiveBenches[entry.Scene] = entry;
        }
        Passes.UnionWith(state.BenchPasses);
        Reported.UnionWith(state.GetCheckedLocations(HkssPlugin.ThisGame));
    }

    internal static void Sync(ApClient client)
    {
        if (client.Session?.Locations.AllLocations is not { } locations)
            return;
        long[] active = locations.Where(id => ExtraChecksCatalog.TryGetById(id, out ExtraCheckEntry? entry)
            && entry is { Kind: ExtraCheckKind.Bench }).ToArray();
        try
        {
            RunState state = HkssPlugin.State.Load();
            if (!state.BenchChecks.SequenceEqual(active))
            {
                state.BenchChecks = active.ToList();
                HkssPlugin.State.Save(state);
            }
            Load(state);
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"Could not sync bench warp passes: {ex.Message}");
        }
    }

    internal static bool TryGrant(long itemId)
    {
        if (!ExtraChecksCatalog.TryGetByPassId(itemId, out ExtraCheckEntry? entry) || entry?.Game != HkssPlugin.ThisGame)
            return false;
        if (Passes.Contains(itemId))
            return true;
        HkssPlugin.State.UpdateStats(state =>
        {
            if (!state.BenchPasses.Contains(itemId))
                state.BenchPasses.Add(itemId);
        });
        Passes.Add(itemId);
        return true;
    }

    internal static void ReportRest(string scene, string marker)
    {
        if (!ActiveBenches.TryGetValue(scene, out ExtraCheckEntry? entry) || Reported.Contains(entry.Id))
            return;
        if (entry.NativeObjects.Length != 0 && !entry.NativeObjects.Contains(marker, StringComparer.OrdinalIgnoreCase))
            return;
        ApManager? ap = ApManager.Instance;
        if (ap == null)
            return;
        ap.ReportCheckById(entry.Id);
        Reported.Add(entry.Id);
#if HOLLOW_KNIGHT
        HKSS.HollowKnight.HkCheckMap.MarkDirty();
#else
        SilksongRandomizer.Patches.CheckMapMarkerManager.RequestCurrentMarkerStateRefresh();
#endif
    }

    internal static bool ShouldBlock(string scene)
    {
        if (!ActiveBenches.TryGetValue(scene, out ExtraCheckEntry? entry) || Passes.Contains(entry.PassId))
            return false;
        ApManager.Instance?.PushToast($"Warp needs {entry.PassName}.", ToastKind.Error);
        return true;
    }
}
