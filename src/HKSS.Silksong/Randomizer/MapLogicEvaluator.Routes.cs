#nullable disable
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace SilksongRandomizer;

internal static partial class MapLogicEvaluator
{
    private const string RouteRoomPrefix = "Room Node: ";
    private const string RouteLandingPrefix = "Entrance landing: ";

    private static RoomGeometry routeGeometry;
    private static Dictionary<string, string> routeRoomNames;
    private static ParsedPayload indexedRoutePayload;
    private static Dictionary<string, List<(string Destination, LogicRequirement Requirement)>> routeEdges;
    private static HoverLogicContext lastRouteContext;
    private static (string Origin, string Location, string Scene) lastRouteRequest;
    private static string lastRouteRoom;
    private static bool loggedRouteFailure;

    internal static string NextCheckRouteRoom(SaveState state, string location, string destinationScene)
    {
        var hero = HeroController.SilentInstance;
        string currentScene = GameManager.SilentInstance?.sceneName;
        if (state == null || string.IsNullOrEmpty(location) || string.IsNullOrEmpty(currentScene) ||
            hero == null || string.IsNullOrEmpty(destinationScene))
            return null;

        try
        {
            ParsedPayload payload = GetPayload(state);
            if (payload == null || !payload.Requirements.TryGetValue(location, out var check) || check.LogicUnknown)
                return null;

            if (routeGeometry == null)
            {
                routeGeometry = RoomGeometry.Load(BundledMapLogic.RoomGeometry);
                routeRoomNames = routeGeometry.Rooms.Values.GroupBy(room => room.Id, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First().Name, StringComparer.Ordinal);
            }
            if (!TryRouteRoom(destinationScene, out var destination)) return null;
            Vector3 position = hero.transform.position;
            string originScene = routeGeometry.Rooms.ContainsKey(currentScene) ? currentScene : GameManager.GetBaseSceneName(currentScene);
            string origin = routeGeometry.Locate(originScene, position.x, position.y).Tracker;
            if (RoomForNode(origin) is not string originRoom || originRoom == destination.Id) return null;

            HoverLogicContext context = GetHoverLogicContext(state, payload);
            var request = (origin, location, destinationScene);
            if (ReferenceEquals(lastRouteContext, context) && lastRouteRequest == request)
                return lastRouteRoom;

            lastRouteContext = context;
            lastRouteRequest = request;
            lastRouteRoom = FindNextRouteRoom(context, check, state.goalCompleted, origin, originRoom, destination.Id);
            return lastRouteRoom;
        }
        catch (Exception ex)
        {
            if (!loggedRouteFailure)
            {
                loggedRouteFailure = true;
                RandomizerPlugin.Log?.LogWarning($"Could not find a map route: {ex.Message}");
            }
            return null;
        }
    }

    private static bool TryRouteRoom(string scene, out RoomGeometry.Room room) =>
        routeGeometry.Rooms.TryGetValue(scene, out room) ||
        routeGeometry.Rooms.TryGetValue(GameManager.GetBaseSceneName(scene), out room);

    private static string RoomForNode(string name)
    {
        if (string.IsNullOrEmpty(name) || !name.StartsWith(RouteRoomPrefix, StringComparison.Ordinal) || name.Contains('\n'))
            return null;
        int separator = name.IndexOf('#', RouteRoomPrefix.Length);
        return separator >= 0 ? name.Substring(RouteRoomPrefix.Length, separator - RouteRoomPrefix.Length) : null;
    }

    private static bool IsRouteNode(string term) =>
        term != null && (term.StartsWith(RouteRoomPrefix, StringComparison.Ordinal) || term.StartsWith(RouteLandingPrefix, StringComparison.Ordinal));

    private static string RouteSource(LogicRequirement requirement)
    {
        if (requirement.AllOf == null || requirement.AnyOf?.Any(IsRouteNode) == true) return null;
        string source = null;
        foreach (string term in requirement.AllOf)
        {
            if (!IsRouteNode(term)) continue;
            if (source != null) return null;
            source = term;
        }
        return source;
    }

    private static void IndexRouteEdges(ParsedPayload payload)
    {
        if (ReferenceEquals(indexedRoutePayload, payload)) return;
        routeEdges = new Dictionary<string, List<(string, LogicRequirement)>>(StringComparer.Ordinal);
        foreach (var entry in payload.AbstractRequirements)
        {
            if (!IsRouteNode(entry.Key) || entry.Value.LogicUnknown) continue;
            foreach (LogicRequirement alternative in GetAlternatives(entry.Value))
            {
                string source = RouteSource(alternative);
                if (source == null) continue;
                if (!routeEdges.TryGetValue(source, out var outgoing))
                {
                    outgoing = new List<(string, LogicRequirement)>();
                    routeEdges.Add(source, outgoing);
                }
                outgoing.Add((entry.Key, alternative));
            }
        }
        indexedRoutePayload = payload;
    }

    private static string FindNextRouteRoom(HoverLogicContext context, LogicRequirement check,
        bool goalCompleted, string origin, string originRoom, string destinationRoom)
    {
        ParsedPayload payload = context.Payload;
        IndexRouteEdges(payload);
        bool hasCrest = CrestItemNames.Any(item => CountItem(context.Inventory, item) > 0);
        var activeLocations = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        bool Satisfied(LogicRequirement clause) => SatisfiesRequirement(clause, goalCompleted,
            context.AbstractValues, context.Inventory, hasCrest, context.HasSilkSpear, payload.Requirements,
            payload.Dependencies, payload.SkipsTier, activeLocations);

        var destinationNodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (LogicRequirement clause in GetAlternatives(check))
        {
            string node = RouteSource(clause);
            if (RoomForNode(node) == destinationRoom && Satisfied(clause)) destinationNodes.Add(node);
        }
        if (destinationNodes.Count == 0) return null;

        var pending = new Queue<(string Node, string FirstRoom)>();
        var visited = new HashSet<string>(StringComparer.Ordinal) { origin };
        pending.Enqueue((origin, null));
        while (pending.Count > 0)
        {
            var (node, firstRoom) = pending.Dequeue();
            if (destinationNodes.Contains(node))
                return firstRoom != null && routeRoomNames.TryGetValue(firstRoom, out string name) ? name : null;
            if (!routeEdges.TryGetValue(node, out var outgoing)) continue;
            foreach (var (next, requirement) in outgoing)
            {
                if (visited.Contains(next) || !context.AbstractValues.TryGetValue(next, out bool inLogic) ||
                    !inLogic || !Satisfied(requirement)) continue;
                visited.Add(next);
                string room = RoomForNode(next);
                pending.Enqueue((next, firstRoom ?? (room != originRoom ? room : null)));
            }
        }
        return null;
    }
}
