using UnityEngine;

namespace HKSS.Silksong;

/// <summary>
/// A glint that sweeps across the Bilewater statue now and then, the way the game's metal props
/// shine (<c>ShineAnimSequence</c>): a few prepared frames swapped in quickly, then a random pause.
/// The game's frames are hand-drawn; these are made from the statue art when it loads, lighting
/// the painted surface just inside its ink outline and its highlights with a warm, slanted band that
/// moves from left to right. The ink itself stays black, so the glint reads as light on the stone
/// rather than a halo.
/// </summary>
internal sealed class StatueShine : MonoBehaviour
{
    private const int FrameCount = 6;
    private const float FrameTime = 1f / 18f;
    private const float MinDelay = 2f;
    private const float MaxDelay = 4f;

    // Tuned on a 380 px wide drawing; scaled for larger files.
    private const float RimWidth = 12f;
    private const float RimSoftness = 2.5f;
    // Pixels darker than InkLevel are ink and take no light; full light from InkLevel + InkFade.
    private const float InkLevel = 0.03f;
    private const float InkFade = 0.12f;
    private const float Slant = 0.45f;
    private const float BandWidth = 0.09f;
    private const float Brightness = 0.85f;
    private static readonly Vector3 Warm = new Vector3(1f, 0.78f, 0.5f);

    /// <summary>The plain statue, then the shine frames in order.</summary>
    internal Sprite[] Frames = System.Array.Empty<Sprite>();

    private SpriteRenderer? _renderer;
    private float _wait;
    private int _frame;
    private float _frameTimer;
#if DEBUG
    private int _devHold = -1;
#endif

    private void Awake()
    {
        _renderer = GetComponent<SpriteRenderer>();
        _wait = Random.Range(MinDelay, MaxDelay);
    }

    private void Update()
    {
        if (_renderer == null || Frames.Length < 2) return;
#if DEBUG
        if (_devHold >= 0) return;
#endif
        if (_frame == 0)
        {
            _wait -= Time.deltaTime;
            if (_wait > 0f) return;
            _frame = 1;
            _frameTimer = FrameTime;
            _renderer.sprite = Frames[1];
            return;
        }

        _frameTimer -= Time.deltaTime;
        if (_frameTimer > 0f) return;
        _frameTimer += FrameTime;
        _frame++;
        if (_frame >= Frames.Length)
        {
            _frame = 0;
            _wait = Random.Range(MinDelay, MaxDelay);
        }
        _renderer.sprite = Frames[_frame];
    }

#if DEBUG
    /// <summary>Development only: show one frame and stop the animation, or resume with -1.</summary>
    internal void DevHold(int frame)
    {
        _devHold = frame;
        if (_renderer != null) _renderer.sprite = Frames[frame < 0 ? 0 : frame];
        _frame = 0;
        _wait = Random.Range(MinDelay, MaxDelay);
    }
#endif

    /// <summary>Builds the shine frames from the statue's pixels (rows from the bottom).</summary>
    internal static Color32[][] BuildFrames(Color32[] art, int w, int h)
    {
        float k = w / 380f;
        float[] light = LightMask(art, w, h, k);

        Color32[][] frames = new Color32[FrameCount][];
        for (int f = 0; f < FrameCount; f++)
        {
            // The band enters on the left, is brightest mid-statue and fades out on the right.
            float t = f / (float)(FrameCount - 1);
            float centre = 0.17f + 0.54f * t;
            float strength = 0.55f + 0.45f * Mathf.Sin(Mathf.PI * t);
            Color32[] px = new Color32[art.Length];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    Color32 c = art[i];
                    float lit = light[i];
                    if (lit <= 0f) { px[i] = c; continue; }
                    float u = (x + y * Slant) / (w + h * Slant);
                    float d = (u - centre) / BandWidth;
                    float add = lit * Mathf.Exp(-d * d) * strength * Brightness * 255f;
                    px[i] = new Color32(
                        (byte)Mathf.Min(255f, c.r + add * Warm.x),
                        (byte)Mathf.Min(255f, c.g + add * Warm.y),
                        (byte)Mathf.Min(255f, c.b + add * Warm.z),
                        c.a);
                }
            }
            frames[f] = px;
        }
        return frames;
    }

    // How much each pixel catches the light: the painted surface along the edge (not the ink
    // outline), plus the painted highlights, never the transparent surroundings.
    private static float[] LightMask(Color32[] art, int w, int h, float k)
    {
        int n = art.Length;
        float[] solid = new float[n];
        for (int i = 0; i < n; i++) solid[i] = art[i].a > 127 ? 1f : 0f;

        int r = Mathf.Max(1, Mathf.RoundToInt(RimWidth * k));
        float[] inner = MinFilter(MinFilter(solid, w, h, r, 1, 0), w, h, r, 0, 1);
        float[] rim = new float[n];
        for (int i = 0; i < n; i++) rim[i] = solid[i] - inner[i];
        rim = Blur(rim, w, h, RimSoftness * k);

        float[] mask = new float[n];
        for (int i = 0; i < n; i++)
        {
            Color32 c = art[i];
            float lum = (c.r + c.g + c.b) / (3f * 255f);
            float hi = Mathf.Pow(Mathf.Clamp01((lum - 0.18f) / 0.35f), 1.5f);
            float surface = Mathf.Clamp01((lum - InkLevel) / InkFade);
            mask[i] = Mathf.Clamp01(rim[i] * surface + hi * 0.55f) * (c.a / 255f);
        }
        return mask;
    }

    private static float[] MinFilter(float[] src, int w, int h, int r, int dx, int dy)
    {
        float[] dst = new float[src.Length];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float m = 1f;
                for (int o = -r; o <= r && m > 0f; o++)
                {
                    int sx = x + o * dx, sy = y + o * dy;
                    // Outside the canvas counts as empty, so edges touching it still get a rim.
                    m = sx < 0 || sy < 0 || sx >= w || sy >= h ? 0f : Mathf.Min(m, src[sy * w + sx]);
                }
                dst[y * w + x] = m;
            }
        }
        return dst;
    }

    private static float[] Blur(float[] src, int w, int h, float sigma)
    {
        int r = Mathf.CeilToInt(sigma * 3f);
        float[] kernel = new float[2 * r + 1];
        float sum = 0f;
        for (int i = -r; i <= r; i++) sum += kernel[i + r] = Mathf.Exp(-(i * i) / (2f * sigma * sigma));
        for (int i = 0; i < kernel.Length; i++) kernel[i] /= sum;
        return Convolve(Convolve(src, w, h, kernel, 1, 0), w, h, kernel, 0, 1);
    }

    private static float[] Convolve(float[] src, int w, int h, float[] kernel, int dx, int dy)
    {
        int r = kernel.Length / 2;
        float[] dst = new float[src.Length];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
            {
                float v = 0f;
                for (int o = -r; o <= r; o++)
                {
                    int sx = Mathf.Clamp(x + o * dx, 0, w - 1), sy = Mathf.Clamp(y + o * dy, 0, h - 1);
                    v += src[sy * w + sx] * kernel[o + r];
                }
                dst[y * w + x] = v;
            }
        }
        return dst;
    }
}
