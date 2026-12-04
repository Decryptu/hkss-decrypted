using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;

namespace HKSS.Core;

/// <summary>One installed skin: a folder under <c>skins/&lt;game&gt;/</c>.</summary>
public sealed class SkinInfo
{
    public SkinInfo(string id, string displayName, string folder, string contentDir)
    {
        Id = id;
        DisplayName = displayName;
        Folder = folder;
        ContentDir = contentDir;
    }

    /// <summary>The folder name, stored in the player options.</summary>
    public string Id { get; }

    public string DisplayName { get; }

    public string Folder { get; }

    /// <summary>
    /// The folder that holds the images. For Hollow Knight it is the Custom Knight skin folder (with
    /// <c>Knight.png</c> and the rest); for Silksong it is the pack's <c>Stitchwork</c> or
    /// <c>Patchwork</c> folder, which holds <c>Sprites</c> and <c>Spritesheets</c>, or the folder of a
    /// Customizer pack, which holds one folder per tk2d collection and a <c>Texture2D</c> folder.
    /// </summary>
    public string ContentDir { get; }
}

/// <summary>
/// Finds installed skins. Skins are shared by every run: they live in the HKSS folder, next to
/// <c>runs</c>, in <c>skins/hollow_knight</c> (Custom Knight skin folders) and <c>skins/silksong</c>
/// (Patchwork, Stitchwork or Customizer packs).
/// </summary>
public static class SkinLibrary
{
    /// <summary>The id of the game's own look.</summary>
    public const string Vanilla = "";

    private const int MaxSearchDepth = 3;

    /// <summary>The skins folder for a run folder (<c>&lt;home&gt;/runs/slot-n</c>).</summary>
    public static string RootForRun(string runDir) =>
        Path.GetFullPath(Path.Combine(runDir, "..", "..", "skins"));

    public static string GameFolder(string root, GameId game) => Path.Combine(root, game.Key());

    public static IReadOnlyList<SkinInfo> List(string root, GameId game)
    {
        string folder = GameFolder(root, game);
        var skins = new List<SkinInfo>();
        if (!Directory.Exists(folder)) return skins;

        foreach (string dir in SafeDirectories(folder).OrderBy(d => Path.GetFileName(d), StringComparer.OrdinalIgnoreCase))
        {
            string id = Path.GetFileName(dir);
            string? content = game == GameId.HollowKnight ? FindKnightContent(dir, 0) : FindPackContent(dir, 0);
            if (content == null) continue;
            string name = game == GameId.Silksong ? PackDisplayName(content, id) : id;
            skins.Add(new SkinInfo(id, name, dir, content));
        }
        return skins;
    }

    public static SkinInfo? Find(IReadOnlyList<SkinInfo> skins, string? id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        return skins.FirstOrDefault(s => string.Equals(s.Id, id, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Picks an installed skin at random for a bench rest, never the one already worn when there is a
    /// choice. Returns <see cref="Vanilla"/> when nothing is installed.
    /// </summary>
    public static string PickRandom(IReadOnlyList<SkinInfo> skins, string? current, Random rng)
    {
        if (skins.Count == 0) return Vanilla;
        var choices = skins.Where(s => !string.Equals(s.Id, current, StringComparison.OrdinalIgnoreCase)).ToList();
        if (choices.Count == 0) return skins[0].Id;
        return choices[rng.Next(choices.Count)].Id;
    }

    /// <summary>
    /// A pack's name: <c>pack.json</c>'s <c>name</c>, else the folder name, where Thunderstore's
    /// <c>Author-Pack_Name</c> reads as <c>Pack Name</c>.
    /// </summary>
    public static string PackDisplayName(string contentDir, string folderName)
    {
        try
        {
            string json = Path.Combine(contentDir, "pack.json");
            if (File.Exists(json))
            {
                string? name = JObject.Parse(File.ReadAllText(json))["name"]?.ToString();
                if (!string.IsNullOrWhiteSpace(name)) return name!.Trim();
            }
        }
        catch (Exception)
        {
            // A broken pack.json only loses the pretty name.
        }

        string shown = folderName;
        int dash = shown.IndexOf('-');
        if (dash > 0 && dash < shown.Length - 1) shown = shown.Substring(dash + 1);
        return shown.Replace('_', ' ').Trim();
    }

    // Custom Knight skins are a folder of sheets (Knight.png, Sprint.png, ...). Archives often add one
    // more folder level, so look a little deeper for the folder with the images.
    private static string? FindKnightContent(string dir, int depth)
    {
        if (HasPng(dir) || HasPng(Path.Combine(dir, "Charms"))) return dir;
        if (depth >= MaxSearchDepth) return null;
        foreach (string sub in SafeDirectories(dir))
        {
            string? found = FindKnightContent(sub, depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    // Patchwork and Stitchwork packs keep their files in a Patchwork/ or Stitchwork/ folder, which a
    // Thunderstore archive puts under plugins/. A bare Sprites/ or Spritesheets/ folder works too.
    private static string? FindPackContent(string dir, int depth)
    {
        if (IsPackContent(dir)) return dir;
        if (depth >= MaxSearchDepth) return null;
        string[] subs = SafeDirectories(dir);
        foreach (string sub in subs)
        {
            string name = Path.GetFileName(sub);
            if ((name.Equals("Stitchwork", StringComparison.OrdinalIgnoreCase)
                    || name.Equals("Patchwork", StringComparison.OrdinalIgnoreCase))
                && IsPackContent(sub))
                return sub;
        }
        foreach (string sub in subs)
        {
            string? found = FindPackContent(sub, depth + 1);
            if (found != null) return found;
        }
        return null;
    }

    private static bool IsPackContent(string dir) =>
        SkinPackIndex.IsPatchworkLayout(dir) || SkinPackIndex.IsCustomizerLayout(dir);

    private static bool HasPng(string dir)
    {
        try
        {
            return Directory.Exists(dir) && Directory.EnumerateFiles(dir, "*.png").Any();
        }
        catch (Exception)
        {
            return false;
        }
    }

    internal static string[] SafeDirectories(string dir)
    {
        try
        {
            return Directory.GetDirectories(dir);
        }
        catch (Exception)
        {
            return Array.Empty<string>();
        }
    }
}

/// <summary>
/// The image files of a Silksong pack, in the layout Patchwork and Stitchwork share:
/// <list type="bullet">
/// <item><c>Sprites/{Collection}/{Material}/{Sprite}.png</c>: one tk2d sprite</item>
/// <item><c>Spritesheets/{Collection}/{Material}.png</c>: a whole tk2d atlas</item>
/// <item><c>Sprites/T2D/{Atlas}/{Sprite}.png</c> or <c>Sprites/T2D/{Sprite}.png</c>: one Unity sprite</item>
/// <item><c>Spritesheets/T2D/{Atlas}.png</c>: a whole Unity sprite atlas</item>
/// </list>
/// Customizer packs use their own layout, read into the same index:
/// <list type="bullet">
/// <item><c>{Collection}/{Material}.png</c>: a whole tk2d atlas</item>
/// <item><c>Texture2D/{Texture}.png</c>: a whole Unity texture, named as the game names it
/// (<c>sactx-0-2048x2048-BC7-Hud-1a2b3c4d</c>, with <c>|</c> written as <c>_</c>)</item>
/// <item><c>layered_images/{Sprite}.png</c>: one Unity sprite</item>
/// </list>
/// Names are matched without regard to case.
/// </summary>
public sealed class SkinPackIndex
{
    private const string T2D = "T2D";
    private static readonly StringComparer Names = StringComparer.OrdinalIgnoreCase;

    private readonly Dictionary<string, Dictionary<string, Dictionary<string, string>>> _sprites = new(Names);
    private readonly Dictionary<string, Dictionary<string, string>> _sheets = new(Names);
    private readonly Dictionary<string, Dictionary<string, string>> _t2dSprites = new(Names);
    private readonly Dictionary<string, string> _t2dFlat = new(Names);
    private readonly Dictionary<string, string> _t2dSheets = new(Names);

    public static readonly SkinPackIndex Empty = new();

    public int SpriteCount { get; private set; }
    public int SheetCount => _sheets.Values.Sum(m => m.Count);
    public int T2DCount => _t2dFlat.Count + _t2dSprites.Values.Sum(a => a.Count) + _t2dSheets.Values.Distinct(Names).Count();
    public bool HasT2D => T2DCount > 0;

    private const string CustomizerTextures = "Texture2D";
    private const string CustomizerSprites = "layered_images";

    public static SkinPackIndex Load(string contentDir)
    {
        var index = new SkinPackIndex();
        if (IsPatchworkLayout(contentDir))
        {
            index.ScanSprites(Path.Combine(contentDir, "Sprites"));
            index.ScanSheets(Path.Combine(contentDir, "Spritesheets"));
        }
        else
        {
            index.ScanCustomizer(contentDir);
        }
        return index;
    }

    public static bool IsPatchworkLayout(string dir) =>
        Directory.Exists(Path.Combine(dir, "Sprites")) || Directory.Exists(Path.Combine(dir, "Spritesheets"));

    /// <summary>A Customizer pack: a Texture2D folder, or collection folders holding atlas sheets.</summary>
    public static bool IsCustomizerLayout(string dir)
    {
        if (Directory.Exists(Path.Combine(dir, CustomizerTextures))) return true;
        foreach (string sub in SkinLibrary.SafeDirectories(dir))
        {
            try
            {
                if (Directory.EnumerateFiles(sub, "atlas*.png").Any(f => IsAtlasName(Path.GetFileNameWithoutExtension(f))))
                    return true;
            }
            catch (Exception)
            {
                // An unreadable folder is not part of a pack.
            }
        }
        return false;
    }

    private static bool IsAtlasName(string name) =>
        name.Length > 5 && name.StartsWith("atlas", StringComparison.OrdinalIgnoreCase) && name.Substring(5).All(char.IsDigit);

    /// <summary>True when the pack changes anything in this tk2d collection.</summary>
    public bool Touches(string collection) => _sprites.ContainsKey(collection) || _sheets.ContainsKey(collection);

    public string? Sheet(string collection, string material) =>
        _sheets.TryGetValue(collection, out var mats) && mats.TryGetValue(material, out string path) ? path : null;

    /// <summary>The sprite files for one atlas of a collection, keyed by sprite name.</summary>
    public IReadOnlyDictionary<string, string>? Sprites(string collection, string material) =>
        _sprites.TryGetValue(collection, out var mats) && mats.TryGetValue(material, out var sprites) ? sprites : null;

    public string? T2DSprite(string? atlas, string sprite)
    {
        if (!string.IsNullOrEmpty(atlas) && _t2dSprites.TryGetValue(atlas!, out var sprites)
            && sprites.TryGetValue(sprite, out string path))
            return path;
        return _t2dFlat.TryGetValue(sprite, out string flat) ? flat : null;
    }

    public string? T2DSheet(string atlas) => _t2dSheets.TryGetValue(atlas, out string path) ? path : null;

    /// <summary>
    /// The whole-texture replacement for a game texture. Tries the exact name, then the name without
    /// its hash, then (for the first page of a packed atlas only) the bare atlas name Patchwork uses.
    /// Later pages of a multi-page atlas never fall back to the bare name, which means page 0.
    /// </summary>
    public string? T2DSheetFor(string textureName)
    {
        if (string.IsNullOrEmpty(textureName) || _t2dSheets.Count == 0) return null;
        string name = FileSafe(textureName);
        if (T2DSheet(name) is string exact) return exact;
        if (!TryParsePacked(name, out int page, out string atlas, out string withoutHash)) return null;
        return T2DSheet(withoutHash) ?? (page == 0 ? T2DSheet(atlas) : null);
    }

    /// <summary>"sactx-0-2048x2048-BC7-Hud-1a2b3c4d" -> "Hud": a packed atlas name without prefix and hash.</summary>
    public static string AtlasName(string textureName) =>
        TryParsePacked(FileSafe(textureName), out _, out string atlas, out _) ? atlas : textureName;

    /// <summary>True for the game's packed sprite atlases (<c>sactx-{page}-{w}x{h}-{format}-{atlas}-{hash}</c>).</summary>
    public static bool IsPackedTexture(string textureName) => TryParsePacked(FileSafe(textureName), out _, out _, out _);

    private static string FileSafe(string name) => name.Replace('|', '_');

    private static bool TryParsePacked(string name, out int page, out string atlas, out string withoutHash)
    {
        page = 0;
        atlas = withoutHash = name;
        if (!name.StartsWith("sactx-", StringComparison.OrdinalIgnoreCase)) return false;
        // sactx-0-2048x2048-BC7-Hud-1a2b3c4d / sactx-0-512x512-DXT5_BC3-Hornet_Frost-89c4a0ee
        string[] parts = name.Split('-');
        if (parts.Length < 6 || !int.TryParse(parts[1], out page)) return false;
        int hashAt = name.LastIndexOf('-');
        withoutHash = name.Substring(0, hashAt);
        int formatEnd = 0;
        for (int i = 0, dashes = 0; i < name.Length; i++)
        {
            if (name[i] != '-') continue;
            if (++dashes == 4) { formatEnd = i; break; }
        }
        if (formatEnd <= 0 || formatEnd >= hashAt) return false;
        atlas = name.Substring(formatEnd + 1, hashAt - formatEnd - 1);
        return atlas.Length > 0;
    }

    private void ScanSprites(string root)
    {
        foreach (string[] parts in PngParts(root))
        {
            string name = parts[parts.Length - 1];
            if (Names.Equals(parts[0], T2D))
            {
                if (parts.Length == 2)
                    _t2dFlat[name] = Join(root, parts);
                else
                    Add(_t2dSprites, parts[parts.Length - 2], name, Join(root, parts));
                continue;
            }
            if (parts.Length < 3) continue;
            string collection = parts[parts.Length - 3];
            string material = parts[parts.Length - 2];
            if (!_sprites.TryGetValue(collection, out var mats))
                _sprites[collection] = mats = new Dictionary<string, Dictionary<string, string>>(Names);
            if (Add(mats, material, name, Join(root, parts))) SpriteCount++;
        }
    }

    private void ScanCustomizer(string root)
    {
        foreach (string[] parts in PngParts(root))
        {
            string name = parts[parts.Length - 1];
            if (Names.Equals(parts[0], CustomizerTextures))
            {
                if (parts.Length == 2) AddT2DSheet(name, Join(root, parts));
                continue;
            }
            if (Names.Equals(parts[0], CustomizerSprites))
            {
                if (parts.Length == 2) _t2dFlat[name] = Join(root, parts);
                continue;
            }
            if (parts.Length == 2 && IsAtlasName(name)) Add(_sheets, parts[0], name, Join(root, parts));
        }
    }

    // A texture's hash changes between game builds, so a packed name is also found without it.
    private void AddT2DSheet(string name, string path)
    {
        _t2dSheets[name] = path;
        if (TryParsePacked(name, out _, out _, out string withoutHash) && !_t2dSheets.ContainsKey(withoutHash))
            _t2dSheets[withoutHash] = path;
    }

    private void ScanSheets(string root)
    {
        foreach (string[] parts in PngParts(root))
        {
            string name = parts[parts.Length - 1];
            if (Names.Equals(parts[0], T2D) && parts.Length == 2)
            {
                AddT2DSheet(name, Join(root, parts));
                continue;
            }
            if (parts.Length < 2) continue;
            Add(_sheets, parts[parts.Length - 2], name, Join(root, parts));
        }
    }

    private static bool Add(Dictionary<string, Dictionary<string, string>> map, string group, string name, string path)
    {
        if (!map.TryGetValue(group, out var entries))
            map[group] = entries = new Dictionary<string, string>(Names);
        if (entries.ContainsKey(name)) return false;
        entries[name] = path;
        return true;
    }

    // Relative path parts of every PNG, with the extension taken off the last part.
    private static IEnumerable<string[]> PngParts(string root)
    {
        if (!Directory.Exists(root)) yield break;
        IEnumerable<string> files;
        try
        {
            files = Directory.GetFiles(root, "*.png", SearchOption.AllDirectories)
                .OrderBy(f => f, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception)
        {
            yield break;
        }

        string prefix = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;
        foreach (string file in files)
        {
            if (!file.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            string[] parts = file.Substring(prefix.Length)
                .Split(new[] { Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            parts[parts.Length - 1] = Path.GetFileNameWithoutExtension(parts[parts.Length - 1]);
            yield return parts;
        }
    }

    private static string Join(string root, string[] parts)
    {
        string[] copy = (string[])parts.Clone();
        copy[copy.Length - 1] += ".png";
        return Path.Combine(root, Path.Combine(copy));
    }
}
