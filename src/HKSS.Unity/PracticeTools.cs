using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.InputSystem;

namespace HKSS.Unity;

/// <summary>Optional local practice aids. Checkpoints never rewind Archipelago or the game's save files.</summary>
internal sealed class PracticeTools : MonoBehaviour
{
    internal static PracticeTools? Instance { get; private set; }
    private int _checkpointRoom = -1;
    private Vector2 _checkpoint;
    private int _checkpointMasks;
    private int _checkpointEnergy;
    private PracticeRoomSnapshot? _roomState;
    private bool _damageImmunity;
    private bool _recordedUse;

    private Rigidbody2D? _noClipBody;
    private int _noClipRoom;
    private Vector2 _noClipOrigin;

    private static bool Allowed => ApManager.Instance?.Client.PracticeToolsEnabled == true;
    private static int Room => UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;

    private void Awake() => Instance = this;

    internal static void Install(Harmony harmony)
    {
        var damage = AccessTools.Method(typeof(HeroController), nameof(HeroController.TakeDamage));
        if (damage != null)
            harmony.Patch(damage, prefix: new HarmonyMethod(typeof(PracticeTools), nameof(AllowHeroDamage)));
    }

    private static bool AllowHeroDamage(HeroController __instance) =>
        !Allowed || Instance?._damageImmunity != true || __instance != HeroController.SilentInstance;

    private static HeroController? ControlledHero()
    {
        GameManager? game = GameManager.UnsafeInstance;
        HeroController? hero = HeroController.SilentInstance;
        return AutoLoad.IsReady && game != null && hero != null && game.IsGameplayScene()
            && !game.IsInSceneTransition && !game.IsGamePaused() && hero.CanInput()
            && PlayerData.instance?.atBench == false ? hero : null;
    }

    internal void DrawPanel(Action showBenchwarp)
    {
        if (!Allowed)
        {
            GUILayout.Label("Practice is disabled for this seed.", UiTheme.DimStyle);
            return;
        }

        UiTheme.SectionHeader("Practice");
        bool guiEnabled = GUI.enabled;
        HeroController? hero = ControlledHero();
        Rigidbody2D? body = hero?.GetComponent<Rigidbody2D>();
        PlayerData? player = PlayerData.instance;
        bool canMove = player != null && body != null && (_noClipBody != null || body.simulated);
        GUI.enabled = guiEnabled && canMove && _noClipBody == null;
        if (UiTheme.PrimaryButton("Set room checkpoint", GUILayout.Height(27f)) && _noClipBody == null && body != null && player != null && RecordUse())
        {
            _checkpointRoom = Room;
            _checkpoint = body.position;
            _checkpointMasks = player.health;
            _roomState?.ClearCopies();
            _roomState = new PracticeRoomSnapshot(_checkpointRoom);
#if HOLLOW_KNIGHT
            _checkpointEnergy = player.MPCharge;
#elif SILKSONG
            _checkpointEnergy = player.silk;
#endif
        }
        GUI.enabled = guiEnabled && canMove && _checkpointRoom == Room;
        if (UiTheme.Button("Restore room checkpoint", GUILayout.Height(27f)) && body != null && player != null && hero != null && RecordUse())
        {
            StopNoClip();
            _roomState?.Restore(Room);
            body.position = _checkpoint;
            body.linearVelocity = Vector2.zero;
            int masks = Mathf.Clamp(_checkpointMasks, 1, Mathf.Max(1, player.CurrentMaxHealth));
            if (masks != player.health)
                hero.AddHealth(masks - player.health);
#if HOLLOW_KNIGHT
            if (!HKSS.HollowKnight.HkLinksManager.SoulLinkEnabled)
                hero.SetMPCharge(Mathf.Clamp(_checkpointEnergy, 0, player.maxMP));
#elif SILKSONG
            if (SilksongRandomizer.SaveState.Instance?.silkLink == false)
            {
                player.silk = Mathf.Clamp(_checkpointEnergy, 0, player.CurrentSilkMax);
                SilkSpool.Instance?.RefreshSilk();
            }
#endif
            ApOverlay.ClosePanel();
        }
        GUI.enabled = guiEnabled && (canMove || _noClipBody != null);
        if (UiTheme.TabButton(_noClipBody != null ? "End no-clip" : "Start no-clip", _noClipBody != null, GUILayout.Height(27f)))
        {
            if (_noClipBody != null) StopNoClip();
            else if (body != null && body.simulated && RecordUse())
            {
                _noClipBody = body;
                _noClipRoom = Room;
                _noClipOrigin = body.position;
                body.simulated = false;
                ApOverlay.ClosePanel();
            }
        }
        GUI.enabled = guiEnabled;
        GUILayout.Space(4f);
        GUILayout.Label("Checkpoints restore your position, regular masks, unlinked Soul or Silk, and supported room objects.", UiTheme.SmallStyle);
        GUILayout.Label("No-clip uses the arrow keys or left stick. Ending it returns you to where you started.", UiTheme.SmallStyle);
        GUILayout.Space(4f);
        bool immunity = UiTheme.Toggle(_damageImmunity, "Ignore incoming damage");
        if (immunity != _damageImmunity && (!immunity || RecordUse()))
            _damageImmunity = immunity;
        GUILayout.Space(4f);
        if (UiTheme.Button("Teleport to a discovered bench", GUILayout.Height(27f)))
        {
            StopNoClip();
            showBenchwarp();
        }
    }

    private bool RecordUse()
    {
        if (_recordedUse)
            return true;
        try
        {
            HkssPlugin.State.UpdateStats(state => state.PracticeToolsUsed = true);
            return _recordedUse = true;
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"Could not record practice use: {ex.Message}");
            ApManager.Instance?.PushToast("Could not save practice status.", ToastKind.Error);
            return false;
        }
    }

    private void Update()
    {
        if (!Allowed)
        {
            _damageImmunity = false;
            ClearCheckpoint();
            StopNoClip();
            return;
        }

        if (_checkpointRoom != -1 && _checkpointRoom != Room) ClearCheckpoint();

        if (_noClipBody == null)
            return;
        if (_noClipRoom != Room || GameManager.UnsafeInstance?.IsInSceneTransition != false)
        {
            StopNoClip();
            return;
        }
        if (ApOverlay.IsPanelOpen || GameManager.UnsafeInstance.IsGamePaused())
            return;

        Vector2 direction = Gamepad.current?.leftStick.ReadValue() ?? Vector2.zero;
        if (Keyboard.current is Keyboard keys)
        {
            direction.x += (keys.rightArrowKey.isPressed ? 1f : 0f) - (keys.leftArrowKey.isPressed ? 1f : 0f);
            direction.y += (keys.upArrowKey.isPressed ? 1f : 0f) - (keys.downArrowKey.isPressed ? 1f : 0f);
        }
        Vector2 movement = Vector2.ClampMagnitude(direction, 1f) * (12f * Time.deltaTime);
        _noClipBody.position = _noClipOrigin + Vector2.ClampMagnitude(
            _noClipBody.position + movement - _noClipOrigin, 40f);
    }

    private void StopNoClip()
    {
        if (_noClipBody == null)
            return;
        if (_noClipRoom == Room && GameManager.UnsafeInstance?.IsInSceneTransition == false)
            _noClipBody.position = _noClipOrigin;
        _noClipBody.linearVelocity = Vector2.zero;
        _noClipBody.simulated = true;
        _noClipBody = null;
    }

    private void OnDestroy()
    {
        StopNoClip();
        ClearCheckpoint();
        if (Instance == this)
            Instance = null;
    }

    private void ClearCheckpoint()
    {
        _checkpointRoom = -1;
        _roomState?.ClearCopies();
        _roomState = null;
    }
}
