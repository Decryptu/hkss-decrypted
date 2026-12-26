using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace HKSS.Unity;

internal sealed class PracticeStalactite : MonoBehaviour
{
    private const int TerrainMask = (1 << (int)PhysLayers.TERRAIN) | (1 << (int)PhysLayers.SOFT_TERRAIN);
    private static readonly Color Tint = new(0.7f, 0.92f, 1f, 0.88f);

    private Bounds _trigger;
    private float _delay;
    private float _fallStarts = float.PositiveInfinity;
    private float _elapsedFall;
    private float _speed;
    private float _gravity;
    private DamageHero _damage = null!;
    private Rigidbody2D _body = null!;
    private BoxCollider2D _hitbox = null!;

    internal readonly struct Snapshot
    {
        private readonly StalactiteControl _source;
        private readonly PracticeSprite _picture;
        private readonly Bounds _hitbox;
        private readonly Bounds _trigger;
        private readonly int _layer;
        private readonly float _delay;
        private readonly float _gravity;

        internal Snapshot(StalactiteControl source, tk2dSprite picture, Collider2D hitbox, Collider2D trigger, Rigidbody2D body)
        {
            _source = source;
            _hitbox = hitbox.bounds;
            _trigger = trigger.bounds;
            _picture = new PracticeSprite(picture, _hitbox.center);
            _layer = hitbox.gameObject.layer;
            _delay = source.fallDelay;
            _gravity = Mathf.Abs(Physics2D.gravity.y) * Mathf.Max(0.1f, body.gravityScale);
        }

        internal GameObject? Restore(Scene scene)
        {
            if (_source != null && _source.isActiveAndEnabled) return null;

            var copy = new GameObject("HKSS Practice Stalactite") { layer = _layer };
            UnitySceneManager.MoveGameObjectToScene(copy, scene);
            copy.transform.position = _hitbox.center;
            _picture.Attach(copy, Tint);
            var body = copy.AddComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Kinematic;
            body.useFullKinematicContacts = true;
            var hitbox = copy.AddComponent<BoxCollider2D>();
            hitbox.size = _hitbox.size;
            hitbox.isTrigger = true;
            var damage = copy.AddComponent<DamageHero>();
            damage.damageDealt = 0;
            var hazard = copy.AddComponent<PracticeStalactite>();
            hazard._body = body;
            hazard._hitbox = hitbox;
            hazard._damage = damage;
            hazard._trigger = _trigger;
            hazard._delay = _delay;
            hazard._gravity = _gravity;
            return copy;
        }
    }

    internal static Snapshot? Capture(StalactiteControl source)
    {
        if (!source.TryGetComponent(out Rigidbody2D body) || body.bodyType != RigidbodyType2D.Kinematic ||
            !source.TryGetComponent(out DamageHero damage) || damage.damageDealt != 0 ||
            !source.TryGetComponent(out Collider2D hitbox) || !hitbox.enabled)
            return null;

        var trigger = source.GetComponentInChildren<TriggerEnterEvent>()?.GetComponent<Collider2D>();
        var picture = source.GetComponentInChildren<tk2dSprite>();
        if (trigger == null || !trigger.enabled || picture == null || picture.Collection == null) return null;
        return new Snapshot(source, picture, hitbox, trigger, body);
    }

    private void FixedUpdate()
    {
        HeroController? hero = HeroController.SilentInstance;
        if (hero == null || hero.cState.dead || GameManager.UnsafeInstance?.IsInSceneTransition != false) return;
        if (float.IsPositiveInfinity(_fallStarts))
        {
            var position = hero.transform.position;
            position.z = _trigger.center.z;
            if (_trigger.Contains(position) && Physics2D.Linecast(_body.position, position, TerrainMask).collider == null)
                _fallStarts = Time.time + _delay;
        }
        if (Time.time < _fallStarts) return;

        _damage.damageDealt = 1;
        _elapsedFall += Time.fixedDeltaTime;
        _speed += _gravity * Time.fixedDeltaTime;
        float distance = _speed * Time.fixedDeltaTime;
        if (_elapsedFall >= 5f || Physics2D.BoxCast(_body.position, _hitbox.size * 0.85f, 0f, Vector2.down,
                distance, TerrainMask).collider != null)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
            return;
        }
        _body.MovePosition(_body.position + Vector2.down * distance);
    }
}
