using System;
using System.Collections.Generic;
using HKSS.Unity;
using UnityEngine;

namespace HKSS.HollowKnight;

/// <summary>
/// Safe, no-throw trap executor for Hollow Knight standalone traps.
/// Defers trap triggers until the Knight is in an active gameplay state
/// and never replays historical traps on reconnect.
/// </summary>
internal sealed class HkTrapManager : MonoBehaviour
{
    private const int GeoSpillAmount = 60;
    private const int SoulDrainAmount = 33;
    private const float DarknessDurationSeconds = 18f;

    private static HkTrapManager? _instance;
    private readonly Queue<string> _pending = new();
    private float _darknessUntil;
    private Texture2D? _darkTex;

    public static void Ensure()
    {
        if (_instance != null) return;
        var go = new GameObject("HKSS_HkTrapManager");
        DontDestroyOnLoad(go);
        _instance = go.AddComponent<HkTrapManager>();
    }

    public static bool IsHkTrapName(string itemName) =>
        itemName is "HK Geo Spill Trap" or "HK Soul Drain Trap" or "HK Darkness Trap" or "HK Knockback Trap";

    public static void EnqueueTrap(string itemName, string? senderName)
    {
        Ensure();
        if (_instance == null) return;
        _instance._pending.Enqueue(itemName);
        string from = string.IsNullOrEmpty(senderName) ? string.Empty : $" from {senderName}";
        ApManager.Instance?.PushToast($"{itemName}{from}", ToastKind.Error);
    }

    private void Update()
    {
        if (_pending.Count == 0) return;
        if (!IsHeroInGameplay(out HeroController? hero)) return;

        string trap = _pending.Dequeue();
        try
        {
            ExecuteTrap(trap, hero!);
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"[HK] Trap '{trap}' failed safely: {ex.Message}");
        }
    }

    private static bool IsHeroInGameplay(out HeroController? hero)
    {
        hero = HeroController.instance;
        GameManager? gm = GameManager.instance;
        if (hero == null || gm == null) return false;
        if (gm.IsGamePaused() || !gm.IsGameplayScene()) return false;
        if (hero.cState == null || hero.cState.dead || hero.cState.transitioning) return false;
        if (PlayerData.instance != null && PlayerData.instance.atBench) return false;
        return true;
    }

    private void ExecuteTrap(string trap, HeroController hero)
    {
        switch (trap)
        {
            case "HK Geo Spill Trap":
            {
                int current = PlayerData.instance != null ? PlayerData.instance.geo : 0;
                int amount = Math.Min(current, GeoSpillAmount);
                if (amount > 0) hero.TakeGeo(amount);
                break;
            }
            case "HK Soul Drain Trap":
            {
                int current = PlayerData.instance != null ? PlayerData.instance.MPCharge : 0;
                int amount = Math.Min(current, SoulDrainAmount);
                if (amount > 0) hero.TakeMP(amount);
                break;
            }
            case "HK Darkness Trap":
            {
                _darknessUntil = Math.Max(_darknessUntil, Time.unscaledTime) + DarknessDurationSeconds;
                break;
            }
            case "HK Knockback Trap":
            {
                if (hero.cState.facingRight) hero.RecoilLeft();
                else hero.RecoilRight();
                break;
            }
        }
    }

    private void OnGUI()
    {
        if (Time.unscaledTime >= _darknessUntil) return;
        GameManager? gm = GameManager.instance;
        if (gm == null || !gm.IsGameplayScene()) return;

        if (_darkTex == null)
        {
            _darkTex = new Texture2D(1, 1, TextureFormat.RGBA32, false);
            _darkTex.SetPixel(0, 0, new Color(0.02f, 0.02f, 0.04f, 0.78f));
            _darkTex.Apply();
        }
        GUI.depth = 500;
        GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), _darkTex);
    }
}
