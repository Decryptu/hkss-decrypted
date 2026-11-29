using System;
using System.IO;
using HKSS.Unity;
using TMProOld;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace HKSS.Silksong;

/// <summary>
/// A memorial statue in the Bilewater Bellway station. Inspecting it opens the game's own
/// dialogue box with the epitaph. The art is <c>Assets/Statue/statue.png</c>; replace that file
/// to change the statue (its bottom edge stands on the floor). It is drawn with the room's own
/// prop material, whose colour grading brightens mid-tones a lot, so paint it dark like the
/// game's art: the placeholder's figure is around RGB 22 with highlights near 85. Every few seconds
/// a glint sweeps across it, made from the art when it loads (see <see cref="StatueShine"/>).
/// </summary>
internal sealed class BilewaterStatue : MonoBehaviour
{
    internal const string SceneName = "Bellway_Shadow";
    private const string ObjectName = "HKSS_BilewaterStatue";
    private const string SpriteResource = "HKSS.Silksong.Statue.png";
    private const int TerrainLayerMask = 1 << 8;

    // Statue height in world units, a bit under twice Hornet's height.
    private const float StatueHeight = 7.5f;

    internal const string EpitaphText =
        "Une statue de pierre, couverte de mousse de bile.\nÀ ses pieds, une épitaphe gravée :" +
        "<page>« silk song m'a tuer »";

    // The plain statue first, then the shine frames.
    private static Sprite[]? _frames;
    private static Texture2D? _dot;
    // Share of the canvas height (from the bottom) that the drawing reaches; the rest is empty.
    private static float _artTop = 1f;

    internal static void Install(GameObject host)
    {
        host.AddComponent<BilewaterStatue>();
    }

    private void OnEnable() => SceneManager.sceneLoaded += OnSceneLoaded;

    private void OnDisable() => SceneManager.sceneLoaded -= OnSceneLoaded;

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!string.Equals(scene.name, SceneName, StringComparison.Ordinal)) return;
        try
        {
            Spawn(scene);
        }
        catch (Exception ex)
        {
            HkssPlugin.Log.LogWarning($"Could not place the Bilewater statue: {ex}");
        }
    }

    internal static GameObject? Find(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root != null && root.name == ObjectName) return root;
        return null;
    }

    private static void Spawn(Scene scene)
    {
        if (Find(scene) != null) return;

        Vector3 pos = ResolvePosition(scene);
        GameObject root = new GameObject(ObjectName);
        root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, scene);
        root.transform.position = pos;

        CreateVisual(root.transform, scene);
        CreateInteractable(root);
        MatchHeroSorting(root);
        root.SetActive(true);

        HkssPlugin.Log.LogInfo($"Placed the Bilewater statue at ({pos.x:F2}, {pos.y:F2}).");
    }

    // The station is one flat hall: the statue stands on the open floor right of the Bellway,
    // clear of the foreground pillars, where everyone walks past.
    private static Vector3 ResolvePosition(Scene scene)
    {
        float x = 47f;
        float probeY = 12f;
        Transform? bench = FindBench(scene);
        if (bench != null)
        {
            x = bench.position.x + 9.5f;
            probeY = bench.position.y + 3f;
        }

        float? ground = RaycastGround(scene, x, probeY, 25f);
        return new Vector3(x, ground ?? probeY - 3f, 0.02f);
    }

    private static Transform? FindBench(Scene scene)
    {
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            foreach (RestBench bench in root.GetComponentsInChildren<RestBench>(includeInactive: true))
                if (bench != null) return bench.transform;
        }
        return null;
    }

    private static float? RaycastGround(Scene scene, float x, float startY, float distance)
    {
        RaycastHit2D[] hits = Physics2D.RaycastAll(new Vector2(x, startY), Vector2.down, distance, TerrainLayerMask);
        float? best = null;
        foreach (RaycastHit2D hit in hits)
        {
            if (hit.collider == null || hit.collider.isTrigger || hit.collider.gameObject.scene != scene) continue;
            if (!best.HasValue || hit.point.y > best.Value) best = hit.point.y;
        }
        return best;
    }

    private static void CreateVisual(Transform parent, Scene scene)
    {
        Sprite[]? frames = LoadFrames();
        float height = StatueHeight;

        if (frames != null)
        {
            Sprite sprite = frames[0];
            GameObject statue = new GameObject("Statue");
            statue.transform.SetParent(parent, worldPositionStays: false);
            SpriteRenderer renderer = statue.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            Material? material = FindPropMaterial(scene);
            if (material != null) renderer.sharedMaterial = material;
            float scale = height / sprite.bounds.size.y;
            statue.transform.localScale = new Vector3(scale, scale, 1f);
            // Pivot is bottom centre, so the base sits on the floor (slightly sunk to hide seams).
            statue.transform.localPosition = new Vector3(0f, -0.08f, 0f);
            statue.AddComponent<StatueShine>().Frames = frames;
        }

        CreateMotes(parent, height * _artTop);
    }

    // The game's props use its own lit sprite material, which keeps them out of the camera's
    // bloom and colour grading the way the painted art expects. Borrow the one the Bellway toll
    // machine next to the statue uses, or any prop using the same shader.
    private static Material? FindPropMaterial(Scene scene)
    {
        Material? fallback = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null) continue;
            foreach (SpriteRenderer sr in root.GetComponentsInChildren<SpriteRenderer>(includeInactive: true))
            {
                Material m = sr.sharedMaterial;
                if (m == null || m.shader == null || m.shader.name != "Sprites/Lit") continue;
                if (sr.name == "toll_machine") return m;
                if (fallback == null && Mathf.Abs(sr.transform.position.z) < 0.5f) fallback = m;
            }
        }
        if (fallback == null) HkssPlugin.Log.LogWarning("No lit prop material found for the Bilewater statue.");
        return fallback;
    }

    // Scene art is all on one sorting layer and order and is sorted by depth, so use Hornet's
    // layer and order and let the z offsets place the motes in front of the statue.
    private static void MatchHeroSorting(GameObject root)
    {
        HeroController hero = HeroController.instance;
        Renderer? heroRenderer = hero != null ? hero.GetComponent<Renderer>() : null;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(includeInactive: true))
        {
            r.sortingLayerName = heroRenderer != null ? heroRenderer.sortingLayerName : "Default";
            r.sortingOrder = heroRenderer != null ? heroRenderer.sortingOrder : 0;
        }
    }

    private static void CreateMotes(Transform parent, float height)
    {
        GameObject fx = new GameObject("Motes");
        fx.transform.SetParent(parent, worldPositionStays: false);
        fx.transform.localPosition = new Vector3(0f, height * 0.35f, -0.02f);

        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(2.5f, 4.5f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.09f);
        main.startColor = new Color(1f, 0.92f, 0.78f, 0.7f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 14;
        main.prewarm = true;

        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 3f;

        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(height * 0.7f, height * 0.8f, 0.1f);

        ParticleSystem.VelocityOverLifetimeModule vel = ps.velocityOverLifetime;
        vel.enabled = true;
        vel.x = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
        vel.y = new ParticleSystem.MinMaxCurve(0.12f, 0.35f);
        vel.z = new ParticleSystem.MinMaxCurve(0f, 0f);

        ParticleSystem.ColorOverLifetimeModule col = ps.colorOverLifetime;
        col.enabled = true;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.85f, 0.6f), 0f), new GradientColorKey(Color.white, 0.5f), new GradientColorKey(new Color(1f, 0.8f, 0.55f), 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.6f, 0.35f), new GradientAlphaKey(0f, 1f) });
        col.color = grad;

        ParticleSystemRenderer psr = fx.GetComponent<ParticleSystemRenderer>();
        Shader? shader = Shader.Find("Sprites/Default");
        if (shader != null)
            psr.material = new Material(shader) { mainTexture = SoftDot() };
    }

    private static void CreateInteractable(GameObject root)
    {
        BoxCollider2D trigger = root.AddComponent<BoxCollider2D>();
        trigger.isTrigger = true;
        trigger.size = new Vector2(4.4f, 3f);
        trigger.offset = new Vector2(0f, 1.5f);

        GameObject anchor = new GameObject("PromptAnchor");
        anchor.transform.SetParent(root.transform, worldPositionStays: false);
        anchor.transform.localPosition = new Vector3(0f, StatueHeight * _artTop + 0.4f, 0f);

        EpitaphReader npc = root.AddComponent<EpitaphReader>();
        npc.PromptMarker = anchor.transform;
        npc.InteractLabel = InteractableBase.PromptLabels.Inspect;
        npc.HeroAnimation = HeroTalkAnimation.AnimationTypes.LookUp;
        npc.TargetDistance = 1.6f;
    }

    private static Sprite[]? LoadFrames()
    {
        if (_frames != null) return _frames;
        using Stream? stream = typeof(BilewaterStatue).Assembly.GetManifestResourceStream(SpriteResource);
        if (stream == null)
        {
            HkssPlugin.Log.LogWarning("Bilewater statue sprite is missing from the plugin.");
            return null;
        }
        using MemoryStream bytes = new MemoryStream();
        stream.CopyTo(bytes);
        Texture2D tex = NewTexture(2, 2);
        if (!tex.LoadImage(bytes.ToArray(), markNonReadable: false)) return null;
        _artTop = DrawnTop(tex);
        BleedEdgeColours(tex);
        Color32[] art = tex.GetPixels32();
        // The statue is drawn smaller than the file, so smooth mipmaps keep its edges clean.
        tex.Apply(updateMipmaps: true, makeNoLongerReadable: true);

        Color32[][] shine = StatueShine.BuildFrames(art, tex.width, tex.height);
        Sprite[] frames = new Sprite[shine.Length + 1];
        frames[0] = MakeSprite(tex, "HKSS Bilewater Statue");
        for (int i = 0; i < shine.Length; i++)
        {
            Texture2D frame = NewTexture(tex.width, tex.height);
            frame.SetPixels32(shine[i]);
            frame.Apply(updateMipmaps: true, makeNoLongerReadable: true);
            frames[i + 1] = MakeSprite(frame, $"HKSS Bilewater Statue Shine {i + 1}");
        }
        _frames = frames;
        return frames;
    }

    private static Texture2D NewTexture(int width, int height) =>
        new Texture2D(width, height, TextureFormat.RGBA32, mipChain: true, linear: false)
        {
            filterMode = FilterMode.Trilinear,
            anisoLevel = 4,
            wrapMode = TextureWrapMode.Clamp,
            hideFlags = HideFlags.HideAndDontSave,
        };

    private static Sprite MakeSprite(Texture2D tex, string name)
    {
        Sprite sprite = Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0f), 100f);
        sprite.name = name;
        sprite.hideFlags = HideFlags.HideAndDontSave;
        return sprite;
    }

    private static float DrawnTop(Texture2D tex)
    {
        int w = tex.width, h = tex.height;
        Color32[] px = tex.GetPixels32();
        for (int y = h - 1; y >= 0; y--)
        {
            for (int x = 0; x < w; x++)
            {
                if (px[y * w + x].a >= 64) return (y + 1) / (float)h;
            }
        }
        return 1f;
    }

    // Transparent pixels in a PNG are usually black. Filtering blends them into the outline as a
    // dark, jagged fringe, so give each one the colour of its nearest drawn neighbour.
    private static void BleedEdgeColours(Texture2D tex)
    {
        int w = tex.width, h = tex.height;
        Color32[] px = tex.GetPixels32();
        bool[] filled = new bool[px.Length];
        for (int i = 0; i < px.Length; i++) filled[i] = px[i].a > 0;
        for (int pass = 0; pass < 8; pass++)
        {
            bool[] next = (bool[])filled.Clone();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (filled[i]) continue;
                    int r = 0, g = 0, b = 0, n = 0;
                    for (int dy = -1; dy <= 1; dy++)
                    {
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int nx = x + dx, ny = y + dy;
                            if (nx < 0 || ny < 0 || nx >= w || ny >= h) continue;
                            int j = ny * w + nx;
                            if (!filled[j]) continue;
                            r += px[j].r; g += px[j].g; b += px[j].b; n++;
                        }
                    }
                    if (n == 0) continue;
                    px[i] = new Color32((byte)(r / n), (byte)(g / n), (byte)(b / n), 0);
                    next[i] = true;
                }
            }
            filled = next;
        }
        tex.SetPixels32(px);
    }

    private static Texture2D SoftDot()
    {
        if (_dot != null) return _dot;
        const int size = 64;
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, mipChain: false) { hideFlags = HideFlags.HideAndDontSave };
        float c = (size - 1) * 0.5f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), new Vector2(c, c)) / c;
                float a = Mathf.Clamp01(1f - d);
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
            }
        }
        tex.Apply();
        _dot = tex;
        return tex;
    }

#if DEBUG
    // Development only: HKSS_DEV_STATUE_TEST=1 warps to the statue once the game is ready, then
    // saves screenshots of it (statue.png), of the inspect text (statue-dialogue.png) and of the
    // epitaph page (statue-epitaph.png) into HKSS_DEV_SCREENSHOT_DIR, plus each shine frame held
    // in turn (statue-shine-N.png). With HKSS_DEV_STATUE_RECORD=1 it then records a clip as numbered
    // frames (record/frame-NNNN.png): the statue shining, then Hornet inspecting it. The game clock
    // is locked to the clip's frame rate meanwhile, so the clip plays smoothly however slow the
    // capture is.
    private const int RecordFps = 30;
    private const int RecordInspectAt = 7 * RecordFps;
    private const int RecordTurnPageAt = RecordInspectAt + 4 * RecordFps;
    private const int RecordCloseAt = RecordTurnPageAt + 5 * RecordFps;
    private const int RecordEnd = RecordCloseAt + 2 * RecordFps;
    private int _devStep;
    private float _devAt;
    private int _recFrame;

    private void Update()
    {
        if (_devStep == 8 || Environment.GetEnvironmentVariable("HKSS_DEV_STATUE_TEST") != "1") return;
        GameManager gm = GameManager._instance;
        HeroController hero = HeroController.instance;
        if (!AutoLoad.IsReady || gm == null || hero == null || gm.IsInSceneTransition || !gm.IsGameplayScene()) return;
        if (Time.unscaledTime < _devAt) return;
        string dir = Environment.GetEnvironmentVariable("HKSS_DEV_SCREENSHOT_DIR") ?? ".";
        Directory.CreateDirectory(dir);

        switch (_devStep)
        {
            case 0:
                _devStep = 1;
                _devAt = Time.unscaledTime + 1f;
                return;
            case 1:
                if (gm.sceneName == SceneName) { _devStep = 2; return; }
                HkssPlugin.Log.LogInfo($"[dev] warping from {gm.sceneName} to {SceneName}");
                gm.BeginSceneTransition(new GameManager.SceneLoadInfo { SceneName = SceneName, EntryGateName = "left1" });
                _devStep = 2;
                _devAt = Time.unscaledTime + 4f;
                return;
            case 2:
                if (gm.sceneName != SceneName || !hero.CanInput()) return;
                GameObject? statue = Find(SceneManager.GetSceneByName(SceneName));
                if (statue == null) { HkssPlugin.Log.LogWarning("[dev] statue not found"); _devStep = 8; return; }
                hero.transform.position = statue.transform.position + new Vector3(1.9f, 1.2f, 0f);
                hero.FaceLeft();
                // The new-game opening leaves its dream blur on; a real arrival has none.
                CameraBlurPlane.Spacing = 0f;
                foreach (CameraBlurPlaneAnimator anim in FindObjectsByType<CameraBlurPlaneAnimator>(FindObjectsSortMode.None))
                    anim.enabled = false;
                _devStep = 3;
                _devAt = Time.unscaledTime + 2.5f;
                return;
            case 3:
                CameraBlurPlane.Spacing = 0f;
                LogRenderers();
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "statue.png"));
                _devStep = 20;
                _devAt = Time.unscaledTime + 0.5f;
                return;
            case >= 20 and < 40:
                // Hold each shine frame in turn and capture it; the sprite set here is the one
                // drawn this frame, which the capture at the end of the frame records.
                StatueShine? shine = Find(SceneManager.GetSceneByName(SceneName))?.GetComponentInChildren<StatueShine>();
                int frame = _devStep - 19;
                if (shine == null || frame >= shine.Frames.Length)
                {
                    shine?.DevHold(-1);
                    _devStep = Environment.GetEnvironmentVariable("HKSS_DEV_STATUE_RECORD") == "1" ? 50 : 4;
                    _devAt = Time.unscaledTime + 0.5f;
                    return;
                }
                shine.DevHold(frame);
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, $"statue-shine-{frame}.png"));
                _devStep++;
                _devAt = Time.unscaledTime + 0.3f;
                return;
            case 50:
                Directory.CreateDirectory(Path.Combine(dir, "record"));
                ApOverlay.DevHidden = true;
                Time.captureFramerate = RecordFps;
                _recFrame = 0;
                _devStep = 51;
                return;
            case 51:
                if (_recFrame == RecordInspectAt)
                    Find(SceneManager.GetSceneByName(SceneName))?.GetComponent<EpitaphReader>()?.Interact();
                if (_recFrame == RecordTurnPageAt)
                {
                    // What the confirm button does: let the waiting dialogue go on to the epitaph.
                    var box = HarmonyLib.Traverse.Create<DialogueBox>().Field("_instance").GetValue<DialogueBox>();
                    if (box != null) HarmonyLib.Traverse.Create(box).Field("waitingToAdvance").SetValue(false);
                }
                if (_recFrame == RecordCloseAt) DialogueBox.EndConversation();
                if (_recFrame == RecordEnd)
                {
                    Time.captureFramerate = 0;
                    ApOverlay.DevHidden = false;
                    HkssPlugin.Log.LogInfo($"[dev] recorded {_recFrame} frames");
                    _devStep = 4;
                    _devAt = Time.unscaledTime + 1f;
                    return;
                }
                CameraBlurPlane.Spacing = 0f;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "record", $"frame-{_recFrame:D4}.png"));
                _recFrame++;
                return;
            case 4:
                GameObject? root = Find(SceneManager.GetSceneByName(SceneName));
                root?.GetComponent<EpitaphReader>()?.Interact();
                _devStep = 5;
                _devAt = Time.unscaledTime + 4f;
                return;
            case 5:
                CameraBlurPlane.Spacing = 0f;
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "statue-dialogue.png"));
                DialogueBox.EndConversation();
                _devStep = 6;
                _devAt = Time.unscaledTime + 1.5f;
                return;
            case 6:
                DialogueBox.ShowInstant(EpitaphText, new DialogueBox.DisplayOptions
                {
                    ShowDecorators = true,
                    Alignment = TextAlignmentOptions.Top,
                    TextColor = Color.white,
                }, 1, 0, out _, out _);
                _devStep = 7;
                _devAt = Time.unscaledTime + 1f;
                return;
            case 7:
                ScreenCapture.CaptureScreenshot(Path.Combine(dir, "statue-epitaph.png"));
                HkssPlugin.Log.LogInfo("[dev] statue screenshots saved");
                _devStep = 8;
                return;
        }
    }

    private static void LogRenderers()
    {

        GameObject? root = Find(SceneManager.GetSceneByName(SceneName));
        Camera cam = GameCameras.instance != null ? GameCameras.instance.mainCamera : Camera.main;
        HkssPlugin.Log.LogInfo($"[dev] hero {HeroController.instance.transform.position} layer {HeroController.instance.gameObject.layer}; cam {cam?.transform.position} mask {cam?.cullingMask:X} ortho {cam?.orthographic}");
        if (root == null) return;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
            HkssPlugin.Log.LogInfo($"[dev] {r.name} active {r.gameObject.activeInHierarchy} enabled {r.enabled} visible {r.isVisible} bounds {r.bounds} layer {r.gameObject.layer} sl {r.sortingLayerName} so {r.sortingOrder} mat {r.sharedMaterial?.shader?.name}");
    }

    private static void LogStation(Scene scene, Vector3 statue)
    {
        HkssPlugin.Log.LogInfo($"[dev] statue at {statue}, hero at {HeroController.instance.transform.position}");
        foreach (GameObject root in scene.GetRootGameObjects())
            HkssPlugin.Log.LogInfo($"[dev] root {root.name} at {root.transform.position}");
    }
#endif

    private sealed class EpitaphReader : NPCControlBase
    {
        // A component added at runtime keeps the obsolete serialized "Speak" label, which would
        // replace InteractLabel the first time the prompt shows.
        public override string InteractLabelDisplay => nameof(PromptLabels.Inspect);

        protected override void OnStartDialogue()
        {
            DisableInteraction();
            DialogueBox.StartConversation(EpitaphText, this, false, new DialogueBox.DisplayOptions
            {
                ShowDecorators = true,
                Alignment = TextAlignmentOptions.Top,
                TextColor = Color.white,
            });
        }

        protected override void OnEndDialogue()
        {
            EnableInteraction();
        }
    }
}
