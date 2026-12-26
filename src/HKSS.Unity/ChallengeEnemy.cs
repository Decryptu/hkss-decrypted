using GlobalEnums;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace HKSS.Unity;

/// <summary>A temporary copy of a contact enemy. Its hit points, movement and expiry are local to the challenge.</summary>
internal sealed class ChallengeEnemy : MonoBehaviour, IHitResponder
{
    private const float LifetimeSeconds = 25f;
    private const int TerrainMask = (1 << (int)PhysLayers.TERRAIN) | (1 << (int)PhysLayers.SOFT_TERRAIN);
    private static readonly Color Tint = new(0.82f, 0.61f, 1f, 0.86f);
    private static readonly Color PracticeTint = new(0.7f, 0.92f, 1f, 0.88f);

    private HealthManager? _source;
    private Collider2D? _sourceCollider;
    private Rigidbody2D _body = null!;
    private tk2dSprite? _sourceSprite;
    private tk2dSprite? _sprite;
    private Vector2 _anchor;
    private Vector2 _offset;
    private float _radius;
    private float _expires;
    private int _health;

    internal readonly struct PracticeState
    {
        private readonly PracticeSprite _picture;
        private readonly Vector3 _position;
        private readonly float _radius;
        private readonly int _health;

        internal PracticeState(tk2dSprite picture, Bounds bounds, int health)
        {
            _picture = new PracticeSprite(picture, bounds.center);
            _position = bounds.center;
            _radius = HitboxRadius(bounds);
            _health = health;
        }

        internal GameObject? Spawn(Scene scene)
        {
            if (Physics2D.OverlapCircle(_position, _radius * 0.8f, TerrainMask) != null) return null;
            return SpawnCopy("HKSS Practice Opponent", scene, _position, _radius, _health, _picture, PracticeTint,
                float.PositiveInfinity).gameObject;
        }
    }

    internal static PracticeState? CaptureForPractice(HealthManager source)
    {
        var picture = source.GetComponentInChildren<tk2dSprite>();
        var collider = source.GetComponent<DamageHero>()?.GetComponent<Collider2D>();
        if (picture == null || picture.Collection == null || collider == null || !collider.enabled)
            return null;
        return new PracticeState(picture, collider.bounds, source.hp);
    }

    private static float HitboxRadius(Bounds bounds) => Mathf.Clamp(Mathf.Min(bounds.extents.x, bounds.extents.y), 0.25f, 0.75f);

    internal static ChallengeEnemy? TrySpawn(HealthManager source, HeroController hero)
    {
        if (source == null || !source.isActiveAndEnabled || source.GetIsDead() || source.IsInvincible || source.hp is < 1 or > 40)
            return null;

        DamageHero? contact = source.GetComponentInChildren<DamageHero>();
        Collider2D? collider = contact?.GetComponent<Collider2D>();
        tk2dSprite? picture = source.GetComponentInChildren<tk2dSprite>();
        if (contact == null || contact.damageDealt <= 0 || collider == null || !collider.enabled ||
            picture == null || picture.Collection == null)
            return null;

        Bounds bounds = collider.bounds;
        float radius = HitboxRadius(bounds);
        Vector2 centre = bounds.center;
        Vector2 player = hero.transform.position;
        float side = centre.x < player.x ? -1f : 1f;
        Vector2 offset = new(side * (bounds.extents.x + radius + 0.6f), 0f);
        Vector2 spawn = centre + offset;
        if (Physics2D.OverlapCircle(spawn, radius, TerrainMask | (1 << (int)PhysLayers.ENEMIES)) != null ||
            Physics2D.CircleCast(centre, radius, offset.normalized, offset.magnitude, TerrainMask).collider != null)
            return null;

        var echo = SpawnCopy("HKSS Challenge Enemy", source.gameObject.scene, new Vector3(spawn.x, spawn.y, bounds.center.z),
            radius, source.hp, new PracticeSprite(picture, bounds.center), Tint, Time.time + LifetimeSeconds);
        echo._source = source;
        echo._sourceCollider = collider;
        echo._sourceSprite = picture;
        echo._offset = offset;
        return echo;
    }

    private static ChallengeEnemy SpawnCopy(string name, Scene scene, Vector3 position, float radius, int health,
        PracticeSprite picture, Color tint, float expires)
    {
        var copy = new GameObject(name) { layer = (int)PhysLayers.ENEMIES };
        UnitySceneManager.MoveGameObjectToScene(copy, scene);
        copy.transform.position = position;
        var body = copy.AddComponent<Rigidbody2D>();
        body.bodyType = RigidbodyType2D.Kinematic;
        body.useFullKinematicContacts = true;
        var hitbox = copy.AddComponent<CircleCollider2D>();
        hitbox.radius = radius;
        hitbox.isTrigger = true;

        var echo = copy.AddComponent<ChallengeEnemy>();
        echo._body = body;
        echo._anchor = position;
        echo._radius = radius;
        echo._health = health;
        echo._expires = expires;
        echo._sprite = picture.Attach(copy, tint);
        // Use ordinary hero contact damage. The copy has no enemy FSM or native death handlers.
        copy.AddComponent<DamageHero>().damageDealt = 1;
        return echo;
    }

    private void FixedUpdate()
    {
        HeroController? hero = HeroController.SilentInstance;
        if (Time.time >= _expires || hero == null || hero.cState.dead || _health <= 0)
        {
            Destroy(gameObject);
            return;
        }
        if (GameManager.UnsafeInstance?.IsInSceneTransition != false)
            return;

        Vector2 target = _source != null && !_source.GetIsDead() && _sourceCollider != null && _sourceCollider.enabled
            ? (Vector2)_sourceCollider.bounds.center + _offset
            : new Vector2(hero.transform.position.x, _anchor.y);
        target = _anchor + Vector2.ClampMagnitude(target - _anchor, 8f);
        Vector2 delta = Vector2.MoveTowards(_body.position, target, 4f * Time.fixedDeltaTime) - _body.position;
        if (delta.sqrMagnitude > 0.0001f &&
            Physics2D.CircleCast(_body.position, _radius, delta.normalized, delta.magnitude, TerrainMask).collider == null)
            _body.MovePosition(_body.position + delta);
    }

    private void LateUpdate()
    {
        if (_sourceSprite == null || _sprite == null || !_sourceSprite.isActiveAndEnabled) return;
        if (_sprite.spriteId != _sourceSprite.spriteId || _sprite.Collection != _sourceSprite.Collection)
            _sprite.SetSprite(_sourceSprite.Collection, _sourceSprite.spriteId);
        _sprite.transform.localScale = _sourceSprite.transform.lossyScale;
        _sprite.transform.rotation = _sourceSprite.transform.rotation;
        _sprite.scale = _sourceSprite.scale;
    }

    private bool ApplyHit(HitInstance hit)
    {
        if (_health <= 0 || hit.DamageDealt <= 0) return false;
        _health -= hit.DamageDealt;
        if (_health <= 0)
        {
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        return true;
    }

#if HOLLOW_KNIGHT
    public void Hit(HitInstance damageInstance) => ApplyHit(damageInstance);
#elif SILKSONG
    public IHitResponder.HitResponse Hit(HitInstance damageInstance) => ApplyHit(damageInstance)
        ? new IHitResponder.HitResponse(IHitResponder.Response.DamageEnemy, consumeCharges: false)
        : IHitResponder.HitResponse.Default;
#endif
}
