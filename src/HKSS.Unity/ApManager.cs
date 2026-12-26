using System;
using System.Collections.Generic;
using Archipelago.MultiClient.Net.Enums;
using GlobalEnums;
using HKSS.Core;
using UnityEngine;

namespace HKSS.Unity;

internal enum ToastKind
{
    Info,
    LocalItem,
    CrossGameItem,
    CheckSent,
    Hint,
    Chat,
    Error,
}

internal sealed class ToastEntry
{
    public string Text { get; }
    public ToastKind Kind { get; }
    public ItemFlags ItemFlags { get; }
    public float CreatedAt { get; }

    public ToastEntry(string text, ToastKind kind, float createdAt, ItemFlags itemFlags = ItemFlags.None)
    {
        Text = text;
        Kind = kind;
        ItemFlags = itemFlags;
        CreatedAt = createdAt;
    }
}

internal readonly struct ChatLogLine
{
    public string Text { get; }
    public bool IsChatOrHint { get; }

    public ChatLogLine(string text, bool isChatOrHint)
    {
        Text = text;
        IsChatOrHint = isChatOrHint;
    }
}

/// <summary>
/// Owns the per-game Archipelago client, routes received items via <see cref="ItemRouter"/>,
/// persists processed indices and offline checks in <c>state.json</c>, and feeds toasts to
/// <see cref="ApOverlay"/>.
/// </summary>
internal sealed class ApManager : MonoBehaviour
{
    public const float ToastDurationSeconds = 6.5f;
    private const int MaxToasts = 6;
    private const int MaxLogLines = 12;
    private const int MaxChatLines = 150;
    private const int AutoConnectRetries = 2;

    internal static ApManager? Instance { get; private set; }
    internal static bool DeferAutoConnect { get; set; }
    internal static bool FullHostInstalled { get; set; }
    internal static bool DeferProcessedPersistence { get; set; }
    internal static event Action<ApClient>? OnConnected;
    internal static event Action? OnDisconnected;
    internal static event Action<string, ToastKind>? OnItemNotice;
    internal static Func<ApEvent, RoutedItem, bool>? LocalItemGrantHandler { get; set; }

    internal ApSettingsStore SettingsStore { get; private set; } = null!;
    internal ApSettings Settings { get; private set; } = null!;
    internal ApClient Client { get; private set; } = null!;

    internal IReadOnlyList<ToastEntry> Toasts => _toasts;
    internal IReadOnlyList<string> RecentLogs => _recentLogs;
    internal IReadOnlyList<ChatLogLine> ChatLogs => _chatLogs;
    internal int UnreadChatCount { get; private set; }
    internal void MarkChatRead() => UnreadChatCount = 0;
    internal bool IsAutoConnectPending =>
        Settings != null
        && !_manualDisconnect
        && Settings.AutoConnect
        && Settings.IsConfigured
        && (_autoConnectRetriesRemaining > 0 || !_autoConnectAttempted || Client.State == ApConnectionState.Connecting);

    private readonly Queue<ApEvent> _pendingItems = new();
    private readonly List<ToastEntry> _toasts = new();
    private readonly List<string> _recentLogs = new();
    private readonly List<ChatLogLine> _chatLogs = new();
    private bool _autoConnectAttempted;
    private int _autoConnectRetriesRemaining = AutoConnectRetries;
    private float _nextAutoConnectTime;
    private bool _manualDisconnect;
    private float _reconnectBackoffSeconds = 3f;
    private bool _reachedRoom;
    private bool _reconnectFailureShown;
    private int _inMemoryProcessed = -1;
    private int _persistedProcessed = -1;
    private float _nextPersistTime;
    private float _nextSocketCheck;
    private float _nextGrantRetryTime;
#if DEBUG
    private bool _devCheckFired;
#endif

    private void Awake()
    {
        Instance = this;
        SettingsStore = new ApSettingsStore(HkssPlugin.Run);
        Settings = SettingsStore.LoadWithEnvOverrides(Environment.GetEnvironmentVariable);
        Client = new ApClient(HkssPlugin.ThisGame);
    }

    private void Start()
    {
        // Defer auto-connect until GameManager is initialized so heavy boot asset loads
        // (especially in Silksong) do not starve the WebSocket handshake timeout.
        _nextAutoConnectTime = Time.unscaledTime;
    }

    private void OnDestroy()
    {
        Client?.Dispose();
        if (Instance == this) Instance = null;
    }

    internal void SaveAndConnect(ApSettings updated)
    {
        Settings = updated.Clone();
        SettingsStore.Save(Settings);
        _pendingItems.Clear();
        _nextGrantRetryTime = 0f;
        _manualDisconnect = false;
        _autoConnectAttempted = true;
        _autoConnectRetriesRemaining = AutoConnectRetries;
        _reconnectBackoffSeconds = 3f;
        _reachedRoom = false;
        _reconnectFailureShown = false;
        OnDisconnected?.Invoke();
        ConnectToRoom();
    }

    /// <summary>
    /// Logs in again after the process was paused for instant travel: the old socket may have
    /// timed out, and the server replays every item, so ones found meanwhile are applied.
    /// </summary>
    internal void ReconnectAfterPause()
    {
        if (_manualDisconnect || !Settings.IsConfigured) return;
        if (Client.State != ApConnectionState.Connected && Client.State != ApConnectionState.Connecting
            && !Settings.AutoConnect) return;
        _pendingItems.Clear();
        _nextGrantRetryTime = 0f;
        _reconnectBackoffSeconds = 3f;
        _autoConnectAttempted = true;
        OnDisconnected?.Invoke();
        ConnectToRoom();
    }

    internal void Disconnect()
    {
        _manualDisconnect = true;
        OnDisconnected?.Invoke();
        Client.Disconnect();
    }

    internal int ProcessedItems => _inMemoryProcessed;

    /// <summary>
    /// Reports a real check by its location name (with or without the <c>HK </c>/<c>SS </c> prefix).
    /// If not yet connected, queues it so it flushes as soon as the session connects.
    /// </summary>
    internal void ReportCheckByName(string locationName)
    {
        if (string.IsNullOrWhiteSpace(locationName)) return;

        long? combinedId = Client.ResolveLocationId(locationName);
        if (combinedId.HasValue)
        {
            ReportCheckById(combinedId.Value);
            return;
        }

        if (HkssPlugin.State.QueueCheckName(HkssPlugin.ThisGame, locationName))
        {
            HkssPlugin.Log.LogInfo($"Queued check '{locationName}' until Archipelago connects.");
            PushToast($"Queued check: {IdSpace.StripPrefix(locationName)}", ToastKind.CheckSent);
        }
    }

    internal void ReportCheckById(long combinedLocationId)
    {
        if (IdSpace.GameForId(combinedLocationId) != HkssPlugin.ThisGame)
        {
            HkssPlugin.Log.LogWarning($"Ignored check {combinedLocationId}: does not belong to {HkssPlugin.ThisGame}.");
            return;
        }

        bool isNew = HkssPlugin.State.RecordCheckedLocation(HkssPlugin.ThisGame, combinedLocationId);
        if (Client.IsConnected)
        {
            Client.CompleteLocation(combinedLocationId);
        }
        else if (isNew)
        {
            PushToast($"Saved offline check #{combinedLocationId}", ToastKind.CheckSent);
        }
    }

    internal void PushToast(string text, ToastKind kind = ToastKind.Info, ItemFlags itemFlags = ItemFlags.None)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _toasts.Add(new ToastEntry(text, kind, Time.unscaledTime, itemFlags));
        while (_toasts.Count > MaxToasts) _toasts.RemoveAt(0);
        AppendLog(text);
    }

    private void AppendLog(string text)
    {
        _recentLogs.Add(text);
        while (_recentLogs.Count > MaxLogLines) _recentLogs.RemoveAt(0);
    }

    private void AppendChatLog(string text, bool isChatOrHint)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        _chatLogs.Add(new ChatLogLine(text, isChatOrHint));
        while (_chatLogs.Count > MaxChatLines) _chatLogs.RemoveAt(0);
    }

    private void Update()
    {
        PruneExpiredToasts();
        TryAutoConnect();
        if (Time.unscaledTime >= _nextSocketCheck)
        {
            _nextSocketCheck = Time.unscaledTime + 1f;
            Client.DetectLostConnection();
        }

        while (Client.TryDequeueEvent(out ApEvent evt))
        {
            HandleEvent(evt);
        }

        if (_pendingItems.Count > 0 && IsSafeToGrantItem())
        {
            DrainPendingItems();
        }
        PersistProcessedItems();
#if DEBUG
        TryFireDevCheck();
#endif
    }

    private static GameManager? GetGameManagerQuietly()
    {
#if SILKSONG
        return GameManager.SilentInstance;
#else
        return GameManager.UnsafeInstance;
#endif
    }

    private void TryAutoConnect()
    {
        if (DeferAutoConnect || _manualDisconnect) return;
        if (_autoConnectAttempted || !Settings.AutoConnect || !Settings.IsConfigured) return;
        if (GetGameManagerQuietly() == null) return;
        if (Time.unscaledTime < _nextAutoConnectTime) return;
        if (Client.State == ApConnectionState.Connecting || Client.State == ApConnectionState.Connected) return;

        _autoConnectAttempted = true;
        HkssPlugin.Log.LogInfo($"Auto-connecting to Archipelago at {Settings.FormatAddress()} as {Settings.Slot}");
        ConnectToRoom();
    }

    private void ConnectToRoom() => Client.Connect(Settings, HkssPlugin.State.Load().SeedKey);

#if DEBUG
    private void TryFireDevCheck()
    {
        if (_devCheckFired || !Client.IsConnected || !IsSafeToGrantItem()) return;
        string? flag = Environment.GetEnvironmentVariable("HKSS_DEV_CHECK_ON_CONNECT");
        if (string.IsNullOrEmpty(flag)) return;

        _devCheckFired = true;
#if HOLLOW_KNIGHT
        HkssPlugin.Log.LogInfo("[DEV] Triggering HK Fury_of_the_Fallen via PlayerData.SetBool(gotCharm_6, true)");
        PlayerData.instance.SetBool("gotCharm_6", true);
#elif SILKSONG
        HkssPlugin.Log.LogInfo("[DEV] Triggering SS Mossberry: Bone Bottom check");
        ReportCheckByName("SS Mossberry: Bone Bottom");
#endif
    }
#endif

    private void HandleEvent(ApEvent evt)
    {
        switch (evt.Kind)
        {
            case ApEventKind.Connected:
                if (!HkssPlugin.State.TryBindSeed(Client.SeedKey))
                {
                    _pendingItems.Clear();
                    Disconnect();
                    PushToast("This run belongs to a different seed or slot. Check the room settings or use a fresh run.", ToastKind.Error);
                    break;
                }
                _manualDisconnect = false;
                _autoConnectRetriesRemaining = AutoConnectRetries;
                _reconnectBackoffSeconds = 3f;
                _reachedRoom = true;
                _reconnectFailureShown = false;
                HkssPlugin.Log.LogInfo(evt.Message);
                PushToast($"Connected as {Client.ConnectedSlot}", ToastKind.Info);
                CheckWorldVersion();
                SealGuard.SyncSlotData(Client.SlotData);
                DoubleSteelSoul.SyncFromSlotData(Client.DoubleSteelSoul);
                ChallengeTraps.SyncFromSlotData(Client.SlotData);
                BenchWarpPasses.Sync(Client);
                FlushQueuedChecks();
                Client.SyncGoalProgress(
                    HkssPlugin.State.IsGoalCompleted(GameId.HollowKnight),
                    HkssPlugin.State.IsGoalCompleted(GameId.Silksong));
                OnConnected?.Invoke(Client);
                break;

            case ApEventKind.Disconnected:
                HkssPlugin.Log.LogInfo(evt.Message);
                PushToast(evt.Message, ToastKind.Info);
                OnDisconnected?.Invoke();
                if (!_manualDisconnect && Settings.AutoConnect && Settings.IsConfigured)
                {
                    ScheduleReconnect();
                }
                break;

            case ApEventKind.ConnectionFailed:
                HkssPlugin.Log.LogWarning(evt.Message);
                // The room was reached before, so it may only be asleep or the network down: keep trying
                // for as long as that lasts, and say so once instead of on every attempt.
                if (_reachedRoom && !_manualDisconnect && Settings.AutoConnect)
                {
                    if (!_reconnectFailureShown)
                    {
                        _reconnectFailureShown = true;
                        PushToast($"Still trying to reconnect: {evt.Message}", ToastKind.Error);
                    }
                    ScheduleReconnect();
                    break;
                }
                PushToast(evt.Message, ToastKind.Error);
                if (!_manualDisconnect && Settings.AutoConnect && _autoConnectRetriesRemaining > 0)
                {
                    _autoConnectRetriesRemaining--;
                    _autoConnectAttempted = false;
                    _nextAutoConnectTime = Time.unscaledTime + 2.5f;
                }
                break;

            case ApEventKind.Error:
                HkssPlugin.Log.LogWarning(evt.Message);
                PushToast(evt.Message, ToastKind.Error);
                break;

            case ApEventKind.LocationSent:
                HkssPlugin.Log.LogInfo(evt.Message);
                break;

            case ApEventKind.ItemSentToOther:
                HkssPlugin.Log.LogInfo(evt.Message);
                PushToast(evt.Message, ToastKind.CheckSent, evt.ItemFlags);
                OnItemNotice?.Invoke(evt.Message, ToastKind.CheckSent);
                break;

            case ApEventKind.HintReceived:
                HkssPlugin.Log.LogInfo(evt.Message);
                AppendChatLog(evt.Message, isChatOrHint: true);
                PushToast(evt.Message, ToastKind.Hint, evt.ItemFlags);
                break;

            case ApEventKind.ChatReceived:
                HkssPlugin.Log.LogInfo(evt.Message);
                if (!ApOverlay.IsChatTabOpen)
                {
                    UnreadChatCount++;
                    PushToast(evt.Message, ToastKind.Chat);
                }
                break;

            case ApEventKind.GoalSent:
                HkssPlugin.Log.LogInfo(evt.Message);
                PushToast(evt.Message, ToastKind.LocalItem);
                RunStatsTracker.Flush();
                if (GoalTracker.IsComboGoalSatisfied(Client.GamesMode, Client.ComboGoal, Client.HkGoalCompleted, Client.SsGoalCompleted))
                    ApOverlay.ShowRunStats();
                break;

            case ApEventKind.GoalStateSynced:
                if (Client.HkGoalCompleted) HkssPlugin.State.MarkGoalCompleted(GameId.HollowKnight);
                if (Client.SsGoalCompleted) HkssPlugin.State.MarkGoalCompleted(GameId.Silksong);
                break;

            case ApEventKind.LogMessage:
                AppendLog(evt.Message);
                AppendChatLog(evt.Message, isChatOrHint: evt.Message.Contains("[Hint]:", StringComparison.OrdinalIgnoreCase)
                    || evt.Message.Contains(": ", StringComparison.Ordinal));
                break;

            case ApEventKind.ItemReceived:
                _pendingItems.Enqueue(evt);
                SealGuard.RememberReceivedKey(evt.ItemId);
                break;
        }
    }

    private void ScheduleReconnect()
    {
        _autoConnectAttempted = false;
        _nextAutoConnectTime = Time.unscaledTime + _reconnectBackoffSeconds;
        _reconnectBackoffSeconds = Mathf.Min(_reconnectBackoffSeconds * 2f, 30f);
    }

    // Earlier apworld versions whose seeds this release still plays unchanged.
    private static readonly string[] CompatibleWorldVersions = { "0.2.1", "0.2.2", "0.2.3", "0.2.4" };

    private void CheckWorldVersion()
    {
        string? worldVersion = Client.WorldVersion?.TrimStart('v', 'V');
        if (string.IsNullOrEmpty(worldVersion))
        {
            string msg = $"Room did not report an apworld version (0.1.2 or earlier); mod is v{HkssPlugin.PluginVersion}.";
            HkssPlugin.Log.LogWarning(msg);
            PushToast(msg, ToastKind.Error);
            return;
        }
        if (!string.Equals(worldVersion, HkssPlugin.PluginVersion, StringComparison.OrdinalIgnoreCase) &&
            Array.IndexOf(CompatibleWorldVersions, worldVersion) < 0)
        {
            string msg = $"Version mismatch: room uses apworld v{worldVersion}, mod is v{HkssPlugin.PluginVersion}.";
            HkssPlugin.Log.LogWarning(msg);
            PushToast(msg, ToastKind.Error);
            return;
        }
        HkssPlugin.Log.LogInfo($"Room apworld version matches mod: v{worldVersion}");
    }

    private void FlushQueuedChecks()
    {
        if (!Client.IsConnected) return;

        IReadOnlyList<long> saved = HkssPlugin.State.ResolveCheckedLocations(HkssPlugin.ThisGame, Client.ResolveLocationId);
        if (saved.Count > 0)
            Client.SyncCheckedLocations(saved);
    }

    private void DrainPendingItems()
    {
        if (Time.unscaledTime < _nextGrantRetryTime) return;

        int processed = _inMemoryProcessed >= 0
            ? _inMemoryProcessed
            : HkssPlugin.State.GetProcessedItems(HkssPlugin.ThisGame);
        _inMemoryProcessed = processed;
        bool grantedAny = false;

        while (_pendingItems.Count > 0)
        {
            ApEvent evt = _pendingItems.Peek();
            RoutedItem routed = ItemRouter.Route(
                HkssPlugin.ThisGame,
                evt.ItemIndex,
                processed,
                evt.ItemId,
                evt.ItemName,
                evt.SenderName,
                evt.IsLiveReceipt);

            switch (routed.Action)
            {
                case RouteAction.SkipAlreadyProcessed:
                    _pendingItems.Dequeue();
                    break;

                case RouteAction.ApplyLocally:
                    try
                    {
                        bool handled = ChallengeItems.TryGet(routed.CombinedItemId, out ChallengeEffect challenge)
                            ? ChallengeTraps.TryQueue(challenge)
                            : BenchWarpPasses.TryGrant(routed.CombinedItemId)
                                || (LocalItemGrantHandler != null && LocalItemGrantHandler(evt, routed));
                        if (!handled)
                        {
                            if (FullHostInstalled)
                            {
                                // Host is installed (e.g. ItemChanger/Silksong) but not ready to grant yet; retry shortly
                                // without falling back to ThinSlice or advancing the processed index.
                                _nextGrantRetryTime = Time.unscaledTime + 0.25f;
                                return;
                            }
                            ThinSlice.GrantItem(routed);
                        }
                        _pendingItems.Dequeue();
                        grantedAny = true;
                        processed = evt.ItemIndex + 1;
                        _inMemoryProcessed = processed;
                        HkssPlugin.Log.LogInfo($"[AP] Applied local item #{evt.ItemIndex}: {routed.RawName}");
                        PushToast(routed.Message, ToastKind.LocalItem, evt.ItemFlags);
                        OnItemNotice?.Invoke(routed.Message, ToastKind.LocalItem);
                    }
                    catch (Exception e)
                    {
                        HkssPlugin.Log.LogError($"[AP] Failed to grant {routed.RawName}: {e}");
                        PushToast($"Grant failed: {routed.DisplayName}", ToastKind.Error);
                        _nextGrantRetryTime = Time.unscaledTime + 1.0f;
                        return;
                    }
                    break;

                case RouteAction.CrossGameNotice:
                    _pendingItems.Dequeue();
                    processed = evt.ItemIndex + 1;
                    _inMemoryProcessed = processed;
                    HkssPlugin.Log.LogInfo($"[AP] Cross-game item #{evt.ItemIndex}: {routed.Message}");
                    PushToast(routed.Message, ToastKind.CrossGameItem, evt.ItemFlags);
                    OnItemNotice?.Invoke(routed.Message, ToastKind.CrossGameItem);
                    break;

                case RouteAction.SkipOtherGameBacklog:
                case RouteAction.IgnoreUnknown:
                    _pendingItems.Dequeue();
                    processed = evt.ItemIndex + 1;
                    _inMemoryProcessed = processed;
                    break;
            }
        }

        if (grantedAny)
        {
            HkssPlugin.Log.LogInfo($"[AP] Processed items for {HkssPlugin.ThisGame} now at {processed}.");
        }
    }

    /// <summary>Writes the processed index once per batch of items: a reconnect can replay hundreds.</summary>
    private void PersistProcessedItems()
    {
        if (DeferProcessedPersistence || _inMemoryProcessed <= _persistedProcessed) return;
        if (Time.unscaledTime < _nextPersistTime) return;
        try
        {
            HkssPlugin.State.SetProcessedItems(HkssPlugin.ThisGame, _inMemoryProcessed);
            _persistedProcessed = _inMemoryProcessed;
        }
        catch (Exception e)
        {
            HkssPlugin.Log.LogError($"[AP] Could not record received items, trying again: {e}");
            _nextPersistTime = Time.unscaledTime + 1f;
        }
    }

    private void PruneExpiredToasts()
    {
        float cutoff = Time.unscaledTime - ToastDurationSeconds;
        for (int i = _toasts.Count - 1; i >= 0; i--)
        {
            if (_toasts[i].CreatedAt < cutoff)
                _toasts.RemoveAt(i);
        }
    }

    private static bool IsSafeToGrantItem()
    {
        if (Travel.Instance?.IsTravelling == true) return false;
        GameManager? gm = GetGameManagerQuietly();
        if (gm == null || gm.IsInSceneTransition) return false;
#if HOLLOW_KNIGHT
        if (gm.gameState != GameState.PLAYING) return false;
#elif SILKSONG
        if (gm.GameState != GameState.PLAYING) return false;
#endif
        if (HeroController.SilentInstance == null || PlayerData.instance == null) return false;
        return true;
    }
}
