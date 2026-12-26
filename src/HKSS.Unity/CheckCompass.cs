using UnityEngine;

namespace HKSS.Unity;

internal struct CheckCompass
{
    private bool _hasTarget;
    private bool _progression;
    private float _distanceSquared;
    private Vector2 _offset;
    private string? _name;
    internal readonly string? TargetName => _name;
    internal string? TargetScene { get; private set; }

    internal bool Consider(string name, Vector2 offset, bool progression, string? scene = null)
    {
        float distanceSquared = offset.sqrMagnitude;
        if (_hasTarget)
        {
            if (_progression && !progression)
                return false;
            if (_progression == progression &&
                (distanceSquared > _distanceSquared ||
                 (distanceSquared == _distanceSquared && string.CompareOrdinal(name, _name) >= 0)))
                return false;
        }

        _hasTarget = true;
        _progression = progression;
        _distanceSquared = distanceSquared;
        _offset = offset;
        _name = name;
        TargetScene = scene;
        return true;
    }

    internal readonly void Draw(bool hasMapPosition, string? nextStep = null)
    {
        var bounds = new Rect(16f, 16f, Mathf.Min(460f, Screen.width - 32f), nextStep == null ? 51f : 71f);
        string title = _progression ? "Hinted progression" : "Nearest reachable check";
        GUI.Box(bounds, title);
        string direction = _distanceSquared < 0.0001f ? "Here" : Heading(_offset);
        string detail = !hasMapPosition ? "Your current room has no map position."
            : _hasTarget ? $"{direction} · {_name}" : "No reachable checks among visible pins.";
        GUI.Label(new Rect(bounds.x + 10f, bounds.y + 21f, bounds.width - 20f, 24f), detail);
        if (nextStep != null)
            GUI.Label(new Rect(bounds.x + 10f, bounds.y + 41f, bounds.width - 20f, 24f), nextStep);
    }

    private static string Heading(Vector2 offset)
    {
        int octant = Mathf.RoundToInt(Mathf.Atan2(offset.y, offset.x) * Mathf.Rad2Deg / 45f);
        return octant switch
        {
            0 => "East",
            1 => "Northeast",
            2 => "North",
            3 => "Northwest",
            4 or -4 => "West",
            -3 => "Southwest",
            -2 => "South",
            _ => "Southeast",
        };
    }
}
