using System;
using System.Collections.Generic;
using System.IO;
using HKSS.Unity;
using Newtonsoft.Json;
using UnityEngine;

namespace HKSS.HollowKnight;

/// <summary>
/// Custom Knight skins were drawn on Hollow Knight 1.5.78's sheets. The current build repacked a
/// few tk2d atlases (the HUD's health masks moved, some sprites are now stored turned), so an old
/// sheet leaves those sprites blank. This moves each such sprite from its 1.5.78 place to its
/// current one. Sheets already drawn on the current layout are left as they are.
/// Data/legacy-layouts.json comes from tools/export_hk_legacy_layouts.py.
/// </summary>
internal static class HkLegacyLayouts
{
    private const string ResourceName = "HKSS.HollowKnight.Data.legacy-layouts.json";

    // Collection -> material index -> moved sprites. Each sprite is three corners of its
    // rectangle as texture coordinates, current build first, then 1.5.78: n0 n1 n2 o0 o1 o2.
    private static Dictionary<string, Dictionary<int, float[][]>>? _table;
    private static Dictionary<Material, (string Collection, int Index)>? _materials;
    private static readonly Dictionary<(Texture2D, Material), Texture2D> Upgraded = new();

    /// <summary>Forgets the materials and sheets of the last skin.</summary>
    internal static void Reset()
    {
        _materials = null;
        Upgraded.Clear();
    }

    /// <summary>The sheet to put on this material: the skin's own, or one moved to the current layout.</summary>
    internal static Texture2D Upgrade(Material material, Texture2D sheet, string sheetName)
    {
        float[][]? moved = MovedSprites(material);
        if (moved == null) return sheet;
        if (Upgraded.TryGetValue((sheet, material), out Texture2D done)) return done;

        Texture2D result = sheet;
        try
        {
            if (DrawnOnOldLayout(sheet, moved))
            {
                result = Move(sheet, moved);
                HkssPlugin.Log.LogInfo($"[Skins] {sheetName}.png uses the 1.5.78 layout; moved {moved.Length} sprite(s) to where the game reads them.");
            }
        }
        catch (Exception e)
        {
            HkssPlugin.Log.LogWarning($"[Skins] Could not update {sheetName}.png to the current layout: {e.Message}");
        }
        Upgraded[(sheet, material)] = result;
        return result;
    }

    private static float[][]? MovedSprites(Material material)
    {
        Dictionary<string, Dictionary<int, float[][]>> table = _table ??= LoadTable();
        if (table.Count == 0) return null;
        _materials ??= FindMaterials(table);
        return _materials.TryGetValue(material, out var at)
            && table[at.Collection].TryGetValue(at.Index, out float[][] sprites)
            ? sprites
            : null;
    }

    private static Dictionary<Material, (string, int)> FindMaterials(Dictionary<string, Dictionary<int, float[][]>> table)
    {
        var found = new Dictionary<Material, (string, int)>();
        foreach (tk2dSpriteCollectionData collection in Resources.FindObjectsOfTypeAll<tk2dSpriteCollectionData>())
        {
            if (collection == null || collection.materials == null) continue;
            string? name = table.ContainsKey(collection.spriteCollectionName ?? string.Empty) ? collection.spriteCollectionName
                : table.ContainsKey(collection.name) ? collection.name : null;
            if (name == null) continue;
            for (int i = 0; i < collection.materials.Length; i++)
            {
                Material? material = collection.materials[i];
                if (material != null && !found.ContainsKey(material)) found[material] = (name, i);
            }
        }
        return found;
    }

    private static Dictionary<string, Dictionary<int, float[][]>> LoadTable()
    {
        try
        {
            using Stream? stream = typeof(HkLegacyLayouts).Assembly.GetManifestResourceStream(ResourceName);
            if (stream == null)
            {
                HkssPlugin.Log.LogError($"[Skins] Embedded resource '{ResourceName}' not found.");
                return new();
            }
            using var reader = new StreamReader(stream);
            var raw = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<int, float[][]>>>(reader.ReadToEnd());
            return raw ?? new();
        }
        catch (Exception e)
        {
            HkssPlugin.Log.LogError($"[Skins] Could not read the 1.5.78 layout table: {e.Message}");
            return new();
        }
    }

    // A sheet on the old layout has paint where the moved sprites used to be and little where they
    // are now; a sheet made for the current build is the other way round.
    private static bool DrawnOnOldLayout(Texture2D sheet, float[][] moved)
    {
        Color32[] pixels = sheet.GetPixels32();
        int w = sheet.width, h = sheet.height;
        long oldPaint = 0, newPaint = 0;
        foreach (float[] s in moved)
        {
            newPaint += Paint(pixels, w, h, s, 0);
            oldPaint += Paint(pixels, w, h, s, 6);
        }
        return oldPaint > newPaint;
    }

    private static long Paint(Color32[] pixels, int w, int h, float[] s, int at)
    {
        long sum = 0;
        const int Steps = 8;
        for (int i = 0; i < Steps; i++)
        for (int j = 0; j < Steps; j++)
        {
            float u = (i + 0.5f) / Steps, v = (j + 0.5f) / Steps;
            float x = (s[at] + u * (s[at + 2] - s[at]) + v * (s[at + 4] - s[at])) * w;
            float y = (s[at + 1] + u * (s[at + 3] - s[at + 1]) + v * (s[at + 5] - s[at + 1])) * h;
            int px = Mathf.Clamp((int)x, 0, w - 1), py = Mathf.Clamp((int)y, 0, h - 1);
            sum += pixels[py * w + px].a;
        }
        return sum;
    }

    // Copies every moved sprite from its old rectangle to its current one, turning it when the
    // build stores it the other way round. Reads from the untouched sheet so overlaps do not mix.
    private static Texture2D Move(Texture2D sheet, float[][] moved)
    {
        int w = sheet.width, h = sheet.height;
        Color32[] source = sheet.GetPixels32();
        var target = (Color32[])source.Clone();
        foreach (float[] s in moved)
        {
            // Current corners in pixels, and the two edges they span.
            float nx = s[0] * w, ny = s[1] * h;
            float ax = s[2] * w - nx, ay = s[3] * h - ny, bx = s[4] * w - nx, by = s[5] * h - ny;
            float det = ax * by - ay * bx;
            if (Mathf.Abs(det) < 1e-3f) continue;
            float ox = s[6] * w, oy = s[7] * h;
            float cx = s[8] * w - ox, cy = s[9] * h - oy, dx = s[10] * w - ox, dy = s[11] * h - oy;

            float minX = Mathf.Min(nx, nx + ax, nx + bx, nx + ax + bx), maxX = Mathf.Max(nx, nx + ax, nx + bx, nx + ax + bx);
            float minY = Mathf.Min(ny, ny + ay, ny + by, ny + ay + by), maxY = Mathf.Max(ny, ny + ay, ny + by, ny + ay + by);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(minX), 0, w), x1 = Mathf.Clamp(Mathf.CeilToInt(maxX), 0, w);
            int y0 = Mathf.Clamp(Mathf.FloorToInt(minY), 0, h), y1 = Mathf.Clamp(Mathf.CeilToInt(maxY), 0, h);
            for (int y = y0; y < y1; y++)
            for (int x = x0; x < x1; x++)
            {
                float px = x + 0.5f - nx, py = y + 0.5f - ny;
                float u = (px * by - py * bx) / det, v = (ax * py - ay * px) / det;
                int sx = Mathf.Clamp((int)(ox + u * cx + v * dx), 0, w - 1);
                int sy = Mathf.Clamp((int)(oy + u * cy + v * dy), 0, h - 1);
                target[y * w + x] = source[sy * w + sx];
            }
        }
        var result = new Texture2D(w, h, TextureFormat.RGBA32, false) { name = sheet.name, wrapMode = TextureWrapMode.Clamp };
        result.SetPixels32(target);
        result.Apply(false, false);
        SkinTextures.TrackOwned(result);
        return result;
    }
}
