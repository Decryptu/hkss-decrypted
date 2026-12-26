using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using HKSS.Core;
using HarmonyLib;
using GlobalEnums;
using UnityEngine;

namespace HKSS.Unity;

/// <summary>Queues received challenges and runs the timed challenge clock for both games.</summary>
internal sealed class ChallengeTraps : MonoBehaviour
{
    private const float CombatChallengeSeconds = 20f;
    private static ChallengeTraps? _instance;
    private readonly Queue<ChallengeEffect> _pending = new();
    private float _weakenedUntil;
    private float _forwardOnlyUntil;
    private float _doubleUntil;
    private float _nextDoubleAttempt;
    private readonly List<ChallengeEnemy> _doubles = new();
    private readonly System.Random _random = new();
    private double _intervalSeconds;
    private double _otherPlaySeconds;
    private double? _lastChallenge;

    private void Awake() => _instance = this;

    internal static void Install(Harmony harmony)
    {
        var attack = AccessTools.Method(typeof(HeroController), "Attack", new[] { typeof(AttackDirection) });
        if (attack != null)
            harmony.Patch(attack, prefix: new HarmonyMethod(typeof(ChallengeTraps), nameof(AllowAttack)));
        var hit = AccessTools.Method(typeof(HealthManager), "TakeDamage", new[] { typeof(HitInstance) });
        if (hit != null)
            harmony.Patch(hit, prefix: new HarmonyMethod(typeof(ChallengeTraps), nameof(ReduceNailDamage)));
    }

    private static bool AllowAttack(AttackDirection __0) =>
        _instance == null || Time.time >= _instance._forwardOnlyUntil || __0 == AttackDirection.normal;

    private static void ReduceNailDamage(ref HitInstance __0)
    {
        if (_instance == null || Time.time >= _instance._weakenedUntil || __0.DamageDealt < 2
            || __0.AttackType != AttackTypes.Nail || __0.Source == null)
            return;
        HeroController? hero = HeroController.SilentInstance;
        if (hero != null && __0.Source.transform.IsChildOf(hero.transform))
            __0.DamageDealt /= 2;
    }

    internal static bool TryQueue(ChallengeEffect effect)
    {
        if (_instance == null)
            return false;
        _instance._pending.Enqueue(effect);
        return true;
    }

    internal static void SyncFromSlotData(Dictionary<string, object>? data)
    {
        if (_instance == null)
            return;

        if (data == null || !data.TryGetValue("challenge_trap_minutes", out object? value)
            || !int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), NumberStyles.None,
                CultureInfo.InvariantCulture, out int minutes) || minutes is < 1 or > 60)
        {
            _instance._intervalSeconds = 0;
            return;
        }

        try
        {
            RunState state = HkssPlugin.State.Load();
            GameId other = HkssPlugin.ThisGame == GameId.HollowKnight ? GameId.Silksong : GameId.HollowKnight;
            _instance._otherPlaySeconds = state.GetStats(other).PlaySeconds;
            _instance._lastChallenge = state.ChallengeTrapAtSeconds ?? _instance._lastChallenge;
            _instance._intervalSeconds = minutes * 60d;
        }
        catch (Exception ex)
        {
            _instance._intervalSeconds = 0;
            HkssPlugin.Log.LogWarning($"Timed challenges could not read run progress: {ex.Message}");
        }
    }

    private void Update()
    {
        ApManager? ap = ApManager.Instance;
        if ((_intervalSeconds == 0 && _pending.Count == 0 && _doubleUntil == 0f) ||
            !AutoLoad.IsReady || ap?.Client.IsConnected != true)
            return;

        GameManager? game = GameManager.UnsafeInstance;
        HeroController? hero = HeroController.SilentInstance;
        if (game == null || hero == null || !game.IsGameplayScene() || game.IsGamePaused()
            || game.IsInSceneTransition || !hero.CanInput() || PlayerData.instance?.atBench != false)
            return;

        TrySpawnDoubles(hero);

        if (_pending.Count > 0)
        {
            Apply(_pending.Dequeue());
            return;
        }

        if (_intervalSeconds == 0) return;

        double elapsed = _otherPlaySeconds + game.PlayTime;
        bool firstTick = !_lastChallenge.HasValue;
        if (!firstTick && elapsed < _lastChallenge.GetValueOrDefault() + _intervalSeconds)
            return;

        try
        {
            HkssPlugin.State.UpdateStats(state => state.ChallengeTrapAtSeconds = elapsed);
            _lastChallenge = elapsed;
        }
        catch (Exception ex)
        {
            _intervalSeconds = 0;
            HkssPlugin.Log.LogWarning($"Timed challenges could not save run progress: {ex.Message}");
            return;
        }

        if (firstTick)
            return;

        var effect = (ChallengeEffect)_random.Next(1, ChallengeItems.EffectCount + 1);
        ap.PushToast($"Timed challenge: {ChallengeItems.Describe(effect)}", ToastKind.Error);
        Apply(effect);
    }

    private void Apply(ChallengeEffect effect)
    {
        switch (effect)
        {
            case ChallengeEffect.Darkness:
#if HOLLOW_KNIGHT
                HKSS.HollowKnight.HkTrapManager.EnqueueTrap("HK Darkness Trap");
#else
                SilksongRandomizer.TrapManager.TriggerDarkness();
#endif
                break;
            case ChallengeEffect.Stagger:
#if HOLLOW_KNIGHT
                HKSS.HollowKnight.HkTrapManager.EnqueueTrap("HK Knockback Trap");
#else
                SilksongRandomizer.TrapManager.TriggerStagger();
#endif
                break;
            case ChallengeEffect.CurrencySpill:
#if HOLLOW_KNIGHT
                HKSS.HollowKnight.HkTrapManager.EnqueueTrap("HK Geo Spill Trap");
#else
                SilksongRandomizer.TrapManager.TriggerRosarySpill();
#endif
                break;
            case ChallengeEffect.WeakenedWeapon:
                _weakenedUntil = Time.time + CombatChallengeSeconds;
                break;
            case ChallengeEffect.ForwardAttacksOnly:
                _forwardOnlyUntil = Time.time + CombatChallengeSeconds;
                break;
            case ChallengeEffect.DoubleEnemy:
                _doubleUntil = Time.time + 30f;
                _nextDoubleAttempt = 0f;
                break;
        }
    }

    private void TrySpawnDoubles(HeroController hero)
    {
        if (_doubleUntil == 0f || Time.time < _nextDoubleAttempt) return;
        if (Time.time >= _doubleUntil)
        {
            _doubleUntil = 0f;
            return;
        }
        _nextDoubleAttempt = Time.time + 1f;
        _doubles.RemoveAll(enemy => enemy == null);
        if (_doubles.Count != 0) return;

        var activeScene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        Vector2 origin = hero.transform.position;
        foreach (HealthManager enemy in FindObjectsByType<HealthManager>(FindObjectsSortMode.None)
                     .Where(enemy => enemy.gameObject.scene == activeScene)
                     .OrderBy(enemy => ((Vector2)enemy.transform.position - origin).sqrMagnitude))
        {
            float distance = ((Vector2)enemy.transform.position - origin).sqrMagnitude;
            if (distance > 100f) break;
            if (distance < 9f) continue;
            ChallengeEnemy? copy = ChallengeEnemy.TrySpawn(enemy, hero);
            if (copy == null) continue;
            _doubles.Add(copy);
            if (_doubles.Count == 3) break;
        }
        if (_doubles.Count > 0) _doubleUntil = 0f;
    }

    private void OnDestroy()
    {
        foreach (ChallengeEnemy enemy in _doubles)
            if (enemy != null) Destroy(enemy.gameObject);
        if (_instance == this) _instance = null;
    }
}
