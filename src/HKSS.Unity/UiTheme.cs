using System;
using UnityEngine;

namespace HKSS.Unity;

/// <summary>
/// Shared native-styled design system for in-game overlays in both Hollow Knight and Silksong.
/// Uses the games' own fonts (TrajanPro / Perpetua) and procedural 9-slice obsidian-and-ivory
/// textures, ornamental rules, and diamond toggles so every mod overlay feels native to the games.
/// </summary>
internal static class UiTheme
{
    // Core palette (matches HKSS game-menu identity: Hallownest soul blue + Pharloom silk ember + bone ivory)
    internal static readonly Color Ink = new(0.925f, 0.910f, 0.882f, 1f);
    internal static readonly Color DimInk = new(0.68f, 0.67f, 0.65f, 1f);
    internal static readonly Color MutedInk = new(0.54f, 0.54f, 0.56f, 1f);

    internal static readonly Color HkColor = new(0.62f, 0.78f, 0.96f, 1f);
    internal static readonly Color HkDeep = new(0.14f, 0.25f, 0.44f, 0.94f);
    internal static readonly Color SsColor = new(0.92f, 0.44f, 0.40f, 1f);
    internal static readonly Color SsDeep = new(0.38f, 0.11f, 0.10f, 0.94f);

    internal static readonly Color GoldColor = new(0.92f, 0.82f, 0.48f, 1f);
    internal static readonly Color SuccessColor = new(0.46f, 0.86f, 0.60f, 1f);
    internal static readonly Color DangerColor = new(0.93f, 0.38f, 0.36f, 1f);
    internal static readonly Color UsefulColor = new(0.45f, 0.82f, 0.96f, 1f);

    internal static Color AccentColor()
    {
#if HOLLOW_KNIGHT
        return HkColor;
#elif SILKSONG
        return SsColor;
#endif
    }

    internal static Color CrossGameAccentColor()
    {
#if HOLLOW_KNIGHT
        return SsColor;
#elif SILKSONG
        return HkColor;
#endif
    }

    internal static Color DeepAccentColor()
    {
#if HOLLOW_KNIGHT
        return HkDeep;
#elif SILKSONG
        return SsDeep;
#endif
    }

    // Native game fonts discovered lazily from loaded Unity assets
    private static Font? _displayBold;
    private static Font? _displayRegular;
    private static Font? _bodyFont;
    private static float _nextFontScan;
    private static bool _bodyIsPerpetua;

    internal static Font? DisplayBold => _displayBold ?? _displayRegular;
    internal static Font? DisplayRegular => _displayRegular ?? _displayBold;
    internal static Font? BodyFont => _bodyFont ?? _displayRegular;

    /// <summary>Perpetua has a smaller optical x-height than Arial; bump body sizes slightly when using it.</summary>
    internal static int BodySize(int baseSize) => _bodyIsPerpetua ? baseSize + 2 : baseSize;

    // Procedural textures (cached for process lifetime with HideAndDontSave)
    private static bool _texturesReady;
    private static Texture2D? _whiteTex;
    private static Texture2D? _panelBg;
    private static Texture2D? _cardBg;
    private static Texture2D? _toastBg;
    private static Texture2D? _steelSoulCardBg;
    private static Texture2D? _scrimTex;
    private static Texture2D? _btnNormalBg;
    private static Texture2D? _btnHoverBg;
    private static Texture2D? _btnActiveBg;
    private static Texture2D? _btnSelectedBg;
    private static Texture2D? _btnSelectedHoverBg;
    private static Texture2D? _btnDangerBg;
    private static Texture2D? _btnDangerHoverBg;
    private static Texture2D? _inputBg;
    private static Texture2D? _inputFocusBg;
    private static Texture2D? _scrollTrackBg;
    private static Texture2D? _scrollThumbBg;
    private static Texture2D? _scrollThumbHoverBg;
    private static Texture2D? _diamondEmpty;
    private static Texture2D? _diamondFilled;
    private static Texture2D? _diamondSmall;
    private static Texture2D? _ruleTex;
    private static Texture2D? _subtleRuleTex;
    private static Texture2D? _insetBg;

    internal static Texture2D WhiteTex
    {
        get
        {
            EnsureInitialized();
            return _whiteTex!;
        }
    }

    // Shared GUIStyles
    private static bool _stylesReady;
    private static GUIStyle _panelStyle = null!;
    private static GUIStyle _cardStyle = null!;
    private static GUIStyle _windowStyle = null!;
    private static GUIStyle _badgeStyle = null!;
    private static GUIStyle _toastStyle = null!;
    private static GUIStyle _titleStyle = null!;
    private static GUIStyle _subtitleStyle = null!;
    private static GUIStyle _sectionStyle = null!;
    private static GUIStyle _bodyStyle = null!;
    private static GUIStyle _bodyNoWrapStyle = null!;
    private static GUIStyle _dimStyle = null!;
    private static GUIStyle _smallStyle = null!;
    private static GUIStyle _rightBodyStyle = null!;
    private static GUIStyle _buttonStyle = null!;
    private static GUIStyle _primaryButtonStyle = null!;
    private static GUIStyle _dangerButtonStyle = null!;
    private static GUIStyle _tabStyle = null!;
    private static GUIStyle _tabActiveStyle = null!;
    private static GUIStyle _textFieldStyle = null!;
    private static GUIStyle _toggleRowStyle = null!;
    private static GUIStyle _insetBoxStyle = null!;
    private static GUIStyle _scrollTrackStyle = null!;
    private static GUIStyle _scrollThumbStyle = null!;
    private static GUIStyle _emptyStyle = null!;
    private static GUIStyle _steelSoulCardStyle = null!;
    private static GUIStyle _scrimStyle = null!;

    internal static GUIStyle PanelStyle { get { EnsureInitialized(); return _panelStyle; } }
    internal static GUIStyle CardStyle { get { EnsureInitialized(); return _cardStyle; } }
    internal static GUIStyle WindowStyle { get { EnsureInitialized(); return _windowStyle; } }
    internal static GUIStyle BadgeStyle { get { EnsureInitialized(); return _badgeStyle; } }
    internal static GUIStyle ToastStyle { get { EnsureInitialized(); return _toastStyle; } }
    internal static GUIStyle TitleStyle { get { EnsureInitialized(); return _titleStyle; } }
    internal static GUIStyle SubtitleStyle { get { EnsureInitialized(); return _subtitleStyle; } }
    internal static GUIStyle SectionStyle { get { EnsureInitialized(); return _sectionStyle; } }
    internal static GUIStyle BodyStyle { get { EnsureInitialized(); return _bodyStyle; } }
    internal static GUIStyle BodyNoWrapStyle { get { EnsureInitialized(); return _bodyNoWrapStyle; } }
    internal static GUIStyle DimStyle { get { EnsureInitialized(); return _dimStyle; } }
    internal static GUIStyle SmallStyle { get { EnsureInitialized(); return _smallStyle; } }
    internal static GUIStyle RightBodyStyle { get { EnsureInitialized(); return _rightBodyStyle; } }
    internal static GUIStyle ButtonStyle { get { EnsureInitialized(); return _buttonStyle; } }
    internal static GUIStyle PrimaryButtonStyle { get { EnsureInitialized(); return _primaryButtonStyle; } }
    internal static GUIStyle DangerButtonStyle { get { EnsureInitialized(); return _dangerButtonStyle; } }
    internal static GUIStyle TabStyle { get { EnsureInitialized(); return _tabStyle; } }
    internal static GUIStyle TabActiveStyle { get { EnsureInitialized(); return _tabActiveStyle; } }
    internal static GUIStyle TextFieldStyle { get { EnsureInitialized(); return _textFieldStyle; } }
    internal static GUIStyle InsetBoxStyle { get { EnsureInitialized(); return _insetBoxStyle; } }
    internal static GUIStyle SteelSoulCardStyle { get { EnsureInitialized(); return _steelSoulCardStyle; } }
    internal static GUIStyle ScrimStyle { get { EnsureInitialized(); return _scrimStyle; } }

    internal static void EnsureInitialized()
    {
        if (!_texturesReady) BuildTextures();
        bool fontsChanged = RefreshFontsIfNeeded();
        if (!_stylesReady)
        {
            BuildStyles();
            _stylesReady = true;
        }
        else if (fontsChanged)
        {
            ApplyFontsToStyles();
        }
    }

    private static bool RefreshFontsIfNeeded()
    {
        if (_displayBold != null && _displayRegular != null && _bodyFont != null)
            return false;
        if (Time.unscaledTime < _nextFontScan)
            return false;
        _nextFontScan = Time.unscaledTime + 2f;

        Font? prevBold = _displayBold;
        Font? prevReg = _displayRegular;
        Font? prevBody = _bodyFont;

        Font? fallbackSans = null;
        foreach (Font f in Resources.FindObjectsOfTypeAll<Font>())
        {
            if (f == null || string.IsNullOrEmpty(f.name)) continue;
            string n = f.name;
            if (_displayBold == null && n.Equals("TrajanPro-Bold", StringComparison.OrdinalIgnoreCase))
                _displayBold = f;
            else if (_displayRegular == null && n.Equals("TrajanPro-Regular", StringComparison.OrdinalIgnoreCase))
                _displayRegular = f;
            else if (_bodyFont == null && n.Equals("Perpetua", StringComparison.OrdinalIgnoreCase))
            {
                _bodyFont = f;
                _bodyIsPerpetua = true;
            }
            else if (fallbackSans == null && (n.Equals("NotInter-Regular", StringComparison.OrdinalIgnoreCase)
                || n.Equals("NotoSans-Regular", StringComparison.OrdinalIgnoreCase)))
                fallbackSans = f;
        }

        if (_bodyFont == null && fallbackSans != null)
        {
            _bodyFont = fallbackSans;
            _bodyIsPerpetua = false;
        }

        return _displayBold != prevBold || _displayRegular != prevReg || _bodyFont != prevBody;
    }

    private static void BuildTextures()
    {
        _texturesReady = true;
        Color accent = AccentColor();
        Color deep = DeepAccentColor();

        _whiteTex = MakeSolidTexture(Color.white);
        _scrimTex = MakeSolidTexture(new Color(0.015f, 0.015f, 0.025f, 0.88f));

        // Framed obsidian panel with pale-ivory hairline border and corner accent ticks
        _panelBg = MakeFramedTexture(
            32, 32,
            topFill: new Color(0.055f, 0.062f, 0.095f, 0.95f),
            bottomFill: new Color(0.028f, 0.032f, 0.052f, 0.96f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.36f),
            innerBorder: new Color(0f, 0f, 0f, 0.55f),
            cornerAccent: new Color(accent.r, accent.g, accent.b, 0.72f),
            cornerLen: 5);

        // Translucent dark-ink card (tooltips, compass, recent items, badge)
        _cardBg = MakeFramedTexture(
            24, 24,
            topFill: new Color(0.045f, 0.052f, 0.080f, 0.91f),
            bottomFill: new Color(0.025f, 0.028f, 0.045f, 0.93f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.30f),
            innerBorder: new Color(0f, 0f, 0f, 0.45f),
            cornerAccent: new Color(accent.r, accent.g, accent.b, 0.50f),
            cornerLen: 3);

        // Toast card
        _toastBg = MakeFramedTexture(
            24, 24,
            topFill: new Color(0.045f, 0.050f, 0.078f, 0.90f),
            bottomFill: new Color(0.028f, 0.031f, 0.048f, 0.92f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.28f),
            innerBorder: new Color(0f, 0f, 0f, 0.40f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        // Double Steel Soul defeat plaque
        _steelSoulCardBg = MakeFramedTexture(
            32, 32,
            topFill: new Color(0.075f, 0.038f, 0.048f, 0.97f),
            bottomFill: new Color(0.035f, 0.020f, 0.028f, 0.98f),
            border: new Color(0.86f, 0.34f, 0.32f, 0.55f),
            innerBorder: new Color(0.92f, 0.82f, 0.48f, 0.22f),
            cornerAccent: new Color(0.92f, 0.82f, 0.48f, 0.75f),
            cornerLen: 6);

        // Subtle inset box for chat logs / lists
        _insetBg = MakeFramedTexture(
            16, 16,
            topFill: new Color(0.020f, 0.024f, 0.038f, 0.85f),
            bottomFill: new Color(0.025f, 0.029f, 0.046f, 0.85f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.16f),
            innerBorder: Color.clear,
            cornerAccent: Color.clear,
            cornerLen: 0);

        // Native buttons (obsidian + hairline ivory, luminous on hover)
        _btnNormalBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(0.085f, 0.095f, 0.135f, 0.88f),
            bottomFill: new Color(0.055f, 0.062f, 0.092f, 0.92f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.26f),
            innerBorder: new Color(1f, 1f, 1f, 0.04f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        _btnHoverBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(0.145f, 0.165f, 0.225f, 0.95f),
            bottomFill: new Color(0.095f, 0.108f, 0.155f, 0.96f),
            border: new Color(0.94f, 0.92f, 0.88f, 0.58f),
            innerBorder: new Color(accent.r, accent.g, accent.b, 0.18f),
            cornerAccent: new Color(accent.r, accent.g, accent.b, 0.75f),
            cornerLen: 3);

        _btnActiveBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(0.065f, 0.075f, 0.110f, 0.96f),
            bottomFill: new Color(0.090f, 0.105f, 0.150f, 0.96f),
            border: new Color(accent.r, accent.g, accent.b, 0.75f),
            innerBorder: new Color(0f, 0f, 0f, 0.35f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        // Selected tab / primary button (accent-tinted)
        _btnSelectedBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(deep.r * 1.25f, deep.g * 1.25f, deep.b * 1.25f, 0.92f),
            bottomFill: new Color(deep.r * 0.85f, deep.g * 0.85f, deep.b * 0.85f, 0.95f),
            border: new Color(accent.r, accent.g, accent.b, 0.78f),
            innerBorder: new Color(1f, 1f, 1f, 0.10f),
            cornerAccent: new Color(0.96f, 0.94f, 0.90f, 0.85f),
            cornerLen: 3);

        _btnSelectedHoverBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(deep.r * 1.48f, deep.g * 1.48f, deep.b * 1.48f, 0.96f),
            bottomFill: new Color(deep.r * 1.05f, deep.g * 1.05f, deep.b * 1.05f, 0.96f),
            border: new Color(Mathf.Min(1f, accent.r + 0.12f), Mathf.Min(1f, accent.g + 0.12f), Mathf.Min(1f, accent.b + 0.12f), 0.95f),
            innerBorder: new Color(1f, 1f, 1f, 0.16f),
            cornerAccent: Color.white,
            cornerLen: 3);

        // Danger button (Disconnect / Quit to Launcher)
        _btnDangerBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(0.28f, 0.09f, 0.10f, 0.92f),
            bottomFill: new Color(0.18f, 0.055f, 0.065f, 0.95f),
            border: new Color(0.86f, 0.34f, 0.32f, 0.58f),
            innerBorder: new Color(1f, 0.8f, 0.7f, 0.06f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        _btnDangerHoverBg = MakeFramedTexture(
            20, 20,
            topFill: new Color(0.38f, 0.12f, 0.13f, 0.96f),
            bottomFill: new Color(0.25f, 0.075f, 0.085f, 0.97f),
            border: new Color(0.96f, 0.48f, 0.44f, 0.85f),
            innerBorder: new Color(1f, 0.85f, 0.75f, 0.12f),
            cornerAccent: new Color(0.96f, 0.86f, 0.58f, 0.8f),
            cornerLen: 3);

        // Dark recessed text input
        _inputBg = MakeFramedTexture(
            16, 16,
            topFill: new Color(0.024f, 0.028f, 0.044f, 0.94f),
            bottomFill: new Color(0.036f, 0.042f, 0.064f, 0.94f),
            border: new Color(0.84f, 0.82f, 0.77f, 0.28f),
            innerBorder: new Color(0f, 0f, 0f, 0.40f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        _inputFocusBg = MakeFramedTexture(
            16, 16,
            topFill: new Color(0.032f, 0.038f, 0.058f, 0.96f),
            bottomFill: new Color(0.048f, 0.056f, 0.082f, 0.96f),
            border: new Color(accent.r, accent.g, accent.b, 0.78f),
            innerBorder: new Color(accent.r, accent.g, accent.b, 0.14f),
            cornerAccent: Color.clear,
            cornerLen: 0);

        // Minimal obsidian/ivory scrollbar
        _scrollTrackBg = MakeSolidTexture(new Color(0.02f, 0.024f, 0.038f, 0.55f));
        _scrollThumbBg = MakeFramedTexture(
            10, 10,
            topFill: new Color(0.84f, 0.82f, 0.77f, 0.32f),
            bottomFill: new Color(0.84f, 0.82f, 0.77f, 0.24f),
            border: new Color(0.92f, 0.90f, 0.86f, 0.42f),
            innerBorder: Color.clear,
            cornerAccent: Color.clear,
            cornerLen: 0);
        _scrollThumbHoverBg = MakeFramedTexture(
            10, 10,
            topFill: new Color(accent.r, accent.g, accent.b, 0.65f),
            bottomFill: new Color(accent.r, accent.g, accent.b, 0.50f),
            border: new Color(0.96f, 0.94f, 0.90f, 0.75f),
            innerBorder: Color.clear,
            cornerAccent: Color.clear,
            cornerLen: 0);

        // Diamond checkbox icons & ornamental divider rules
        _diamondEmpty = MakeDiamondTexture(24, filled: false, Ink, accent);
        _diamondFilled = MakeDiamondTexture(24, filled: true, Ink, accent);
        _diamondSmall = MakeDiamondTexture(16, filled: true, Color.white, Color.white);
        _ruleTex = MakeOrnamentalRuleTexture(256, 11, withDiamond: true);
        _subtleRuleTex = MakeOrnamentalRuleTexture(256, 5, withDiamond: false);
    }

    private static void BuildStyles()
    {
        Color accent = AccentColor();

        _panelStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(8, 8, 8, 8),
            padding = new RectOffset(16, 16, 14, 14),
            normal = { background = _panelBg, textColor = Ink },
        };

        _cardStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(6, 6, 6, 6),
            padding = new RectOffset(12, 12, 9, 9),
            normal = { background = _cardBg, textColor = Ink },
        };

        _windowStyle = new GUIStyle(GUI.skin.window)
        {
            border = new RectOffset(8, 8, 8, 8),
            padding = new RectOffset(16, 16, 30, 14),
            alignment = TextAnchor.UpperCenter,
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            normal = { background = _panelBg, textColor = accent },
            onNormal = { background = _panelBg, textColor = accent },
        };

        _badgeStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(6, 6, 6, 6),
            alignment = TextAnchor.MiddleRight,
            fontSize = 12,
            fontStyle = FontStyle.Bold,
            padding = new RectOffset(12, 12, 4, 4),
            normal = { background = _cardBg, textColor = Ink },
            hover = { background = _btnHoverBg, textColor = Color.white },
            active = { background = _btnActiveBg, textColor = Color.white },
        };

        _toastStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(6, 6, 6, 6),
            alignment = TextAnchor.MiddleLeft,
            fontSize = BodySize(14),
            fontStyle = FontStyle.Normal,
            wordWrap = true,
            padding = new RectOffset(16, 12, 7, 7),
            normal = { background = _toastBg, textColor = Ink },
        };

        _titleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 15,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            normal = { textColor = Ink },
        };

        _subtitleStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 11,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            normal = { textColor = accent },
        };

        _sectionStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 13,
            fontStyle = FontStyle.Bold,
            wordWrap = false,
            padding = new RectOffset(0, 0, 4, 2),
            normal = { textColor = GoldColor },
        };

        _bodyStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = BodySize(13),
            wordWrap = true,
            normal = { textColor = Ink },
        };

        _bodyNoWrapStyle = new GUIStyle(_bodyStyle)
        {
            wordWrap = false,
        };

        _dimStyle = new GUIStyle(_bodyStyle)
        {
            normal = { textColor = DimInk },
        };

        _smallStyle = new GUIStyle(_bodyStyle)
        {
            fontSize = BodySize(11),
            normal = { textColor = DimInk },
        };

        _rightBodyStyle = new GUIStyle(_bodyStyle)
        {
            alignment = TextAnchor.MiddleRight,
            wordWrap = false,
        };

        _buttonStyle = new GUIStyle(GUI.skin.button)
        {
            border = new RectOffset(6, 6, 6, 6),
            padding = new RectOffset(10, 10, 5, 5),
            margin = new RectOffset(2, 2, 2, 2),
            fontSize = 12,
            fontStyle = FontStyle.Normal,
            alignment = TextAnchor.MiddleCenter,
            normal = { background = _btnNormalBg, textColor = Ink },
            hover = { background = _btnHoverBg, textColor = Color.white },
            active = { background = _btnActiveBg, textColor = accent },
            focused = { background = _btnHoverBg, textColor = Color.white },
        };

        _primaryButtonStyle = new GUIStyle(_buttonStyle)
        {
            fontStyle = FontStyle.Bold,
            normal = { background = _btnSelectedBg, textColor = Color.white },
            hover = { background = _btnSelectedHoverBg, textColor = Color.white },
            active = { background = _btnActiveBg, textColor = Ink },
            focused = { background = _btnSelectedHoverBg, textColor = Color.white },
        };

        _dangerButtonStyle = new GUIStyle(_buttonStyle)
        {
            fontStyle = FontStyle.Bold,
            normal = { background = _btnDangerBg, textColor = Ink },
            hover = { background = _btnDangerHoverBg, textColor = Color.white },
            active = { background = _btnDangerBg, textColor = GoldColor },
            focused = { background = _btnDangerHoverBg, textColor = Color.white },
        };

        _tabStyle = new GUIStyle(_buttonStyle)
        {
            padding = new RectOffset(4, 4, 5, 5),
            fontSize = 11,
            normal = { background = _btnNormalBg, textColor = DimInk },
            hover = { background = _btnHoverBg, textColor = Color.white },
            active = { background = _btnActiveBg, textColor = accent },
        };

        _tabActiveStyle = new GUIStyle(_tabStyle)
        {
            fontStyle = FontStyle.Bold,
            normal = { background = _btnSelectedBg, textColor = Color.white },
            hover = { background = _btnSelectedHoverBg, textColor = Color.white },
            active = { background = _btnSelectedBg, textColor = Color.white },
        };

        _textFieldStyle = new GUIStyle(GUI.skin.textField)
        {
            border = new RectOffset(5, 5, 5, 5),
            padding = new RectOffset(8, 8, 5, 5),
            margin = new RectOffset(2, 2, 2, 4),
            fontSize = BodySize(13),
            normal = { background = _inputBg, textColor = Ink },
            hover = { background = _inputFocusBg, textColor = Color.white },
            focused = { background = _inputFocusBg, textColor = Color.white },
            active = { background = _inputFocusBg, textColor = Color.white },
        };

        _toggleRowStyle = new GUIStyle(GUI.skin.label)
        {
            padding = new RectOffset(2, 4, 3, 3),
            margin = new RectOffset(0, 0, 1, 1),
            fontSize = BodySize(13),
            wordWrap = true,
            alignment = TextAnchor.MiddleLeft,
            normal = { textColor = Ink },
            hover = { textColor = Color.white },
        };

        _insetBoxStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(4, 4, 4, 4),
            padding = new RectOffset(8, 8, 6, 6),
            normal = { background = _insetBg, textColor = Ink },
        };

        _scrollTrackStyle = new GUIStyle(GUI.skin.verticalScrollbar)
        {
            fixedWidth = 8f,
            fixedHeight = 0f,
            border = new RectOffset(2, 2, 2, 2),
            normal = { background = _scrollTrackBg },
        };

        _scrollThumbStyle = new GUIStyle(GUI.skin.verticalScrollbarThumb)
        {
            fixedWidth = 8f,
            border = new RectOffset(3, 3, 3, 3),
            normal = { background = _scrollThumbBg },
            hover = { background = _scrollThumbHoverBg },
            active = { background = _scrollThumbHoverBg },
        };

        _emptyStyle = new GUIStyle
        {
            fixedWidth = 0f,
            fixedHeight = 0f,
        };

        _steelSoulCardStyle = new GUIStyle(GUI.skin.box)
        {
            border = new RectOffset(10, 10, 10, 10),
            padding = new RectOffset(32, 32, 26, 26),
            normal = { background = _steelSoulCardBg, textColor = Ink },
        };

        _scrimStyle = new GUIStyle
        {
            normal = { background = _scrimTex },
        };

        ApplyFontsToStyles();
    }

    private static void ApplyFontsToStyles()
    {
        Font? displayBold = DisplayBold;
        Font? displayReg = DisplayRegular;
        Font? body = BodyFont;

        if (displayBold != null)
        {
            _titleStyle.font = displayBold;
            _sectionStyle.font = displayBold;
            _windowStyle.font = displayBold;
            _tabActiveStyle.font = displayBold;
            _primaryButtonStyle.font = displayBold;
            _dangerButtonStyle.font = displayBold;
            _badgeStyle.font = displayBold;
        }

        if (displayReg != null)
        {
            _subtitleStyle.font = displayReg;
            _tabStyle.font = displayReg;
            _buttonStyle.font = displayReg;
        }

        if (body != null)
        {
            _bodyStyle.font = body;
            _bodyNoWrapStyle.font = body;
            _dimStyle.font = body;
            _smallStyle.font = body;
            _rightBodyStyle.font = body;
            _toastStyle.font = body;
            _textFieldStyle.font = body;
            _toggleRowStyle.font = body;

            _bodyStyle.fontSize = BodySize(13);
            _bodyNoWrapStyle.fontSize = BodySize(13);
            _dimStyle.fontSize = BodySize(13);
            _smallStyle.fontSize = BodySize(11);
            _rightBodyStyle.fontSize = BodySize(13);
            _toastStyle.fontSize = BodySize(14);
            _textFieldStyle.fontSize = BodySize(13);
            _toggleRowStyle.fontSize = BodySize(13);
        }
    }

    /// <summary>
    /// Temporarily applies our native scrollbars, inputs, and font to <see cref="GUI.skin"/>
    /// for the duration of an OnGUI block, restoring the original skin on dispose.
    /// </summary>
    internal readonly struct NativeSkinScope : IDisposable
    {
        private readonly GUIStyle _prevVScroll;
        private readonly GUIStyle _prevVThumb;
        private readonly GUIStyle _prevVUp;
        private readonly GUIStyle _prevVDown;
        private readonly GUIStyle _prevHScroll;
        private readonly GUIStyle _prevHThumb;
        private readonly GUIStyle _prevHLeft;
        private readonly GUIStyle _prevHRight;
        private readonly GUIStyle _prevTextField;
        private readonly GUIStyle _prevTextArea;
        private readonly GUIStyle _prevButton;
        private readonly GUIStyle _prevLabel;
        private readonly GUIStyle _prevBox;
        private readonly Font? _prevFont;

        internal NativeSkinScope(bool _)
        {
            EnsureInitialized();
            GUISkin skin = GUI.skin;
            _prevVScroll = skin.verticalScrollbar;
            _prevVThumb = skin.verticalScrollbarThumb;
            _prevVUp = skin.verticalScrollbarUpButton;
            _prevVDown = skin.verticalScrollbarDownButton;
            _prevHScroll = skin.horizontalScrollbar;
            _prevHThumb = skin.horizontalScrollbarThumb;
            _prevHLeft = skin.horizontalScrollbarLeftButton;
            _prevHRight = skin.horizontalScrollbarRightButton;
            _prevTextField = skin.textField;
            _prevTextArea = skin.textArea;
            _prevButton = skin.button;
            _prevLabel = skin.label;
            _prevBox = skin.box;
            _prevFont = skin.font;

            skin.verticalScrollbar = _scrollTrackStyle;
            skin.verticalScrollbarThumb = _scrollThumbStyle;
            skin.verticalScrollbarUpButton = _emptyStyle;
            skin.verticalScrollbarDownButton = _emptyStyle;
            skin.horizontalScrollbar = _emptyStyle;
            skin.horizontalScrollbarThumb = _emptyStyle;
            skin.horizontalScrollbarLeftButton = _emptyStyle;
            skin.horizontalScrollbarRightButton = _emptyStyle;
            skin.textField = _textFieldStyle;
            skin.textArea = _textFieldStyle;
            skin.button = _buttonStyle;
            skin.label = _bodyStyle;
            skin.box = _cardStyle;
            if (BodyFont != null) skin.font = BodyFont;
        }

        public void Dispose()
        {
            GUISkin skin = GUI.skin;
            skin.verticalScrollbar = _prevVScroll;
            skin.verticalScrollbarThumb = _prevVThumb;
            skin.verticalScrollbarUpButton = _prevVUp;
            skin.verticalScrollbarDownButton = _prevVDown;
            skin.horizontalScrollbar = _prevHScroll;
            skin.horizontalScrollbarThumb = _prevHThumb;
            skin.horizontalScrollbarLeftButton = _prevHLeft;
            skin.horizontalScrollbarRightButton = _prevHRight;
            skin.textField = _prevTextField;
            skin.textArea = _prevTextArea;
            skin.button = _prevButton;
            skin.label = _prevLabel;
            skin.box = _prevBox;
            skin.font = _prevFont;
        }
    }

    internal static NativeSkinScope UseNativeSkin() => new(true);

    // -------------------------------------------------------------------------
    // Native-styled UI controls
    // -------------------------------------------------------------------------

    /// <summary>Draws an ornamental tapering divider line with a central diamond fleur.</summary>
    internal static void DrawRule(float height = 11f, bool withDiamond = true, Color? tint = null)
    {
        EnsureInitialized();
        Rect rect = GUILayoutUtility.GetRect(10f, height, GUILayout.ExpandWidth(true));
        DrawRuleRect(rect, withDiamond, tint);
    }

    internal static void DrawRuleRect(Rect rect, bool withDiamond = true, Color? tint = null)
    {
        EnsureInitialized();
        Color prev = GUI.color;
        GUI.color = tint ?? new Color(0.88f, 0.86f, 0.80f, 0.72f);
        GUI.DrawTexture(rect, withDiamond ? _ruleTex : _subtleRuleTex, ScaleMode.StretchToFill);
        GUI.color = prev;
    }

    internal static void SectionHeader(string title)
    {
        EnsureInitialized();
        GUILayout.Label(title, _sectionStyle);
        DrawRule(5f, withDiamond: false, tint: new Color(GoldColor.r, GoldColor.g, GoldColor.b, 0.35f));
        GUILayout.Space(2f);
    }

    /// <summary>
    /// Native-styled diamond checkbox toggle (matches Hollow Knight / Silksong &amp; HKSS menu style).
    /// </summary>
    internal static bool Toggle(bool value, string label)
    {
        EnsureInitialized();
        GUILayout.BeginHorizontal();
        Rect rowRect = GUILayoutUtility.GetRect(new GUIContent(label), _toggleRowStyle, GUILayout.ExpandWidth(true), GUILayout.MinHeight(24f));

        bool hovered = rowRect.Contains(Event.current.mousePosition);
        if (hovered && Event.current.type == EventType.Repaint)
        {
            Color prev = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, 0.055f);
            GUI.DrawTexture(rowRect, _whiteTex);
            GUI.color = prev;
        }

        const float iconSize = 15f;
        var iconRect = new Rect(rowRect.x + 2f, rowRect.y + (rowRect.height - iconSize) * 0.5f, iconSize, iconSize);
        GUI.DrawTexture(iconRect, value ? _diamondFilled : _diamondEmpty, ScaleMode.ScaleToFit);

        var labelRect = new Rect(rowRect.x + iconSize + 9f, rowRect.y, Mathf.Max(10f, rowRect.width - iconSize - 11f), rowRect.height);
        Color prevText = _toggleRowStyle.normal.textColor;
        _toggleRowStyle.normal.textColor = hovered ? Color.white : (value ? Ink : DimInk);
        GUI.Label(labelRect, label, _toggleRowStyle);
        _toggleRowStyle.normal.textColor = prevText;

        if (Event.current.type == EventType.MouseDown && Event.current.button == 0 && hovered && GUI.enabled)
        {
            value = !value;
            Event.current.Use();
        }
        GUILayout.EndHorizontal();
        return value;
    }

    internal static bool Button(string label, params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return GUILayout.Button(label, _buttonStyle, options);
    }

    internal static bool PrimaryButton(string label, params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return GUILayout.Button(label, _primaryButtonStyle, options);
    }

    internal static bool DangerButton(string label, params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return GUILayout.Button(label, _dangerButtonStyle, options);
    }

    internal static bool TabButton(string label, bool active, params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return GUILayout.Button(label, active ? _tabActiveStyle : _tabStyle, options);
    }

    internal static bool SelectableRow(string label, bool selected, float height = 26f)
    {
        EnsureInitialized();
        string text = selected ? $"◆  {label}" : label;
        return GUILayout.Button(text, selected ? _primaryButtonStyle : _buttonStyle, GUILayout.Height(height));
    }

    internal static string TextField(string value, int maxLength = -1, params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return maxLength > 0
            ? GUILayout.TextField(value ?? string.Empty, maxLength, _textFieldStyle, options)
            : GUILayout.TextField(value ?? string.Empty, _textFieldStyle, options);
    }

    internal static string PasswordField(string value, char mask = '*', params GUILayoutOption[] options)
    {
        EnsureInitialized();
        return GUILayout.PasswordField(value ?? string.Empty, mask, _textFieldStyle, options);
    }

    /// <summary>Draws a small glowing status diamond at the given rect.</summary>
    internal static void DrawStatusDiamond(Rect rect, Color color)
    {
        EnsureInitialized();
        Color prev = GUI.color;
        GUI.color = color;
        GUI.DrawTexture(rect, _diamondSmall, ScaleMode.ScaleToFit);
        GUI.color = prev;
    }

    /// <summary>Draws a refined Hollow Knight / Silksong map crosshair with dark halo and ivory arms.</summary>
    internal static void DrawDiamondCrosshair(Vector2 screenPointer)
    {
        EnsureInitialized();
        float x = Mathf.Round(screenPointer.x);
        float y = Mathf.Round(Screen.height - screenPointer.y);
        Color prev = GUI.color;
        try
        {
            // Subtle dark halo
            GUI.color = new Color(0f, 0f, 0f, 0.82f);
            GUI.DrawTexture(new Rect(x - 13f, y - 2f, 9f, 4f), _whiteTex);
            GUI.DrawTexture(new Rect(x + 4f, y - 2f, 9f, 4f), _whiteTex);
            GUI.DrawTexture(new Rect(x - 2f, y - 13f, 4f, 9f), _whiteTex);
            GUI.DrawTexture(new Rect(x - 2f, y + 4f, 4f, 9f), _whiteTex);

            // Crisp bone-ivory arms
            GUI.color = Ink;
            GUI.DrawTexture(new Rect(x - 12f, y - 1f, 7f, 2f), _whiteTex);
            GUI.DrawTexture(new Rect(x + 5f, y - 1f, 7f, 2f), _whiteTex);
            GUI.DrawTexture(new Rect(x - 1f, y - 12f, 2f, 7f), _whiteTex);
            GUI.DrawTexture(new Rect(x - 1f, y + 5f, 2f, 7f), _whiteTex);

            // Subtle central accent diamond
            GUI.color = new Color(AccentColor().r, AccentColor().g, AccentColor().b, 0.92f);
            GUI.DrawTexture(new Rect(x - 3f, y - 3f, 6f, 6f), _diamondSmall, ScaleMode.ScaleToFit);
        }
        finally
        {
            GUI.color = prev;
        }
    }

    /// <summary>Draws a framed bar with dark outline, ivory hairline border, damage trail, and optional ornate end diamonds.</summary>
    internal static void DrawFramedBar(Rect rect, float fillFraction, float trailFraction, Color fillColor, float alpha, bool ornate = false)
    {
        EnsureInitialized();
        Color prev = GUI.color;
        float pad = Mathf.Max(1f, rect.height * 0.16f);

        // Outer dark shadow
        GUI.color = new Color(0f, 0f, 0f, 0.80f * alpha);
        GUI.DrawTexture(new Rect(rect.x - pad - 1f, rect.y - pad - 1f, rect.width + (pad + 1f) * 2f, rect.height + (pad + 1f) * 2f), _whiteTex);

        // Delicate ivory hairline frame
        GUI.color = new Color(0.86f, 0.84f, 0.78f, (ornate ? 0.48f : 0.34f) * alpha);
        GUI.DrawTexture(new Rect(rect.x - pad, rect.y - pad, rect.width + pad * 2f, rect.height + pad * 2f), _whiteTex);

        // Recessed obsidian trough
        GUI.color = new Color(0.06f, 0.06f, 0.09f, 0.94f * alpha);
        GUI.DrawTexture(rect, _whiteTex);

        // Smooth pale damage trail
        float trailW = rect.width * Mathf.Clamp01(trailFraction);
        if (trailW > 0.5f)
        {
            GUI.color = new Color(0.96f, 0.92f, 0.84f, 0.50f * alpha);
            GUI.DrawTexture(new Rect(rect.x, rect.y, trailW, rect.height), _whiteTex);
        }

        // Active fill
        float fillW = rect.width * Mathf.Clamp01(fillFraction);
        if (fillW > 0.5f)
        {
            GUI.color = new Color(fillColor.r, fillColor.g, fillColor.b, alpha);
            GUI.DrawTexture(new Rect(rect.x, rect.y, fillW, rect.height), _whiteTex);

            // Soft top sheen
            GUI.color = new Color(1f, 1f, 1f, 0.22f * alpha);
            GUI.DrawTexture(new Rect(rect.x, rect.y, fillW, Mathf.Max(1f, rect.height * 0.32f)), _whiteTex);
        }

        // Ornate diamond end-caps for boss health bars
        if (ornate)
        {
            float d = rect.height * 1.15f;
            float cy = rect.y + rect.height * 0.5f - d * 0.5f;
            GUI.color = new Color(0.92f, 0.88f, 0.80f, 0.85f * alpha);
            GUI.DrawTexture(new Rect(rect.x - d * 0.65f, cy, d, d), _diamondSmall, ScaleMode.ScaleToFit);
            GUI.DrawTexture(new Rect(rect.xMax - d * 0.35f, cy, d, d), _diamondSmall, ScaleMode.ScaleToFit);
        }

        GUI.color = prev;
    }

    // -------------------------------------------------------------------------
    // Procedural Texture Generators
    // -------------------------------------------------------------------------

    internal static Texture2D MakeSolidTexture(Color color)
    {
        var tex = new Texture2D(1, 1, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            wrapMode = TextureWrapMode.Clamp,
        };
        tex.SetPixel(0, 0, color);
        tex.Apply();
        return tex;
    }

    private static Texture2D MakeFramedTexture(
        int w, int h,
        Color topFill, Color bottomFill,
        Color border, Color innerBorder,
        Color cornerAccent, int cornerLen)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Point,
            wrapMode = TextureWrapMode.Clamp,
        };
        var pixels = new Color[w * h];
        for (int y = 0; y < h; y++)
        {
            // Unity texture y=0 is bottom, y=h-1 is top
            float t = h > 1 ? (float)y / (h - 1) : 0f;
            Color fill = Color.Lerp(bottomFill, topFill, t);
            for (int x = 0; x < w; x++)
            {
                bool onOuterEdge = x == 0 || x == w - 1 || y == 0 || y == h - 1;
                bool onInnerEdge = x == 1 || x == w - 2 || y == 1 || y == h - 2;
                Color c = fill;

                if (onOuterEdge)
                {
                    c = border;
                    if (cornerLen > 0 && cornerAccent.a > 0f)
                    {
                        bool nearLeft = x < cornerLen;
                        bool nearRight = x >= w - cornerLen;
                        bool nearBottom = y < cornerLen;
                        bool nearTop = y >= h - cornerLen;
                        if ((nearLeft || nearRight) && (nearBottom || nearTop))
                            c = cornerAccent;
                    }
                }
                else if (onInnerEdge && innerBorder.a > 0f)
                {
                    c = AlphaBlend(fill, innerBorder);
                }

                pixels[y * w + x] = c;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D MakeDiamondTexture(int size, bool filled, Color strokeColor, Color fillColor)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        var pixels = new Color[size * size];
        float c = (size - 1) * 0.5f;
        float outerR = size * 0.42f;
        float strokeW = Mathf.Max(1.4f, size * 0.085f);
        float innerR = outerR - strokeW;
        float coreR = innerR - size * 0.11f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float d = Mathf.Abs(x - c) + Mathf.Abs(y - c);
                Color px = Color.clear;

                // Outer border ring
                float strokeA = Mathf.Clamp01(outerR - d + 0.65f) * Mathf.Clamp01(d - innerR + 0.65f);
                if (strokeA > 0f)
                {
                    px = new Color(strokeColor.r, strokeColor.g, strokeColor.b, strokeColor.a * strokeA);
                }

                // Inner fill diamond when checked
                if (filled && coreR > 0f)
                {
                    float fillA = Mathf.Clamp01(coreR - d + 0.65f);
                    if (fillA > 0f)
                    {
                        Color fc = new Color(fillColor.r, fillColor.g, fillColor.b, fillColor.a * fillA);
                        px = AlphaBlend(px, fc);
                    }
                }

                pixels[y * size + x] = px;
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Texture2D MakeOrnamentalRuleTexture(int w, int h, bool withDiamond)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false)
        {
            hideFlags = HideFlags.HideAndDontSave,
            filterMode = FilterMode.Bilinear,
            wrapMode = TextureWrapMode.Clamp,
        };
        var pixels = new Color[w * h];
        float cx = (w - 1) * 0.5f;
        float cy = (h - 1) * 0.5f;
        float diamondR = h * 0.42f;

        for (int y = 0; y < h; y++)
        {
            float dy = Mathf.Abs(y - cy);
            for (int x = 0; x < w; x++)
            {
                float dx = Mathf.Abs(x - cx);
                float nx = dx / cx; // 0 at center, 1 at ends
                float fade = Mathf.Clamp01(1f - nx * nx);

                float alpha = 0f;
                // Crisp tapering center horizontal line
                if (dy <= 0.85f)
                {
                    float lineA = Mathf.Clamp01(0.85f - dy) * fade * 0.72f;
                    alpha = Mathf.Max(alpha, lineA);
                }

                // Central diamond fleur
                if (withDiamond)
                {
                    float md = dx * 0.75f + dy;
                    float outerD = Mathf.Clamp01(diamondR - md + 0.6f);
                    float innerD = Mathf.Clamp01(md - (diamondR - 1.5f) + 0.6f);
                    float ringA = outerD * innerD;
                    float coreA = Mathf.Clamp01((diamondR - 2.6f) - md + 0.6f) * 0.85f;
                    alpha = Mathf.Max(alpha, Mathf.Max(ringA, coreA));
                }

                pixels[y * w + x] = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            }
        }
        tex.SetPixels(pixels);
        tex.Apply();
        return tex;
    }

    private static Color AlphaBlend(Color dst, Color src)
    {
        float outA = src.a + dst.a * (1f - src.a);
        if (outA <= 0.0001f) return Color.clear;
        float r = (src.r * src.a + dst.r * dst.a * (1f - src.a)) / outA;
        float g = (src.g * src.a + dst.g * dst.a * (1f - src.a)) / outA;
        float b = (src.b * src.a + dst.b * dst.a * (1f - src.a)) / outA;
        return new Color(r, g, b, outA);
    }
}
