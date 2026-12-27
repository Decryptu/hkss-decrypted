using System;
using Archipelago.MultiClient.Net.Enums;
using HKSS.Core;
using UnityEngine;

namespace HKSS.Unity;

/// <summary>
/// Shared Archipelago panel (<c>F6</c>), chat (<c>F5</c>), and toast feed compiled into both games.
/// </summary>
internal sealed partial class ApOverlay : MonoBehaviour
{
    private enum OverlayTab
    {
        Connection,
        Benchwarp,
        LinksAndQol,
        Practice,
        Skins,
        RunStats,
        Inventory,
        Hints,
        Chat,
    }

    internal static bool IsPanelOpen { get; private set; }
    internal static bool IsChatTabOpen => _instance is { _panelOpen: true, _activeTab: OverlayTab.Chat };
    private static ApOverlay? _instance;
    private static bool _showRunStatsRequested;

    /// <summary>Closes the Archipelago panel if it is currently open.</summary>
    internal static void ClosePanel() => _instance?.SetPanelOpen(false);

    /// <summary>Opens the panel on the Run Stats tab (used when the combo goal is completed).</summary>
    internal static void ShowRunStats() => _showRunStatsRequested = true;

#if DEBUG
    private static bool _showSkinsRequested;

    /// <summary>Development only: opens the panel on the Skins tab.</summary>
    internal static void ShowSkins() => _showSkinsRequested = true;
#endif

    private bool _panelOpen;
    private OverlayTab _activeTab = OverlayTab.Connection;
    private OverlayTab _requestedTab = OverlayTab.Connection;
    private string _addressInput = $"{ApSettings.DefaultHost}:{ApSettings.DefaultPort}";
    private string _slotInput = string.Empty;
    private string _passwordInput = string.Empty;
    private bool _autoConnectInput = true;
    private bool _inputsInitialized;
    private Vector2 _qolScroll;
    private string _hotkeyFeedback = string.Empty;
    private int _selectedGiftRecipientIdx;

    private string _cachedBadgeText = string.Empty;
    private bool _cachedBadgeDefeated;
    private ApConnectionState _cachedBadgeState = (ApConnectionState)(-1);
    private string _cachedBadgeSlot = string.Empty;
    private string _cachedBadgeKey = string.Empty;

    private void Awake() => _instance = this;

    private void Update()
    {
        if (DoubleSteelSoul.IsOverlayVisible)
        {
            if (_panelOpen) SetPanelOpen(false);
            return;
        }

        string captureError = PlayerOptions.CaptureKey();
        if (captureError.Length > 0) _hotkeyFeedback = captureError;
        if (PlayerOptions.Capturing == null) _hotkeyFeedback = string.Empty;

        if (PlayerOptions.Pressed(Shortcut.ApPanel))
        {
            SetPanelOpen(!_panelOpen);
        }
        else if (PlayerOptions.Pressed(Shortcut.ApChat))
        {
            if (_panelOpen && _activeTab == OverlayTab.Chat)
            {
                SetPanelOpen(false);
            }
            else
            {
                _requestedTab = OverlayTab.Chat;
                _focusChatInput = true;
                SetPanelOpen(true);
            }
        }
        else if (_panelOpen && PlayerOptions.Capturing == null && !PlayerOptions.CapturedThisFrame
            && UnityEngine.InputSystem.Keyboard.current is { } kb && kb.escapeKey.wasPressedThisFrame)
        {
            SetPanelOpen(false);
        }

        if (_showRunStatsRequested)
        {
            _showRunStatsRequested = false;
            _requestedTab = OverlayTab.RunStats;
            SetPanelOpen(true);
        }

#if DEBUG
        if (_showSkinsRequested)
        {
            _showSkinsRequested = false;
            _requestedTab = OverlayTab.Skins;
            SetPanelOpen(true);
        }
#endif

        if (_panelOpen)
        {
            if (_activeTab != _requestedTab)
            {
                PlayerOptions.Capturing = null;
                _nextProgressRefresh = 0;
            }
            _activeTab = _requestedTab;
            UpdateProgress();
        }
    }

    private void SetPanelOpen(bool open)
    {
        if (_panelOpen == open) return;
        _panelOpen = open;
        if (!open) PlayerOptions.Capturing = null;
        IsPanelOpen = open;
        OverlayCursor.SetOpen(OverlayCursor.Panel.Archipelago, open);
        if (open) SyncInputsFromSettings();
    }

    private void SyncInputsFromSettings()
    {
        ApManager? ap = ApManager.Instance;
        if (ap == null) return;
        _addressInput = ap.Settings.FormatAddress();
        _slotInput = ap.Settings.Slot;
        _passwordInput = ap.Settings.Password;
        _autoConnectInput = ap.Settings.AutoConnect;
        _inputsInitialized = true;
    }

    private void OnDestroy()
    {
        SetPanelOpen(false);
        if (_instance == this) _instance = null;
        DestroyRunStatsTextures();
    }

#if DEBUG
    /// <summary>Development only: hides the overlay, for clean recordings.</summary>
    internal static bool DevHidden { get; set; }
#endif

    private void OnGUI()
    {
        if (DoubleSteelSoul.IsOverlayVisible) return;
#if DEBUG
        if (DevHidden) return;
#endif
        ApManager? ap = ApManager.Instance;
        if (ap == null) return;

        using var _ = UiTheme.UseNativeSkin();
        DrawStatusBadge(ap);
        DrawToasts(ap);
        if (_panelOpen)
        {
            if (!_inputsInitialized) SyncInputsFromSettings();
            DrawMainPanel(ap);
        }
    }

    private void DrawStatusBadge(ApManager ap)
    {
        bool defeated = DoubleSteelSoul.IsDefeated;
        ApConnectionState state = ap.Client.State;
        string slot = ap.Client.ConnectedSlot;
        string keyLabel = PlayerOptions.GetLabel(Shortcut.ApPanel);
        if (_cachedBadgeText.Length == 0
            || _cachedBadgeDefeated != defeated
            || _cachedBadgeState != state
            || !string.Equals(_cachedBadgeSlot, slot, StringComparison.Ordinal)
            || !string.Equals(_cachedBadgeKey, keyLabel, StringComparison.Ordinal))
        {
            _cachedBadgeDefeated = defeated;
            _cachedBadgeState = state;
            _cachedBadgeSlot = slot;
            _cachedBadgeKey = keyLabel;
            _cachedBadgeText = defeated
                ? $"STEEL SOUL DEFEATED  [{keyLabel}]"
                : state switch
                {
                    ApConnectionState.Connected => $"{slot}  [{keyLabel}]",
                    ApConnectionState.Connecting => $"Connecting...  [{keyLabel}]",
                    ApConnectionState.Failed => $"Connection Error  [{keyLabel}]",
                    _ => $"Offline  [{keyLabel}]",
                };
        }

        Color dotColor = defeated
            ? UiTheme.DangerColor
            : state switch
            {
                ApConnectionState.Connected => UiTheme.SuccessColor,
                ApConnectionState.Connecting => UiTheme.GoldColor,
                ApConnectionState.Failed => UiTheme.DangerColor,
                _ => UiTheme.DimInk,
            };

        var content = new GUIContent(_cachedBadgeText);
        float textW = UiTheme.BadgeStyle.CalcSize(content).x;
        float w = Mathf.Clamp(textW + 26f, 165f, 340f);
        float h = 28f;
        var rect = new Rect(Screen.width - w - 14f, 14f, w, h);

        Color prev = GUI.contentColor;
        GUI.contentColor = defeated ? UiTheme.DangerColor : UiTheme.Ink;
        if (GUI.Button(rect, content, UiTheme.BadgeStyle))
        {
            SetPanelOpen(!_panelOpen);
        }
        GUI.contentColor = prev;

        if (Event.current.type == EventType.Repaint)
        {
            UiTheme.DrawStatusDiamond(new Rect(rect.x + 10f, rect.y + (h - 9f) * 0.5f, 9f, 9f), dotColor);
        }
    }

    private void DrawToasts(ApManager ap)
    {
        var toasts = ap.Toasts;
        if (toasts.Count == 0) return;

        float width = 410f;
        float y = Screen.height - 24f;
        float now = Time.unscaledTime;

        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            ToastEntry toast = toasts[i];
            float age = now - toast.CreatedAt;
            float alpha = age > ApManager.ToastDurationSeconds - 1f
                ? Mathf.Clamp01(ApManager.ToastDurationSeconds - age)
                : 1f;

            var content = new GUIContent(toast.Text);
            float height = Mathf.Max(32f, UiTheme.ToastStyle.CalcHeight(content, width));
            y -= height + 6f;

            var rect = new Rect(18f, y, width, height);
            Color accent = ToastColor(toast);

            Color prevColor = GUI.color;
            Color prevContent = GUI.contentColor;
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.contentColor = accent;
            GUI.Box(rect, content, UiTheme.ToastStyle);

            if (Event.current.type == EventType.Repaint)
            {
                GUI.color = new Color(accent.r, accent.g, accent.b, 0.9f * alpha);
                GUI.DrawTexture(new Rect(rect.x + 2f, rect.y + 4f, 3f, rect.height - 8f), UiTheme.WhiteTex);
            }

            GUI.contentColor = prevContent;
            GUI.color = prevColor;
        }
    }

    private void DrawMainPanel(ApManager ap)
    {
        float w = 420f;
        float h = Mathf.Min(540f, Screen.height - 68f);
        var rect = new Rect(Screen.width - w - 14f, 48f, w, h);

        GUILayout.BeginArea(rect, UiTheme.PanelStyle);

        GUILayout.Label("HOLLOW KNIGHT × SILKSONG", UiTheme.TitleStyle);
        GUILayout.Label(ItemRouter.WorldName(HkssPlugin.ThisGame).ToUpperInvariant(), UiTheme.SubtitleStyle);
        UiTheme.DrawRule(10f, withDiamond: true, tint: new Color(AccentColor().r, AccentColor().g, AccentColor().b, 0.65f));
        GUILayout.Space(4f);

        // Four tabs to a row, so every tab stays inside the panel.
        for (int i = 0; i < Tabs.Length; i += TabsPerRow)
        {
            GUILayout.BeginHorizontal();
            for (int j = i; j < Math.Min(i + TabsPerRow, Tabs.Length); j++)
            {
                if (Tabs[j].Tab == OverlayTab.Practice && !ap.Client.PracticeToolsEnabled) continue;
                string label = Tabs[j].Tab == OverlayTab.Chat && ap.UnreadChatCount > 0
                    ? $"Chat ({ap.UnreadChatCount})"
                    : Tabs[j].Label;
                if (UiTheme.TabButton(label, _activeTab == Tabs[j].Tab, GUILayout.Height(25f)))
                {
                    _requestedTab = Tabs[j].Tab;
                    if (Tabs[j].Tab == OverlayTab.Chat) _focusChatInput = true;
                }
            }
            GUILayout.EndHorizontal();
        }

        GUILayout.Space(4f);
        UiTheme.DrawRule(5f, withDiamond: false);
        GUILayout.Space(4f);

        switch (_activeTab)
        {
            case OverlayTab.Connection:
                DrawConnectionTab(ap);
                break;
            case OverlayTab.Benchwarp:
                Benchwarp.Instance?.DrawBenchwarpContents(showHeader: false);
                break;
            case OverlayTab.Practice:
                PracticeTools.Instance?.DrawPanel(() => _requestedTab = OverlayTab.Benchwarp);
                break;
            case OverlayTab.LinksAndQol:
                DrawLinksAndQolTab();
                break;
            case OverlayTab.Skins:
                Skins.Instance?.DrawTab();
                break;
            case OverlayTab.RunStats:
                DrawRunStatsTab();
                break;
            case OverlayTab.Inventory:
                DrawInventoryTab(ap.Client);
                break;
            case OverlayTab.Hints:
                DrawHintsTab(ap.Client);
                break;
            case OverlayTab.Chat:
                DrawChatTab(ap);
                break;
        }

        GUILayout.EndArea();
    }

    private const int TabsPerRow = 4;

    private static readonly (string Label, OverlayTab Tab)[] Tabs =
    {
        ("Connection", OverlayTab.Connection),
        ("Benchwarp", OverlayTab.Benchwarp),
        ("Links & QoL", OverlayTab.LinksAndQol),
        ("Skins", OverlayTab.Skins),
        ("Stats", OverlayTab.RunStats),
        ("Inventory", OverlayTab.Inventory),
        ("Hints", OverlayTab.Hints),
        ("Chat", OverlayTab.Chat),
        ("Practice", OverlayTab.Practice),
    };

    private void DrawConnectionTab(ApManager ap)
    {
        GUILayout.Label("Server (host:port or archipelago:// link)", UiTheme.DimStyle);
        string nextAddr = UiTheme.TextField(_addressInput ?? string.Empty);
        if (nextAddr != _addressInput)
        {
            _addressInput = nextAddr;
            if (nextAddr.TrimStart().StartsWith("archipelago://", StringComparison.OrdinalIgnoreCase) &&
                ApSettings.TryParseConnectionInput(nextAddr, out string parsedHost, out int parsedPort, out string? parsedSlot, out string? parsedPassword))
            {
                _addressInput = $"{parsedHost}:{parsedPort}";
                if (!string.IsNullOrEmpty(parsedSlot)) _slotInput = parsedSlot;
                if (!string.IsNullOrEmpty(parsedPassword)) _passwordInput = parsedPassword;
            }
        }

        GUILayout.Label("Slot name", UiTheme.DimStyle);
        _slotInput = UiTheme.TextField(_slotInput ?? string.Empty);

        GUILayout.Label("Password (optional)", UiTheme.DimStyle);
        _passwordInput = UiTheme.PasswordField(_passwordInput ?? string.Empty, '*');

        _autoConnectInput = UiTheme.Toggle(_autoConnectInput, "Auto-connect on launch");
        GUILayout.Space(6f);

        GUILayout.BeginHorizontal();
        bool busy = ap.Client.State == ApConnectionState.Connecting;
        GUI.enabled = !busy;
        if (UiTheme.PrimaryButton(ap.Client.IsConnected ? "Reconnect" : "Connect", GUILayout.Height(28f)))
        {
            if (ApSettings.TryParseConnectionInput(_addressInput, out string host, out int port, out string? uriSlot, out string? uriPassword))
            {
                if (!string.IsNullOrEmpty(uriSlot)) _slotInput = uriSlot;
                if (!string.IsNullOrEmpty(uriPassword)) _passwordInput = uriPassword;
                _addressInput = $"{host}:{port}";
                ap.SaveAndConnect(new ApSettings
                {
                    Host = host,
                    Port = port,
                    Slot = (_slotInput ?? string.Empty).Trim(),
                    Password = _passwordInput ?? string.Empty,
                    AutoConnect = _autoConnectInput,
                });
            }
            else
            {
                ap.PushToast("Invalid server address (use host:port or archipelago://).", ToastKind.Error);
            }
        }
        GUI.enabled = ap.Client.IsConnected || busy;
        if (UiTheme.DangerButton("Disconnect", GUILayout.Height(28f)))
        {
            ap.Disconnect();
        }
        GUI.enabled = true;
        GUILayout.EndHorizontal();

        GUILayout.Space(6f);
        GUILayout.Label($"Status: {ap.Client.StatusDetail}", UiTheme.BodyStyle);
        if (DoubleSteelSoul.IsDefeated)
        {
            string where = string.IsNullOrWhiteSpace(DoubleSteelSoul.DefeatedScene)
                ? DoubleSteelSoul.DefeatedWorldName
                : $"{DoubleSteelSoul.DefeatedWorldName} ({DoubleSteelSoul.DefeatedScene})";
            GUILayout.Label($"Mode: Double Steel Soul — Defeated in {where}", UiTheme.SectionStyle);
        }
        else if (DoubleSteelSoul.IsEnabled)
        {
            GUILayout.Label("Mode: Double Steel Soul (Active)", UiTheme.SectionStyle);
        }

        CrossGameSeals seals = SealGuard.Current;
        if (seals.All.Count > 0)
        {
            GUILayout.Space(6f);
            UiTheme.SectionHeader("Sealed areas & encounters");
            foreach (CrossGameSeal seal in seals.All)
            {
                bool open = SealGuard.HasKeyForDisplay(seal.KeyId);
                string state = open ? "open" : seal.Requirement;
                GUILayout.Label($"◆  {seal.Area} ({ItemRouter.WorldName(seal.Game)}): {state}", open ? UiTheme.BodyStyle : UiTheme.DimStyle);
            }
        }

#if HOLLOW_KNIGHT
        if (HKSS.HollowKnight.HkAlphabet.Summary is string alphabetSummary)
            GUILayout.Label(alphabetSummary, UiTheme.BodyStyle);
#endif

        var logs = ap.RecentLogs;
        if (logs.Count > 0)
        {
            GUILayout.Space(6f);
            GUILayout.BeginVertical(UiTheme.InsetBoxStyle);
            int start = Math.Max(0, logs.Count - 5);
            for (int i = start; i < logs.Count; i++)
                GUILayout.Label("· " + logs[i], UiTheme.SmallStyle);
            GUILayout.EndVertical();
        }
    }

#if HOLLOW_KNIGHT
    private void DrawLinkToggle(string label, bool enabled, bool setBySeed, Action<bool> set)
    {
        if (setBySeed)
        {
            GUILayout.Label($"◆  {label}: {(enabled ? "on" : "off")} (set by the seed)", UiTheme.DimStyle);
            return;
        }

        bool next = UiTheme.Toggle(enabled, label);
        if (next != enabled)
            set(next);
    }
#endif

    private void DrawLinksAndQolTab()
    {
        _qolScroll = GUILayout.BeginScrollView(_qolScroll);

#if HOLLOW_KNIGHT
        UiTheme.SectionHeader("Archipelago Links & Gifting");
        DrawLinkToggle(
            "SoulLink (share base 99 Soul)",
            HKSS.HollowKnight.HkLinksManager.SoulLinkEnabled,
            HKSS.HollowKnight.HkLinksManager.SoulLinkSetBySeed,
            on => HKSS.HollowKnight.HkLinksManager.SoulLinkEnabled = on);
        DrawLinkToggle(
            "GeoLink (share Geo with team)",
            HKSS.HollowKnight.HkLinksManager.GeoLinkEnabled,
            HKSS.HollowKnight.HkLinksManager.GeoLinkSetBySeed,
            on => HKSS.HollowKnight.HkLinksManager.GeoLinkEnabled = on);
        DrawLinkToggle(
            "KnockbackLink (cross-game recoil)",
            HKSS.HollowKnight.HkLinksManager.KnockbackLinkEnabled,
            HKSS.HollowKnight.HkLinksManager.KnockbackLinkSetBySeed,
            on => HKSS.HollowKnight.HkLinksManager.KnockbackLinkEnabled = on);

        bool gifting = UiTheme.Toggle(HKSS.HollowKnight.HkGiftingModule.IsEnabled, "Gifting (open AP GiftBox)");
        if (gifting != HKSS.HollowKnight.HkGiftingModule.IsEnabled)
            HKSS.HollowKnight.HkGiftingModule.IsEnabled = gifting;

        HKSS.HollowKnight.HkGiftingModule? giftMod = HKSS.HollowKnight.HkGiftingModule.Instance;
        if (gifting && giftMod != null)
        {
            var recipients = giftMod.OpenRecipients;
            GUILayout.BeginHorizontal();
            if (UiTheme.Button("Refresh GiftBoxes", GUILayout.Height(24f)))
                giftMod.RefreshOpenRecipientsAsync();
            GUILayout.EndHorizontal();

            if (recipients.Count > 0)
            {
                if (_selectedGiftRecipientIdx >= recipients.Count) _selectedGiftRecipientIdx = 0;
                var target = recipients[_selectedGiftRecipientIdx];
                GUILayout.BeginHorizontal();
                GUILayout.Label($"To: {target.Name}", UiTheme.BodyStyle);
                if (recipients.Count > 1 && UiTheme.Button("Next", GUILayout.Width(58f)))
                    _selectedGiftRecipientIdx = (_selectedGiftRecipientIdx + 1) % recipients.Count;
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                if (UiTheme.Button("Gift 100 Geo", GUILayout.Height(25f)))
                    giftMod.TrySendGeoGift(target.Slot, 100);
                if (UiTheme.Button("Gift Rancid Egg", GUILayout.Height(25f)))
                    giftMod.TrySendRancidEggGift(target.Slot);
                GUILayout.EndHorizontal();
            }
            else
            {
                GUILayout.Label("No other open GiftBoxes found yet.", UiTheme.DimStyle);
            }
        }

        GUILayout.Space(8f);
        UiTheme.SectionHeader("Quality of Life");

        bool skipCutscenes = UiTheme.Toggle(HKSS.HollowKnight.HkQolPatches.SkipCutscenes, "Instant cutscene skip");
        if (skipCutscenes != HKSS.HollowKnight.HkQolPatches.SkipCutscenes)
            HKSS.HollowKnight.HkQolPatches.SkipCutscenes = skipCutscenes;

        bool skipBossIntros = UiTheme.Toggle(HKSS.HollowKnight.HkQolPatches.SkipBossIntros, "Skip boss roar locks");
        if (skipBossIntros != HKSS.HollowKnight.HkQolPatches.SkipBossIntros)
            HKSS.HollowKnight.HkQolPatches.SkipBossIntros = skipBossIntros;

        GUILayout.Space(4f);
        bool seedGeoMultiplier = HKSS.HollowKnight.HkQolPatches.SeedEnemyGeoMultiplier > 0f;
        GUILayout.Label(
            $"Enemy Geo Multiplier: {HKSS.HollowKnight.HkQolPatches.EnemyGeoMultiplier:0.#}x" + (seedGeoMultiplier ? " (set by the seed)" : ""),
            UiTheme.DimStyle);
        if (!seedGeoMultiplier)
        {
            GUILayout.BeginHorizontal();
            foreach (float mult in HKSS.HollowKnight.HkQolPatches.GeoMultiplierSteps)
            {
                bool selected = Mathf.Approximately(HKSS.HollowKnight.HkQolPatches.EnemyGeoMultiplier, mult);
                if (UiTheme.TabButton($"{mult:0.#}x", selected, GUILayout.Height(24f)))
                {
                    HKSS.HollowKnight.HkQolPatches.EnemyGeoMultiplier = mult;
                }
            }
            GUILayout.EndHorizontal();
        }
#elif SILKSONG
        UiTheme.SectionHeader("Quality of Life");
        GUILayout.Label("Silksong link & currency options are configured in your Archipelago YAML / save settings.", UiTheme.DimStyle);
#endif

        PlayerOptions.BulkRelicTurnIn.Value = UiTheme.Toggle(
            PlayerOptions.BulkRelicTurnIn.Value,
            "Bulk relic turn-in (Lemm, Jinn, Scrounge & Cardinius)");
        if (UiTheme.Button($"Endings & credits · {FastEndingsPolicy.Label(FastEndings.Mode)}", GUILayout.Height(26f)))
            FastEndings.SetModeAndSave(FastEndingsPolicy.Next(FastEndings.Mode));

        GUILayout.Space(8f);
        UiTheme.SectionHeader("Map & HUD");
        PlayerOptions.AutoQuill.Value = UiTheme.Toggle(PlayerOptions.AutoQuill.Value,
            "Auto-quill for visited rooms with an owned map");
        bool showRecent = UiTheme.Toggle(PlayerOptions.ShowRecentItems.Value,
            $"Show recent items feed [{PlayerOptions.GetLabel(Shortcut.RecentItems)}]");
        if (showRecent != PlayerOptions.ShowRecentItems.Value)
            PlayerOptions.ShowRecentItems.Value = showRecent;
        bool showLogic = UiTheme.Toggle(PlayerOptions.ShowMapLogic.Value,
            $"Show map logic [{PlayerOptions.GetLabel(Shortcut.MapLogic)}]");
        if (showLogic != PlayerOptions.ShowMapLogic.Value)
        {
            PlayerOptions.ShowMapLogic.Value = showLogic;
#if HOLLOW_KNIGHT
            HKSS.HollowKnight.HkCheckMap.MarkDirty();
            HKSS.HollowKnight.HkCheckMap.RefreshIfOpen();
#elif SILKSONG
            SilksongRandomizer.Patches.CheckMapMarkerManager.RequestCurrentMarkerStateRefresh();
#endif
        }
        var filter = PlayerOptions.MapFilter.Value;
        if (UiTheme.Button($"Check pins · {filter switch
        {
            CheckPinFilter.GameDefault => "Game setting",
            CheckPinFilter.Blocked => "Out of logic",
            _ => filter.ToString(),
        }}", GUILayout.Height(26f)))
        {
            PlayerOptions.MapFilter.Value = (CheckPinFilter)(((int)filter + 1) % 5);
#if HOLLOW_KNIGHT
            HKSS.HollowKnight.HkCheckMap.MarkDirty();
            HKSS.HollowKnight.HkCheckMap.RefreshIfOpen();
#elif SILKSONG
            SilksongRandomizer.RandomizerPlugin.Instance?.QueueMapMarkerSettingsRefresh();
#endif
        }

        var visibility = PlayerOptions.PinVisibility.Value;
        if (UiTheme.Button($"Areas with check pins · {visibility switch
        {
            CheckPinVisibility.GameDefault => "Game setting",
            CheckPinVisibility.OwnedMaps => "Owned maps",
            CheckPinVisibility.MappedRooms => "Mapped rooms",
            _ => visibility.ToString(),
        }}", GUILayout.Height(26f)))
        {
            PlayerOptions.PinVisibility.Value = (CheckPinVisibility)(((int)visibility + 1) % 5);
#if HOLLOW_KNIGHT
            HKSS.HollowKnight.HkCheckMap.MarkDirty();
            HKSS.HollowKnight.HkCheckMap.RefreshIfOpen();
#elif SILKSONG
            SilksongRandomizer.RandomizerPlugin.Instance?.QueueMapMarkerSettingsRefresh();
#endif
        }
        GUILayout.Label($"[{PlayerOptions.GetLabel(Shortcut.MapPinDetails)}] Select or close check details on the map.", UiTheme.SmallStyle);
        GUILayout.Label($"[{PlayerOptions.GetLabel(Shortcut.CheckCompass)}] Show the reachable check compass on the map.", UiTheme.SmallStyle);

        GUILayout.Space(8f);
        UiTheme.SectionHeader("Combat");
        PlayerOptions.DamageNumbers.Value = UiTheme.Toggle(PlayerOptions.DamageNumbers.Value,
            "Damage numbers on hits");
        PlayerOptions.EnemyHealthBars.Value = UiTheme.Toggle(PlayerOptions.EnemyHealthBars.Value,
            "Health bars over enemies you hit");
        PlayerOptions.BossHealthBar.Value = UiTheme.Toggle(PlayerOptions.BossHealthBar.Value,
            "Boss health bar");

        GUILayout.Space(8f);
        UiTheme.SectionHeader("Death & Recovery");
        var deathMode = PlayerOptions.DeathLink.Value;
        if (UiTheme.Button($"DeathLink shade / cocoon · {deathMode switch
        {
            DeathRecovery.RoomDefault => "Room setting",
            DeathRecovery.NoNewMarker => "Never create a new marker",
            DeathRecovery.PreserveExisting => "Preserve an existing marker",
            _ => "Vanilla",
        }}", GUILayout.Height(26f)))
            PlayerOptions.DeathLink.Value = (DeathRecovery)(((int)deathMode + 1) % 4);

        PlayerOptions.BenchRecovery.Value = UiTheme.Toggle(PlayerOptions.BenchRecovery.Value,
            "Allow bench recovery if player input is stuck");
        if (PlayerOptions.BenchRecovery.Value && UiTheme.PrimaryButton("Recover to last discovered bench", GUILayout.Height(26f)))
        {
            if (Benchwarp.Instance?.TryRecoverToBench() == true) SetPanelOpen(false);
        }

        GUILayout.Space(8f);
        UiTheme.SectionHeader("Hotkeys");
        foreach (Shortcut shortcut in PlayerOptions.Shortcuts)
        {
            bool capturing = PlayerOptions.Capturing == shortcut;
            string key = capturing ? "Press a key (Esc cancels)" : PlayerOptions.GetLabel(shortcut);
            if (UiTheme.TabButton($"{PlayerOptions.Name(shortcut)}  ·  {key}", capturing, GUILayout.Height(25f)))
            {
                PlayerOptions.Capturing = shortcut;
                _hotkeyFeedback = string.Empty;
            }
        }
        if (_hotkeyFeedback.Length > 0) GUILayout.Label(_hotkeyFeedback, UiTheme.SmallStyle);

        GUILayout.EndScrollView();
    }

    private static Color AccentColor() => UiTheme.AccentColor();

    private static Color ToastColor(ToastEntry toast)
    {
        if (toast.Kind is ToastKind.LocalItem or ToastKind.CrossGameItem or ToastKind.CheckSent or ToastKind.Hint)
        {
            if (toast.ItemFlags.HasFlag(ItemFlags.Advancement))
                return new Color(0.96f, 0.80f, 0.36f, 1f);
            if (toast.ItemFlags.HasFlag(ItemFlags.NeverExclude))
                return new Color(0.45f, 0.84f, 0.98f, 1f);
            if (toast.ItemFlags.HasFlag(ItemFlags.Trap))
                return new Color(1.0f, 0.42f, 0.42f, 1f);
        }

        return toast.Kind switch
        {
            ToastKind.LocalItem => UiTheme.AccentColor(),
            ToastKind.CrossGameItem => UiTheme.CrossGameAccentColor(),
            ToastKind.CheckSent => new Color(0.65f, 0.95f, 0.72f, 1f),
            ToastKind.Hint => new Color(0.96f, 0.84f, 0.46f, 1f),
            ToastKind.Chat => new Color(0.94f, 0.95f, 0.98f, 1f),
            ToastKind.Error => new Color(1.0f, 0.42f, 0.42f, 1f),
            _ => new Color(0.92f, 0.94f, 0.98f, 1f),
        };
    }
}
