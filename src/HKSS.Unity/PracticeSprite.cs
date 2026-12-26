using UnityEngine;

namespace HKSS.Unity;

internal readonly struct PracticeSprite
{
    private readonly tk2dSpriteCollectionData _collection;
    private readonly int _spriteId;
    private readonly Vector3 _offset;
    private readonly Vector3 _scale;
    private readonly Vector3 _meshScale;
    private readonly Quaternion _rotation;

    internal PracticeSprite(tk2dSprite source, Vector3 origin)
    {
        _collection = source.Collection;
        _spriteId = source.spriteId;
        _offset = source.transform.position - origin;
        _scale = source.transform.lossyScale;
        _meshScale = source.scale;
        _rotation = source.transform.rotation;
    }

    internal tk2dSprite Attach(GameObject root, Color tint)
    {
        var visual = new GameObject("Visual");
        visual.transform.SetParent(root.transform, false);
        visual.transform.localPosition = _offset;
        visual.transform.localScale = _scale;
        visual.transform.rotation = _rotation;
        var sprite = visual.AddComponent<tk2dSprite>();
        sprite.SetSprite(_collection, _spriteId);
        sprite.color = tint;
        sprite.scale = _meshScale;
        return sprite;
    }
}
