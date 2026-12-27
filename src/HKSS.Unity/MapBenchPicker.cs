using System;
using System.Collections.Generic;
using HKSS.Core;
using UnityEngine;
using UnityEngine.InputSystem;
#if HOLLOW_KNIGHT
using HKSS.HollowKnight;
#elif SILKSONG
using SilksongRandomizer.Patches;
#endif

namespace HKSS.Unity;

/// <summary>
/// Benchwarp from the in-game map. While the map is open, every discovered bench gets a ring on the
/// map. Aim at one with the crosshair or the mouse to see its sub-zone and name, then press the
/// Benchwarp key, click it, or press the right stick to warp there.
/// </summary>
internal sealed class MapBenchPicker : MonoBehaviour
{
    private const float HoverRadiusPx = 24f;
    private const float RingSizePx = 22f;

    private sealed class Target
    {
        public BenchEntry Bench = null!;
        public Transform Anchor = null!;
        public float OffsetPx;
        public Vector2 Screen;
        public bool OnScreen;
    }

    private readonly List<Target> _targets = new();
    private bool _viewOpen;
    private int _builtCount = -1;
    private UnityEngine.Object? _builtFor;
    private Target? _hovered;
    private Vector2 _pointer;
    private bool _usingMouse;
    private Rect _viewport;

    private Texture2D? _ringTex;
    private Texture2D? _dotTex;
    private GUIStyle? _areaStyle;
    private GUIStyle? _nameStyle;
    private GUIStyle? _hintStyle;
    private Font? _appliedDisplayFont;
    private Font? _appliedBodyFont;

    /// <summary>The bench under the map pointer, or null when the map is closed or nothing is aimed at.</summary>
    internal static BenchEntry? Hovered { get; private set; }

    private void OnDestroy()
    {
        Hovered = null;
        if (_ringTex != null) Destroy(_ringTex);
        if (_dotTex != null) Destroy(_dotTex);
    }

    private void Update()
    {
        Benchwarp? benchwarp = Benchwarp.Instance;
        if (benchwarp == null
            || ApOverlay.IsPanelOpen
            || Benchwarp.IsPanelOpen
            || DoubleSteelSoul.IsOverlayVisible
            || !TryGetView(out Camera camera, out _pointer, out _usingMouse, out _viewport, out UnityEngine.Object mapKey))
        {
            Close();
            return;
        }

#if DEBUG
        if (_devAim is Vector2 aim) { _pointer = aim; _usingMouse = false; }
#endif
        if (!_viewOpen || _builtCount != benchwarp.Store.Count || _builtFor != mapKey)
        {
            Rebuild(benchwarp.Store, mapKey);
        }
        _viewOpen = true;

        Target? best = null;
        float bestDistSq = HoverRadiusPx * HoverRadiusPx;
        foreach (Target target in _targets)
        {
            target.OnScreen = false;
            if (target.Anchor == null) continue;
            Vector3 sp = camera.WorldToScreenPoint(target.Anchor.position);
            sp.x += target.OffsetPx;
            if (sp.z < 0f || !_viewport.Contains(sp)) continue;
            target.Screen = sp;
            target.OnScreen = true;
            float d2 = ((Vector2)sp - _pointer).sqrMagnitude;
            if (d2 <= bestDistSq)
            {
                bestDistSq = d2;
                best = target;
            }
        }
        _hovered = best;
        Hovered = best?.Bench;

        if (best != null && ConfirmPressed())
        {
            benchwarp.TryWarpFromMap(best.Bench);
        }
    }

    private bool ConfirmPressed()
    {
        // The Benchwarp key itself is handled by Benchwarp.Update, which reads Hovered.
        if (_usingMouse && Mouse.current is Mouse mouse && mouse.leftButton.wasPressedThisFrame) return true;
        return Gamepad.current is Gamepad pad && pad.rightStickButton.wasPressedThisFrame;
    }

    private void Close()
    {
        _viewOpen = false;
        _hovered = null;
        Hovered = null;
    }

    private void Rebuild(BenchStore store, UnityEngine.Object mapKey)
    {
        _targets.Clear();
        _hovered = null;
        _builtCount = store.Count;
        _builtFor = mapKey;

        // Benches sharing a map room spread out sideways so each one can be aimed at.
        var perAnchor = new Dictionary<Transform, int>();
        foreach (BenchEntry bench in store.Discovered)
        {
            Transform? anchor = FindAnchor(bench);
            if (anchor == null) continue;
            perAnchor.TryGetValue(anchor, out int index);
            perAnchor[anchor] = index + 1;
            _targets.Add(new Target { Bench = bench, Anchor = anchor, OffsetPx = index * RingSizePx * 1.2f });
        }
        HkssPlugin.Log.LogDebug($"[Benchwarp] Map picker: {_targets.Count} of {store.Count} bench(es) placed on the map.");
    }

    private void OnGUI()
    {
        if (!_viewOpen || Event.current.type != EventType.Repaint || _targets.Count == 0) return;
        EnsureStyles();

        string? currentScene = GameManager._instance?.GetSceneNameString();
        BenchEntry? last = Benchwarp.Instance?.Store.LastBench;
        foreach (Target target in _targets)
        {
            if (!target.OnScreen) continue;
            bool sealedBench = SealGuard.IsBlockedForDisplay(currentScene, target.Bench.SceneName);
            Color color = sealedBench
                ? new Color(0.55f, 0.55f, 0.6f, 0.75f)
                : target.Bench.Equals(last) ? UiTheme.GoldColor : UiTheme.AccentColor();
            float size = ReferenceEquals(target, _hovered) ? RingSizePx * 1.45f : RingSizePx;
            DrawCentered(_ringTex!, target.Screen, size, color);
        }

        if (_hovered != null)
        {
            DrawCentered(_dotTex!, _hovered.Screen, 6f, Color.white);
            DrawLabel(_hovered, SealGuard.IsBlockedForDisplay(currentScene, _hovered.Bench.SceneName), _hovered.Bench.Equals(last));
        }
    }

    private void DrawLabel(Target target, bool sealedBench, bool isLast)
    {
        BenchEntry bench = target.Bench;
        string area = string.IsNullOrWhiteSpace(bench.AreaName) ? "Bench" : bench.AreaName;
        string name = isLast ? $"★ {bench.DisplayName}" : bench.DisplayName;
        string hint = sealedBench
            ? "Sealed"
            : $"[{PlayerOptions.GetLabel(Shortcut.Benchwarp)}] / click / R3: Warp";

        var areaContent = new GUIContent(area);
        var nameContent = new GUIContent(name);
        var hintContent = new GUIContent(hint);
        // A bench named after its sub-zone (Bellhart, Dirtmouth) needs only one line.
        bool showArea = !string.Equals(area, bench.DisplayName, StringComparison.OrdinalIgnoreCase);
        Vector2 areaSize = showArea ? _areaStyle!.CalcSize(areaContent) : Vector2.zero;
        Vector2 nameSize = _nameStyle!.CalcSize(nameContent);
        Vector2 hintSize = _hintStyle!.CalcSize(hintContent);
        // Each line takes its style's own height, so larger fonts keep their descenders.
        float width = Mathf.Max(areaSize.x, Mathf.Max(nameSize.x, hintSize.x)) + 20f;
        float height = areaSize.y + nameSize.y + hintSize.y + 12f;

        // Above the bench, so the check tooltip below the pointer stays readable.
        float x = target.Screen.x - width * 0.5f;
        float y = (Screen.height - target.Screen.y) - RingSizePx - height;
        if (y < 8f) y = (Screen.height - target.Screen.y) + RingSizePx;
        x = Mathf.Clamp(x, 8f, Mathf.Max(8f, Screen.width - width - 8f));
        y = Mathf.Clamp(y, 8f, Mathf.Max(8f, Screen.height - height - 8f));

        GUI.Box(new Rect(x, y, width, height), GUIContent.none, UiTheme.CardStyle);
        float line = y + 6f;
        if (showArea) GUI.Label(new Rect(x + 10f, line, width - 20f, areaSize.y), areaContent, _areaStyle);
        line += areaSize.y;
        GUI.Label(new Rect(x + 10f, line, width - 20f, nameSize.y), nameContent, _nameStyle);
        line += nameSize.y;
        Color prev = _hintStyle.normal.textColor;
        if (sealedBench) _hintStyle.normal.textColor = UiTheme.DangerColor;
        GUI.Label(new Rect(x + 10f, line, width - 20f, hintSize.y), hintContent, _hintStyle);
        _hintStyle.normal.textColor = prev;
    }

    private static void DrawCentered(Texture2D tex, Vector2 screen, float size, Color color)
    {
        Color prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(new Rect(screen.x - size * 0.5f, Screen.height - screen.y - size * 0.5f, size, size), tex);
        GUI.color = prev;
    }

    private void EnsureStyles()
    {
        UiTheme.EnsureInitialized();
        _ringTex ??= MakeCircle(64, ring: true);
        _dotTex ??= MakeCircle(16, ring: false);

        Font? displayFont = UiTheme.DisplayBold;
        Font? bodyFont = UiTheme.BodyFont;
        if (_areaStyle != null && _appliedDisplayFont == displayFont && _appliedBodyFont == bodyFont)
            return;

        _appliedDisplayFont = displayFont;
        _appliedBodyFont = bodyFont;

        _areaStyle = new GUIStyle(GUI.skin.label)
        {
            font = displayFont,
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            wordWrap = false,
            normal = { textColor = UiTheme.GoldColor },
        };
        _nameStyle = new GUIStyle(GUI.skin.label)
        {
            font = displayFont,
            fontSize = 14,
            fontStyle = FontStyle.Bold,
            wordWrap = false,
            normal = { textColor = UiTheme.Ink },
        };
        _hintStyle = new GUIStyle(GUI.skin.label)
        {
            font = bodyFont,
            fontSize = UiTheme.BodySize(12),
            wordWrap = false,
            normal = { textColor = UiTheme.AccentColor() },
        };
    }

    private static Texture2D MakeCircle(int size, bool ring)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var pixels = new Color32[size * size];
        float r = size * 0.5f;
        float outer = r - 1f;
        float inner = ring ? outer - size * 0.12f : -1f;
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Sqrt((x + 0.5f - r) * (x + 0.5f - r) + (y + 0.5f - r) * (y + 0.5f - r));
                float a = Mathf.Clamp01(outer - d + 0.5f) * Mathf.Clamp01(d - inner + 0.5f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(pixels);
        tex.Apply();
        return tex;
    }

#if DEBUG
    // Development only: HKSS_DEV_MAP_BENCH_TEST=1 (or a game key) unlocks every map and records every catalogued bench
    // (plus the current respawn) once the game is ready, so the map picker can be checked on a test run.
    // Opening the map then logs where each bench landed on screen.
    private bool _devSeeded;
    private Vector2? _devAim;
    private float _devSeededAt;
    private bool _devOpened;
    private float _devOpenedAt = -1f;
    private float _devWarpAt = -1f;

    private void DevShot(string name, float delay)
    {
        string? dir = System.Environment.GetEnvironmentVariable("HKSS_DEV_SCREENSHOT_DIR");
        if (!string.IsNullOrWhiteSpace(dir)) StartCoroutine(DevShotRoutine(dir!, name, delay));
    }

    private System.Collections.IEnumerator DevShotRoutine(string dir, string name, float delay)
    {
        yield return new WaitForSecondsRealtime(delay);
        yield return new WaitForEndOfFrame();
        System.IO.Directory.CreateDirectory(dir);
        string path = System.IO.Path.Combine(dir, name + ".png");
        ScreenCapture.CaptureScreenshot(path);
        HkssPlugin.Log.LogInfo($"[dev] saved screenshot to {path} (scene {GameManager._instance?.GetSceneNameString()}, control {HeroController.SilentInstance?.CanInput()})");
    }
    private System.Collections.IEnumerator DevShotAfterWarp(string scene)
    {
        float giveUp = Time.unscaledTime + 30f;
        while (Time.unscaledTime < giveUp)
        {
            GameManager? gm = GameManager._instance;
            if (gm != null && gm.GetSceneNameString() == scene && !gm.IsInSceneTransition) break;
            yield return null;
        }
        var markers = new List<string>();
        foreach (RespawnMarker marker in UnityEngine.Object.FindObjectsByType<RespawnMarker>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            markers.Add(marker.name);
        HkssPlugin.Log.LogInfo($"[dev] respawn markers in {scene}: {string.Join(", ", markers)}");
        yield return DevShotRoutine(System.Environment.GetEnvironmentVariable("HKSS_DEV_SCREENSHOT_DIR") ?? ".", "after-warp", 4f);
        for (int i = 0; i < 10; i++)
        {
            bool ok = TravelGuard.CanLeave(out string why);
            var h = HeroController.SilentInstance;
            if (i == 3)
                foreach (PlayMakerFSM f in UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None))
                    if (f.FsmName == "Bench Control") { HkssPlugin.Log.LogInfo($"[dev] bench {f.gameObject.name} in {f.ActiveStateName}, sending GET UP"); f.SendEvent("GET UP"); }
            HkssPlugin.Log.LogInfo($"[dev] after warp +{i * 2}s: canLeave {ok} ({why}), input {h?.CanInput()}, disablePause {PlayerData.instance?.disablePause}, timeScale {Time.timeScale}, warping {Benchwarp.Instance?.IsWarping}");
            yield return new WaitForSecondsRealtime(2f);
        }
        yield return DevReopenAfterWarp();
    }

    private bool _devGraphDumped;
    private bool _devCornersShot;

    // Pans to two opposite corners as far as the game allows, to show the crosshair reaches the edges.
    private System.Collections.IEnumerator DevCornerShots()
    {
#if HOLLOW_KNIGHT
        GameMap? map = GameManager.instance?.gameMap?.GetComponent<GameMap>();
#else
        CheckMapMarkerManager.TryGetOpenMapView(out GameMap map, out _, out _);
#endif
        if (map == null) yield break;
        yield return new WaitForSecondsRealtime(3f); // past the opening zoom
        Transform t = map.transform;
        Vector3 start = t.localPosition;
        {
            var where = new List<string>();
            if (TryGetView(out Camera cam, out _, out _, out _, out _))
                foreach (Target target in _targets)
                    if (target.Anchor != null) where.Add($"{target.Bench.DisplayName}@{(Vector2)cam.WorldToScreenPoint(target.Anchor.position)}");
            HkssPlugin.Log.LogInfo($"[dev] corner start: map at {t.localPosition} scale {t.localScale}; {string.Join(", ", where)}");
        }
        foreach (float sign in new[] { 1f, -1f })
        {
            yield return new WaitForSecondsRealtime(0.6f);
#if HOLLOW_KNIGHT
            t.position = new Vector3(sign > 0 ? map.panMaxX : map.panMinX, sign > 0 ? map.panMaxY : map.panMinY, t.position.z);
#else
            t.localPosition = new Vector3(sign * 1000f, sign * 1000f, start.z);
            map.KeepWithinBounds(t.localScale);
#endif
            yield return null;
            var where = new List<string>();
            if (TryGetView(out Camera cam, out _, out _, out _, out _))
                foreach (Target target in _targets)
                    if (target.Anchor != null) where.Add($"{target.Bench.DisplayName}@{(Vector2)cam.WorldToScreenPoint(target.Anchor.position)}");
            HkssPlugin.Log.LogInfo($"[dev] corner {sign}: map at {t.localPosition} (world {t.position}); {string.Join(", ", where)}");
            DevShot(sign > 0 ? "corner-bottom-left" : "corner-top-right", 1.5f);
            yield return new WaitForSecondsRealtime(2f);
        }
        t.localPosition = start;
    }

    // Logs every inventory state machine and its active state; the first call also logs the map ones' graphs.
    private void DevDumpFsms(string tag)
    {
        Transform? root = GameManager._instance?.inventoryFSM?.transform;
        while (root != null && root.parent != null && root.parent.GetComponent<Camera>() == null) root = root.parent;
        if (root == null) return;
        var lines = new List<string>();
        foreach (PlayMakerFSM fsm in root.GetComponentsInChildren<PlayMakerFSM>(true))
        {
            string path = fsm.gameObject.name;
            for (Transform t = fsm.transform.parent; t != null && t != root.parent; t = t.parent) path = t.name + "/" + path;
            bool mapRelated = path.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0 || fsm.FsmName.IndexOf("Map", StringComparison.OrdinalIgnoreCase) >= 0;
            if (!mapRelated && fsm != GameManager._instance!.inventoryFSM) continue;
            lines.Add($"{path} [{fsm.FsmName}] active={fsm.gameObject.activeInHierarchy} state={fsm.ActiveStateName}");
            var bools = new List<string>();
            foreach (var b in fsm.FsmVariables.BoolVariables) bools.Add($"{b.Name}={b.Value}");
            if (bools.Count > 0) lines.Add($"    BOOLS: {string.Join(", ", bools)}");
            if (_devGraphDumped) continue;
            var globals = new List<string>();
            foreach (var t in fsm.FsmGlobalTransitions) globals.Add($"{t.EventName}->{t.ToState}");
            lines.Add($"    GLOBAL: {string.Join(", ", globals)}");
            foreach (var st in fsm.FsmStates)
            {
                var tr = new List<string>();
                foreach (var t in st.Transitions) tr.Add($"{t.EventName}->{t.ToState}");
                var acts = new List<string>();
                foreach (var a in st.Actions) acts.Add(DescribeAction(a));
                lines.Add($"    {st.Name}: {string.Join(", ", tr)} | {string.Join(",", acts)}");
            }
        }
        _devGraphDumped = true;
#if HOLLOW_KNIGHT
        lines.Add($"worldMapOpen={HkCheckMap.IsWorldMapOpen}");
#endif
        HkssPlugin.Log.LogInfo($"[dev] fsm dump ({tag}):" + System.Environment.NewLine + string.Join(System.Environment.NewLine, lines));
    }

    private static void DevDumpBench()
    {
        var lines = new List<string>();
        foreach (PlayMakerFSM fsm in UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(FindObjectsSortMode.None))
        {
            if (fsm.FsmName != "Bench Control") continue;
            lines.Add($"{fsm.gameObject.name} state={fsm.ActiveStateName}");
            foreach (var st in fsm.FsmStates)
            {
                var tr = new List<string>();
                foreach (var t in st.Transitions) tr.Add($"{t.EventName}->{t.ToState}");
                var acts = new List<string>();
                foreach (var a in st.Actions) acts.Add(DescribeAction(a));
                lines.Add($"    {st.Name}: {string.Join(", ", tr)} | {string.Join(",", acts)}");
            }
        }
        HkssPlugin.Log.LogInfo("[dev] bench dump:" + System.Environment.NewLine + string.Join(System.Environment.NewLine, lines));
    }

    private static string DescribeAction(HutongGames.PlayMaker.FsmStateAction a)
    {
        string name = a.GetType().Name;
        if (name is not ("SetFsmBool" or "BoolTest" or "SetBoolValue" or "GetFsmBool" or "SetPlayerDataBool" or "CallMethodProper" or "SendEventByName" or "SendMessage")) return name;
        var parts = new List<string>();
        foreach (var f in a.GetType().GetFields())
        {
            object? v = f.GetValue(a);
            string text = v switch
            {
                HutongGames.PlayMaker.FsmBool b => b.UseVariable ? "$" + b.Name + "=" + b.Value : b.Value.ToString(),
                HutongGames.PlayMaker.FsmString str => str.Value,
                HutongGames.PlayMaker.FsmEvent ev => ev.Name,
                HutongGames.PlayMaker.FsmEventTarget et => et.target.ToString(),
                HutongGames.PlayMaker.FsmOwnerDefault o => o.OwnerOption == HutongGames.PlayMaker.OwnerDefaultOption.UseOwner ? "owner" : o.GameObject.Value?.name ?? "?",
                HutongGames.PlayMaker.FsmGameObject g => g.Value?.name ?? g.Name,
                _ => "",
            };
            if (text.Length > 0) parts.Add($"{f.Name}:{text}");
        }
        return $"{name}({string.Join(" ", parts)})";
    }

    private static bool MapOpenFlag()
    {
#if HOLLOW_KNIGHT
        return HkCheckMap.IsWorldMapOpen;
#else
        return false;
#endif
    }

    private System.Collections.IEnumerator DevReopenAfterWarp()
    {
        yield return new WaitForSecondsRealtime(3f);
        DevDumpFsms("after warp");
        string? openEvent = System.Environment.GetEnvironmentVariable("HKSS_DEV_MAP_BENCH_OPEN");
        if (string.IsNullOrEmpty(openEvent)) yield break;
        // Opens the inventory the usual way (the button), not through the map shortcut.
        GameManager._instance?.inventoryFSM?.SendEvent("BUTTON PRESSED");
        yield return new WaitForSecondsRealtime(2.5f);
        DevDumpFsms("reopened");
        DevShot("reopened", 0f);
        yield return DevCloseLikePlayer("reopened");
    }

    // Presses cancel on the world map, then close on the inventory, as the player would.
    private System.Collections.IEnumerator DevCloseLikePlayer(string tag)
    {
        PlayMakerFSM? world = null;
        foreach (PlayMakerFSM f in GameManager._instance!.inventoryFSM.GetComponentsInChildren<PlayMakerFSM>(true))
            if (f.FsmName == "UI Control" && f.gameObject.name == "World Map") world = f;
        PlayMakerFSM inv = GameManager._instance!.inventoryFSM;
        world?.SendEvent("UI CANCEL");
        for (int i = 0; i < 8; i++)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            HkssPlugin.Log.LogInfo($"[dev] close ({tag}) +{(i + 1) * 0.5f:0.0}s: world {world?.ActiveStateName}, inventory {inv.ActiveStateName}, worldMapOpen {MapOpenFlag()}");
        }
        inv.SendEvent("CLOSE");
        for (int i = 0; i < 6; i++)
        {
            yield return new WaitForSecondsRealtime(0.5f);
            HkssPlugin.Log.LogInfo($"[dev] close ({tag}) after CLOSE +{(i + 1) * 0.5f:0.0}s: world {world?.ActiveStateName}, inventory {inv.ActiveStateName}, control {HeroController.SilentInstance?.CanInput()}");
        }
        DevShot("closed-" + tag.Replace(' ', '-'), 0f);
    }

    private int _devLoggedFor = -1;

    private void LateUpdate()
    {
        string? mode = System.Environment.GetEnvironmentVariable("HKSS_DEV_MAP_BENCH_TEST");
        if (mode != "1" && mode != HkssPlugin.ThisGame.Key()) return;
        Benchwarp? benchwarp = Benchwarp.Instance;
        PlayerData? pd = PlayerData.instance;
        if (benchwarp == null || pd == null || !AutoLoad.IsReady) return;

        if (!_devSeeded)
        {
            _devSeeded = true;
            _devSeededAt = Time.unscaledTime;
            foreach (var field in typeof(PlayerData).GetFields())
            {
                if (field.FieldType != typeof(bool)) continue;
                string n = field.Name;
                bool mapFlag = n is "hasMap" or "hasQuill" or "mapAllRooms"
                    || (n.StartsWith("map", StringComparison.Ordinal) && n.Length > 3 && char.IsUpper(n[3]))
                    || (n.StartsWith("Has", StringComparison.Ordinal) && n.EndsWith("Map", StringComparison.Ordinal));
                if (mapFlag) field.SetValue(pd, true);
            }
            var seeds = new List<BenchEntry>();
            foreach (string scene in BenchCatalog.KnownScenes(HkssPlugin.ThisGame))
                seeds.Add(new BenchEntry { SceneName = scene, MarkerName = "RestBench", RespawnType = 1 });
            if (!string.IsNullOrWhiteSpace(pd.respawnScene) && !string.IsNullOrWhiteSpace(pd.respawnMarkerName))
                seeds.Add(new BenchEntry { SceneName = pd.respawnScene, MarkerName = pd.respawnMarkerName, RespawnType = pd.respawnType });
            int added = benchwarp.MergeExternalBenches(seeds);
            HkssPlugin.Log.LogInfo($"[dev] map bench test: maps unlocked, {added} bench(es) seeded.");
            if (GameManager._instance?.inventoryFSM is PlayMakerFSM inv)
            {
                var names = new List<string>();
                foreach (var ev in inv.FsmEvents) names.Add(ev.Name);
                HkssPlugin.Log.LogInfo($"[dev] inventory events: {string.Join(", ", names)}");
            }
        }

        // HKSS_DEV_MAP_BENCH_OPEN=<event> sends that inventory event once, a few seconds after seeding.
        string? openEvent = System.Environment.GetEnvironmentVariable("HKSS_DEV_MAP_BENCH_OPEN");
        if (!TravelGuard.CanLeave(out _)) _devSeededAt = Time.unscaledTime;
        if (!string.IsNullOrEmpty(openEvent) && !_devOpened && Time.unscaledTime > _devSeededAt + 3f)
        {
            _devOpened = true;
            foreach (string ev in openEvent!.Split(','))
                GameManager._instance?.inventoryFSM?.SendEvent(ev.Trim());
            HkssPlugin.Log.LogInfo($"[dev] map bench test: sent {openEvent}; state {GameManager._instance?.inventoryFSM?.ActiveStateName}.");
        }

        // Once the map has been open a moment, aim at the bench nearest the centre, then warp to it.
        if (!_viewOpen)
        {
            _devOpenedAt = -1f;
            _devAim = null;
        }
        else if (_devOpenedAt < 0f)
        {
            _devOpenedAt = Time.unscaledTime;
            if (!_devCornersShot)
            {
                _devCornersShot = true;
                StartCoroutine(DevCornerShots());
            }
        }
        else if (_devAim == null && Time.unscaledTime - _devOpenedAt > 11f)
        {
            Target? pick = null;
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            foreach (Target t in _targets)
                if (System.Environment.GetEnvironmentVariable("HKSS_DEV_MAP_BENCH_TARGET") is string want && want.Length > 0)
                {
                    if (t.Bench.SceneName == want) pick = t;
                }
                else if (t.OnScreen && t.Bench.SceneName != GameManager._instance?.GetSceneNameString()
                    // Seeds use the usual bench marker; Bellway stations only get theirs once unlocked.
                    && !t.Bench.SceneName.StartsWith("Bellway", StringComparison.Ordinal) && (pick == null || (t.Screen - centre).sqrMagnitude < (pick.Screen - centre).sqrMagnitude)) pick = t;
            if (pick != null)
            {
                _devAim = pick.Screen;
                _devWarpAt = Time.unscaledTime + 4f;
                HkssPlugin.Log.LogInfo($"[dev] map bench test: aiming at {pick.Bench.AreaName} / {pick.Bench.DisplayName}.");
                DevShot("map-aim", 1.5f);
                DevDumpFsms("map open");
            }
        }
        else if (_devAim != null && _devWarpAt > 0f && Time.unscaledTime > _devWarpAt)
        {
            _devWarpAt = -1f;
            string? wantScene = System.Environment.GetEnvironmentVariable("HKSS_DEV_MAP_BENCH_TARGET");
            BenchEntry? target = string.IsNullOrEmpty(wantScene) ? Hovered : _targets.Find(t => t.Bench.SceneName == wantScene)?.Bench;
            bool started = target != null && benchwarp.TryWarpFromMap(target);
            HkssPlugin.Log.LogInfo($"[dev] map bench test: warp to {target?.SceneName ?? "nothing"} started={started}.");
            if (started) StartCoroutine(DevShotAfterWarp(target!.SceneName));
        }

        if (_viewOpen && _devLoggedFor != Time.frameCount / 120 && _targets.Count > 0)
        {
            _devLoggedFor = Time.frameCount / 120;
            int onScreen = 0;
            foreach (Target t in _targets) if (t.OnScreen) onScreen++;
            HkssPlugin.Log.LogInfo($"[dev] map bench test: {_targets.Count} placed, {onScreen} on screen, pointer {_pointer}, hovered {Hovered?.SceneName ?? "none"}.");
            foreach (Target t in _targets)
                if (t.OnScreen) HkssPlugin.Log.LogInfo($"[dev]   {t.Bench.AreaName} / {t.Bench.DisplayName} at {t.Screen} via {t.Anchor.name}");
        }
    }
#endif

#if HOLLOW_KNIGHT
    private static bool TryGetView(out Camera camera, out Vector2 pointer, out bool usingMouse, out Rect viewport, out UnityEngine.Object mapKey)
    {
        camera = GameCameras.instance?.hudCamera!;
        pointer = HkCheckMapOverlay.Pointer;
        usingMouse = HkCheckMapOverlay.UsingMousePointer;
        // Inside the inventory's ornamental frame, clear of the check-map bar at the bottom.
        viewport = new Rect(Screen.width * 0.06f, Screen.height * 0.12f, Screen.width * 0.88f, Screen.height * 0.74f);
        mapKey = GameManager.instance?.gameMap!;
        return HkCheckMap.IsWorldMapOpen && camera != null && camera.isActiveAndEnabled && mapKey != null;
    }

    private static Transform? FindAnchor(BenchEntry bench)
    {
        if (!HkCheckMap.TryGetMapRoom(bench.SceneName, out Transform room)) return null;
        // The game's own bench pin sits where the bench is; it exists even before Bench Pins are bought.
        return room.name.Equals(bench.SceneName, StringComparison.OrdinalIgnoreCase)
            ? FindChild(room, "pin_bench") ?? room
            : room;
    }

#elif SILKSONG
    private static Dictionary<string, GameMapScene>? _scenes;
    private static GameMap? _scenesFor;

    private static bool TryGetView(out Camera camera, out Vector2 pointer, out bool usingMouse, out Rect viewport, out UnityEngine.Object mapKey)
    {
        usingMouse = false;
        viewport = default;
        mapKey = null!;
        if (!CheckMapMarkerManager.TryGetOpenMapView(out GameMap map, out camera, out pointer)) return false;
        // Inside the map's ornamental frame: pins scrolled past it stay hidden.
        Rect full = camera.pixelRect;
        viewport = new Rect(full.x + full.width * 0.07f, full.y + full.height * 0.1f, full.width * 0.86f, full.height * 0.78f);
        mapKey = map;
        return true;
    }

    private static Transform? FindAnchor(BenchEntry bench)
    {
        if (!CheckMapMarkerManager.TryGetOpenMapView(out GameMap map, out _, out _)) return null;
        return FindAnchor(map, bench);
    }

    /// <summary>Where each discovered bench sits on this map, so its panning can reach them all.</summary>
    internal static IEnumerable<Transform> BenchAnchors(GameMap map)
    {
        BenchStore? store = Benchwarp.Instance?.Store;
        if (store == null || map == null) yield break;
        foreach (BenchEntry bench in store.Discovered)
            if (FindAnchor(map, bench) is Transform anchor) yield return anchor;
    }

    private static Transform? FindAnchor(GameMap map, BenchEntry bench)
    {
        if (_scenes == null || _scenesFor != map)
        {
            _scenes = new Dictionary<string, GameMapScene>(StringComparer.OrdinalIgnoreCase);
            foreach (GameMapScene scene in map.GetComponentsInChildren<GameMapScene>(true))
            {
                if (scene != null && !string.IsNullOrEmpty(scene.Name) && !_scenes.ContainsKey(scene.Name))
                    _scenes[scene.Name] = scene;
            }
            _scenesFor = map;
        }
        if (!_scenes.TryGetValue(bench.SceneName, out GameMapScene? room) || room == null) return null;
        // The game's own "Bench Pin" (also "Bench Pin Toll", "Bench Pin Bellshrine"...) sits where the bench is.
        return FindChildPrefix(room.transform, "Bench Pin") ?? room.transform;
    }


    private static Transform? FindChildPrefix(Transform root, string prefix)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != root && child.name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return child;
        }
        return null;
    }
#endif

    private static Transform? FindChild(Transform root, string name)
    {
        foreach (Transform child in root.GetComponentsInChildren<Transform>(true))
        {
            if (child != root && child.name.Equals(name, StringComparison.OrdinalIgnoreCase)) return child;
        }
        return null;
    }
}
