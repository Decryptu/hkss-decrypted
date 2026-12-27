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
        UiTheme.EnsureInitialized();
        float height = nextStep == null ? 58f : 78f;
        var bounds = new Rect(16f, 16f, Mathf.Min(460f, Screen.width - 32f), height);
        string title = _progression ? "HINTED PROGRESSION" : "NEAREST REACHABLE CHECK";

        GUI.Box(bounds, GUIContent.none, UiTheme.CardStyle);

        Color titleColor = _progression ? UiTheme.GoldColor : UiTheme.AccentColor();
        UiTheme.DrawStatusDiamond(new Rect(bounds.x + 12f, bounds.y + 13f, 8f, 8f), titleColor);

        GUIStyle headerStyle = UiTheme.SectionStyle;
        Color prevHeader = headerStyle.normal.textColor;
        headerStyle.normal.textColor = titleColor;
        GUI.Label(new Rect(bounds.x + 26f, bounds.y + 7f, bounds.width - 38f, 20f), title, headerStyle);
        headerStyle.normal.textColor = prevHeader;

        string direction = _distanceSquared < 0.0001f ? "Here" : Heading(_offset);
        string detail = !hasMapPosition ? "Your current room has no map position."
            : _hasTarget ? $"{direction}  ·  {_name}" : "No reachable checks among visible pins.";
        GUI.Label(new Rect(bounds.x + 12f, bounds.y + 29f, bounds.width - 24f, 22f), detail, UiTheme.BodyNoWrapStyle);
        if (nextStep != null)
            GUI.Label(new Rect(bounds.x + 12f, bounds.y + 50f, bounds.width - 24f, 20f), nextStep, UiTheme.DimStyle);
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
