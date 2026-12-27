using System;
using System.Collections.Generic;
using HKSS.Core;
using HKSS.Unity;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HKSS.HollowKnight;

/// <summary>
/// In-game overlay for the Hollow Knight check map:
/// - Hotkeys: F10 (toggle live logic), F11 (cycle check filter), Shift+F11 (cycle visibility), F12 (toggle category icons)
/// - Hover tooltips (works with both controller center-crosshair panning and mouse hover)
/// - Compact bottom-left filter &amp; status bar while the World Map is open
/// </summary>
internal sealed class HkCheckMapOverlay : MonoBehaviour
{
    private const int MaxChecksInTooltip = 12;

    private readonly struct TooltipLine
    {
        public readonly string Text;
        public readonly Color Color;
        public readonly bool Bold;

        public TooltipLine(string text, Color color, bool bold = false)
        {
            Text = text;
            Color = color;
            Bold = bold;
        }
    }

    private static bool _usingMousePointer;
    private static Vector2 _lastMousePos;
    private float _lastMouseMoveTime;
    private HkMapPinRecord? _selected;
    private Vector2 _selectedPointer;
    private int _pinSelectionFrame = -1;
    private bool _showCompass;
    private float _nextCompassUpdate;
    private CheckCompass _compass;
    private string? _nextCompassExit;

    /// <summary>The world-map pointer in screen pixels: the mouse while it moves, the centre crosshair otherwise.</summary>
    internal static Vector2 Pointer => _usingMousePointer
        ? _lastMousePos
        : new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);

    internal static bool UsingMousePointer => _usingMousePointer;

    private GUIStyle? _labelStyle;
    private GUIStyle? _boldLabelStyle;
    private Font? _appliedDisplayFont;
    private Font? _appliedBodyFont;

    private void Update()
    {
        Keyboard? kb = Keyboard.current;
        if (kb != null && !ApOverlay.IsPanelOpen && !Benchwarp.IsPanelOpen)
        {
            if (PlayerOptions.Pressed(Shortcut.MapLogic))
            {
                bool next = !HkCheckMap.ShowLogic;
                HkCheckMap.ShowLogic = next;
                ApManager.Instance?.PushToast(
                    $"Map Logic: {(next ? "ON" : "OFF")} [{PlayerOptions.GetLabel(Shortcut.MapLogic)}]",
                    ToastKind.Info);
            }

            if (kb.f11Key.wasPressedThisFrame)
            {
                bool shift = kb.leftShiftKey.isPressed || kb.rightShiftKey.isPressed;
                if (shift)
                {
                    CycleVisibilityMode();
                }
                else
                {
                    CycleCheckFilter();
                }
            }

            if (kb.f12Key.wasPressedThisFrame)
            {
                bool next = !HkCheckMap.UseCategoryIcons;
                HkCheckMap.UseCategoryIcons = next;
                ApManager.Instance?.PushToast(
                    next ? "Map Icons: Category [F12]" : "Map Icons: Generic [F12]",
                    ToastKind.Info);
            }
        }

        if (HkCheckMap.IsWorldMapOpen)
        {
            if (!ApOverlay.IsPanelOpen && !Benchwarp.IsPanelOpen && PlayerOptions.Pressed(Shortcut.CheckCompass))
            {
                _showCompass = !_showCompass;
                _nextCompassUpdate = 0f;
            }
            Mouse? mouse = Mouse.current;
            if (mouse != null)
            {
                Vector2 pos = mouse.position.ReadValue();
                if ((pos - _lastMousePos).sqrMagnitude > 9f)
                {
                    _lastMousePos = pos;
                    _lastMouseMoveTime = Time.unscaledTime;
                    _usingMousePointer = true;
                }
            }

            // Switch back to center crosshair if mouse has been idle and map is panned via controller/keyboard
            if (_usingMousePointer && Time.unscaledTime - _lastMouseMoveTime > 2.5f)
            {
                _usingMousePointer = false;
            }
        }
        else
        {
            _usingMousePointer = false;
            _selected = null;
            _showCompass = false;
        }
    }

    private static void CycleCheckFilter()
    {
        int next = ((int)HkCheckMap.CheckFilter + 1) % 5;
        PlayerOptions.MapFilter.Value = CheckPinFilter.GameDefault;
        HkCheckMap.CheckFilter = (HkMapCheckFilter)next;
        ApManager.Instance?.PushToast($"Map Filter: {HkCheckMap.CheckFilter} [F11]", ToastKind.Info);
    }

    private static void CycleVisibilityMode()
    {
        int next = ((int)HkCheckMap.VisibilityMode + 1) % 4;
        HkCheckMap.VisibilityMode = (HkMapVisibilityMode)next;
        ApManager.Instance?.PushToast($"Map Visibility: {HkCheckMap.VisibilityMode} [Shift+F11]", ToastKind.Info);
    }

    private void EnsureStyles()
    {
        UiTheme.EnsureInitialized();
        Font? displayFont = UiTheme.DisplayBold;
        Font? bodyFont = UiTheme.BodyFont;
        if (_labelStyle != null && _appliedDisplayFont == displayFont && _appliedBodyFont == bodyFont)
            return;

        _appliedDisplayFont = displayFont;
        _appliedBodyFont = bodyFont;

        _labelStyle = new GUIStyle(GUI.skin.label)
        {
            font = bodyFont,
            fontSize = UiTheme.BodySize(13),
            wordWrap = false,
            normal = { textColor = UiTheme.Ink },
        };

        _boldLabelStyle = new GUIStyle(GUI.skin.label)
        {
            font = displayFont,
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            wordWrap = false,
            normal = { textColor = UiTheme.HkColor },
        };
    }

    private void OnGUI()
    {
        if (!HkCheckMap.IsWorldMapOpen) return;
        if (ApOverlay.IsPanelOpen) return;

        Camera? hudCam = GameCameras.instance?.hudCamera;
        if (hudCam == null || !hudCam.isActiveAndEnabled) return;

        EnsureStyles();
        DrawFilterBar();

        // The rest only draws: skip the pin search and the logic text on layout and input events.
        if (Event.current.type != EventType.Repaint) return;

        if (_showCompass)
        {
            GameManager? game = GameManager.instance;
            string scene = game?.sceneName ?? string.Empty;
            bool hasRoom = HkCheckMap.TryGetMapRoom(scene, out Transform room);
            if (hasRoom && Time.unscaledTime >= _nextCompassUpdate)
            {
                _compass = HkCheckMap.FindCompassTarget(room.position, out HkCheckEntry? target);
                string? exit = target != null && game != null
                    ? HkCheckMap.LastLogicState?.FirstRouteExit(scene, game.entryGateName, target.RawLocationName, target.Scene)
                    : null;
                _nextCompassExit = exit == null ? null : $"Next exit · {exit}";
                _nextCompassUpdate = Time.unscaledTime + 0.25f;
            }
            _compass.Draw(hasRoom, hasRoom ? _nextCompassExit : null);
        }

        Vector2 pointer = Pointer;

        if (!_usingMousePointer)
        {
            UiTheme.DrawDiamondCrosshair(pointer);
        }

        HkMapPinRecord? hovered = HkCheckMap.FindHoveredPin(hudCam, pointer, 26f);
        if (_selected != null && (_selected.PinObject == null || !_selected.PinObject.activeInHierarchy))
            _selected = null;
        if (PlayerOptions.Pressed(Shortcut.MapPinDetails) && _pinSelectionFrame != Time.frameCount)
        {
            _pinSelectionFrame = Time.frameCount;
            _selected = ReferenceEquals(_selected, hovered) ? null : hovered;
            _selectedPointer = pointer;
        }
        HkMapPinRecord? focused = _selected ?? hovered;
        HkCheckMap.SetHoveredPin(focused);
        if (focused is { Checks.Count: > 0 })
            DrawTooltip(focused, _selected != null ? _selectedPointer : pointer);
    }

    private void DrawFilterBar()
    {
        const float barHeight = 38f;
        float y = Screen.height - barHeight - 14f;
        float x = 14f;

        string summary = HkCheckMap.ShowLogic
            ? $"Checks: {HkCheckMap.TotalReachable} reachable / {HkCheckMap.TotalUnchecked} left"
            : $"Checks: {HkCheckMap.TotalUnchecked} left";

        GUILayout.BeginArea(new Rect(x, y, Math.Min(Screen.width - 28f, 840f), barHeight));
        GUILayout.BeginHorizontal(UiTheme.CardStyle);

        GUILayout.Label(summary, _boldLabelStyle, GUILayout.ExpandWidth(false));
        GUILayout.Space(8f);

        string logicLabel = $"[{PlayerOptions.GetLabel(Shortcut.MapLogic)}] Logic: {(HkCheckMap.ShowLogic ? "ON" : "OFF")}";
        if (UiTheme.TabButton(logicLabel, HkCheckMap.ShowLogic, GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
        {
            HkCheckMap.ShowLogic = !HkCheckMap.ShowLogic;
        }

        if (UiTheme.Button($"[F11] Filter: {HkCheckMap.CheckFilter}", GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
        {
            CycleCheckFilter();
        }

        if (UiTheme.Button($"[Shift+F11] Map: {HkCheckMap.VisibilityMode}", GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
        {
            CycleVisibilityMode();
        }

        string iconsLabel = HkCheckMap.UseCategoryIcons ? "[F12] Icons: Category" : "[F12] Icons: Simple";
        if (UiTheme.Button(iconsLabel, GUILayout.ExpandWidth(false), GUILayout.Height(24f)))
        {
            HkCheckMap.UseCategoryIcons = !HkCheckMap.UseCategoryIcons;
        }

        GUILayout.EndHorizontal();
        GUILayout.EndArea();
    }

    private void DrawTooltip(HkMapPinRecord pin, Vector2 screenPointer)
    {
        var lines = new List<TooltipLine>();
        bool showLogic = HkCheckMap.ShowLogic;
        HkLogicState? logic = HkCheckMap.LastLogicState;

        lines.Add(new TooltipLine($"{pin.Title} ({pin.Checks.Count})", new Color(0.75f, 0.88f, 1.0f, 1f), bold: true));

        int shown = 0;
        foreach (HkCheckEntry check in pin.Checks)
        {
            if (shown >= MaxChecksInTooltip)
            {
                int remaining = pin.Checks.Count - shown;
                lines.Add(new TooltipLine($"... and {remaining} more", new Color(0.72f, 0.72f, 0.78f, 1f)));
                break;
            }
            shown++;

            string nameText = string.IsNullOrEmpty(check.CostSummary)
                ? check.DisplayName
                : $"{check.DisplayName} [{check.CostSummary}]";

            Color nameColor = check.IsChecked
                ? new Color(0.55f, 0.88f, 0.62f, 1f)
                : (showLogic && check.Reachability == HkReachability.Unreachable
                    ? new Color(0.62f, 0.62f, 0.68f, 1f)
                    : Color.white);

            lines.Add(new TooltipLine(nameText, nameColor));

            if (check.IsChecked)
            {
                lines.Add(new TooltipLine("  Checked", new Color(0.55f, 0.88f, 0.62f, 1f)));
            }
            else if (showLogic)
            {
                switch (check.Reachability)
                {
                    case HkReachability.Reachable:
                        lines.Add(new TooltipLine("  Reachable", new Color(0.42f, 0.94f, 0.68f, 1f)));
                        break;
                    case HkReachability.Unreachable:
                        lines.Add(new TooltipLine("  Blocked", new Color(0.96f, 0.45f, 0.42f, 1f)));
                        if (logic != null)
                        {
                            foreach (string reason in logic.ExplainBlocked(check.RawLocationName))
                            {
                                string clipped = reason.Length > 72 ? reason.Substring(0, 72) + "..." : reason;
                                lines.Add(new TooltipLine($"    {clipped}", new Color(0.95f, 0.78f, 0.48f, 1f)));
                            }
                        }
                        break;
                    default:
                        lines.Add(new TooltipLine("  Logic unknown", new Color(0.72f, 0.72f, 0.78f, 1f)));
                        break;
                }
            }

            if (!string.IsNullOrEmpty(check.HintText))
            {
                lines.Add(new TooltipLine($"  {check.HintText}", new Color(1.0f, 0.88f, 0.45f, 1f)));
            }
        }

        float maxWidth = 0f;
        for (int i = 0; i < lines.Count; i++)
        {
            GUIStyle st = lines[i].Bold ? _boldLabelStyle! : _labelStyle!;
            float w = st.CalcSize(new GUIContent(lines[i].Text)).x;
            if (w > maxWidth) maxWidth = w;
        }

        const float lineHeight = 20f;
        float boxW = maxWidth + 26f;
        float boxH = lines.Count * lineHeight + 18f;

        float guiX = screenPointer.x + 18f;
        float guiY = (Screen.height - screenPointer.y) + 18f;
        if (guiX + boxW > Screen.width - 8f) guiX = screenPointer.x - boxW - 18f;
        if (guiY + boxH > Screen.height - 60f) guiY = Screen.height - 60f - boxH;
        guiX = Mathf.Clamp(guiX, 8f, Math.Max(8f, Screen.width - boxW - 8f));
        guiY = Mathf.Clamp(guiY, 8f, Math.Max(8f, Screen.height - boxH - 8f));

        var rect = new Rect(guiX, guiY, boxW, boxH);
        GUI.Box(rect, GUIContent.none, UiTheme.CardStyle);

        for (int i = 0; i < lines.Count; i++)
        {
            GUIStyle st = lines[i].Bold ? _boldLabelStyle! : _labelStyle!;
            Color prev = st.normal.textColor;
            st.normal.textColor = lines[i].Color;
            GUI.Label(new Rect(rect.x + 12f, rect.y + 9f + i * lineHeight, maxWidth + 4f, lineHeight), lines[i].Text, st);
            st.normal.textColor = prev;
        }
    }
}
