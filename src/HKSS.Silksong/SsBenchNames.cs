using System;
using System.Collections.Generic;
using HKSS.Core;
using HKSS.Unity;
using Newtonsoft.Json.Linq;
using SilksongRandomizer;

namespace HKSS.Silksong;

/// <summary>
/// Names uncatalogued Silksong benches after their room in the bundled room geometry, so the
/// Benchwarp list and the map picker show the sub-zone (Choral Chambers, Bone Bottom...) instead
/// of the broad map zone and a raw scene name.
/// </summary>
internal static class SsBenchNames
{
    private static Dictionary<string, (string Area, string Room)>? _rooms;

    internal static void Install() => BenchCatalog.RoomNames = Lookup;

    private static (string Area, string Room)? Lookup(string scene)
    {
        _rooms ??= Load();
        return _rooms.TryGetValue(scene, out var names) ? names : null;
    }

    private static Dictionary<string, (string Area, string Room)> Load()
    {
        var rooms = new Dictionary<string, (string, string)>(StringComparer.OrdinalIgnoreCase);
        try
        {
            if (BundledMapLogic.RoomGeometry?["rooms"] is not JArray list) return rooms;
            foreach (JToken token in list)
            {
                if (token is not JObject room) continue;
                string? scene = room.Value<string>("in_game_id")?.Trim();
                string? area = room.Value<string>("room_group_name");
                string? name = room.Value<string>("name");
                if (string.IsNullOrEmpty(scene) || string.IsNullOrWhiteSpace(area) || string.IsNullOrWhiteSpace(name))
                    continue;
                rooms[scene!] = (area!, name!);
            }
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"[Benchwarp] Room names unavailable: {ex.Message}");
        }
        return rooms;
    }
}
