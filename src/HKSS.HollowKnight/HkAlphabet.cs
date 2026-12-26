using System;
using System.Text;
using HarmonyLib;
using HKSS.Core;
using HKSS.Unity;

namespace HKSS.HollowKnight;

internal static class HkAlphabet
{
    internal const long FirstLetterId = IdSpace.HollowKnightBlockStart + 56_500;
    private static bool _enabled;
    private static int _owned;
    private static int _needed;
    private static string _phrase = string.Empty;
    private static bool _completed;

    internal static string? Summary { get; private set; }

    internal static void Install(Harmony harmony)
    {
        var languageGet = AccessTools.Method(typeof(Language.Language), nameof(Language.Language.Get),
            new[] { typeof(string), typeof(string) });
        if (languageGet != null)
            harmony.Patch(languageGet, postfix: new HarmonyMethod(typeof(HkAlphabet), nameof(FilterGameText)));
    }

    internal static void Configure(HkSlotOptions options)
    {
        _enabled = options.HKAlphabetMode;
        _phrase = options.Goal == GoalsLookup.SpellingBee ? options.HKSpellingBeePhrase ?? string.Empty : string.Empty;
        _needed = 0;
        foreach (char character in _phrase)
        {
            int index = AlphabetTextFilter.GetLetterIndex(character);
            if (index >= 0)
                _needed |= 1 << index;
        }

        if (_enabled)
        {
            RunState state = HkssPlugin.State.Load();
            _owned = state.HkAlphabetMask;
            _completed = state.HkGoalCompleted;
        }
        RefreshSummary();
        CompleteIfReady();
    }

    internal static bool TryGrant(long itemId)
    {
        long offset = itemId - FirstLetterId;
        if (offset is < 0 or >= 26)
            return false;
        int letter = 1 << (int)offset;
        if ((_owned & letter) == 0)
        {
            HkssPlugin.State.UpdateStats(state => state.HkAlphabetMask |= letter);
            _owned |= letter;
            RefreshSummary();
        }
        CompleteIfReady();
        return true;
    }

    private static void CompleteIfReady()
    {
        if (!_enabled || _completed || _needed == 0 || (_owned & _needed) != _needed)
            return;
        HkGoalModule.DeclareHkGoalComplete();
        _completed = true;
    }

    private static void RefreshSummary()
    {
        if (!_enabled)
        {
            Summary = null;
            return;
        }
        int count = 0;
        for (int i = 0; i < 26; i++)
            count += (_owned >> i) & 1;
        if (_needed == 0)
        {
            Summary = $"Alphabet letters: {count}/26";
            return;
        }
        var puzzle = new StringBuilder(_phrase.Length);
        foreach (char character in _phrase)
        {
            int index = AlphabetTextFilter.GetLetterIndex(character);
            puzzle.Append(index < 0 || (_owned & (1 << index)) != 0 ? character : '_');
        }
        Summary = $"Spelling Bee: {puzzle} ({count}/26 letters)";
    }

    private static void FilterGameText(string __0, string __1, ref string __result)
    {
        if (!_enabled || _owned == AlphabetTextFilter.FullMask || !AutoLoad.IsReady
            || GameManager.UnsafeInstance?.IsGameplayScene() != true)
            return;
        if (__1 is "MainMenu" or "Options" or "UI" or "Error" or "IC"
            || (__1 == "Prompts" && __0 is "YES" or "NO"))
            return;
        __result = AlphabetTextFilter.Filter(__result, _owned);
    }
}
