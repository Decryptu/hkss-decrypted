using System.Collections.Generic;
using System.Reflection;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace HKSS.Unity;

internal sealed class PracticeRoomSnapshot
{
    private static readonly FieldInfo? BattleScene = AccessTools.Field(typeof(HealthManager), "battleScene");
    private readonly List<(HealthManager Enemy, Rigidbody2D Body, int Health, Vector2 Position,
        Vector2 Velocity, float Rotation, float AngularVelocity, ChallengeEnemy.PracticeState? Copy)> _enemies = new();
    private readonly List<(Animator Animator, int Animation, float NormalizedTime)> _hazards = new();
    private readonly List<PracticeStalactite.Snapshot> _stalactites = new();
    private readonly List<GameObject> _copies = new();
    private readonly int _sceneHandle;

    internal PracticeRoomSnapshot(int sceneHandle)
    {
        _sceneHandle = sceneHandle;
        if (BattleScene != null)
        {
            foreach (HealthManager enemy in Object.FindObjectsByType<HealthManager>(FindObjectsSortMode.None))
            {
                if (!CanRestore(enemy) || enemy.hp > 40 ||
                    !enemy.TryGetComponent(out Rigidbody2D body) || !body.simulated || body.bodyType != RigidbodyType2D.Dynamic)
                    continue;
                _enemies.Add((enemy, body, enemy.hp, body.position, body.linearVelocity,
                    body.rotation, body.angularVelocity, ChallengeEnemy.CaptureForPractice(enemy)));
            }
        }

        foreach (StalactiteControl stalactite in Object.FindObjectsByType<StalactiteControl>(FindObjectsSortMode.None))
        {
            if (stalactite.gameObject.scene.handle == sceneHandle && PracticeStalactite.Capture(stalactite) is { } saved)
                _stalactites.Add(saved);
        }

        foreach (DamageHero hazard in Object.FindObjectsByType<DamageHero>(FindObjectsSortMode.None))
        {
            if (hazard.gameObject.scene.handle != sceneHandle || !IsEnvironmentHazard(hazard) ||
                !hazard.TryGetComponent(out Animator animator) || !animator.isActiveAndEnabled ||
                animator.layerCount != 1 || animator.IsInTransition(0))
                continue;
            AnimatorStateInfo animation = animator.GetCurrentAnimatorStateInfo(0);
            if (animation.loop)
                _hazards.Add((animator, animation.fullPathHash, animation.normalizedTime));
        }
    }

    internal void Restore(int sceneHandle)
    {
        if (sceneHandle != _sceneHandle) return;
        ClearCopies();
        Scene scene = UnitySceneManager.GetActiveScene();
        foreach (var saved in _enemies)
        {
            // Practice copies have no native HealthManager, rewards, or encounter scripts.
            if (saved.Enemy == null || saved.Enemy.GetIsDead())
            {
                if (saved.Copy?.Spawn(scene) is { } copy) _copies.Add(copy);
                continue;
            }
            if (!CanRestore(saved.Enemy) || saved.Body == null || !saved.Body.simulated)
                continue;
            saved.Enemy.hp = saved.Health;
            saved.Body.position = saved.Position;
            saved.Body.linearVelocity = saved.Velocity;
            saved.Body.rotation = saved.Rotation;
            saved.Body.angularVelocity = saved.AngularVelocity;
        }

        foreach (var saved in _hazards)
        {
            Animator animator = saved.Animator;
            if (animator == null || !animator.isActiveAndEnabled || animator.gameObject.scene.handle != _sceneHandle ||
                animator.IsInTransition(0) || animator.GetCurrentAnimatorStateInfo(0).fullPathHash != saved.Animation)
                continue;
            animator.Play(saved.Animation, 0, Mathf.Repeat(saved.NormalizedTime, 1f));
        }

        foreach (var saved in _stalactites)
        {
            if (saved.Restore(scene) is { } copy) _copies.Add(copy);
        }
    }

    internal void ClearCopies()
    {
        foreach (GameObject copy in _copies)
        {
            if (copy == null) continue;
            copy.SetActive(false);
            Object.Destroy(copy);
        }
        _copies.Clear();
    }

    private bool CanRestore(HealthManager enemy) =>
        enemy != null && enemy.isActiveAndEnabled && enemy.gameObject.scene.handle == _sceneHandle &&
        !enemy.GetIsDead() && !enemy.IsInvincible && !enemy.hasSpecialDeath && enemy.hp > 0 &&
        BattleScene?.GetValue(enemy) is not GameObject && enemy.GetComponent<DamageHero>() != null;

    private static bool IsEnvironmentHazard(DamageHero hazard) =>
#if HOLLOW_KNIGHT
        // The native hero damage handler treats type 1 as enemy contact and types 2–5 as hazards.
        hazard.hazardType is >= 2 and <= 5;
#elif SILKSONG
        hazard.hazardType is HazardType.SPIKES or HazardType.ACID or HazardType.LAVA or HazardType.STEAM;
#endif
}
