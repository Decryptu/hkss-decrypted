namespace HKSS.Core;

public enum ChallengeEffect
{
    Darkness = 1,
    Stagger,
    CurrencySpill,
    WeakenedWeapon,
    ForwardAttacksOnly,
    DoubleEnemy,
}

public static class ChallengeItems
{
    // Keep these IDs aligned with apworld/hkss/challenge_traps.py.
    public const long FirstId = IdSpace.ComboBlockStart + 50_101;
    public const int EffectCount = (int)ChallengeEffect.DoubleEnemy;

    public static bool TryGet(long itemId, out ChallengeEffect effect)
    {
        if (itemId < FirstId || itemId >= FirstId + EffectCount)
        {
            effect = default;
            return false;
        }
        effect = (ChallengeEffect)(itemId - FirstId + 1);
        return true;
    }

    public static string Describe(ChallengeEffect effect) => effect switch
    {
        ChallengeEffect.Darkness => "Darkness",
        ChallengeEffect.Stagger => "Stagger",
        ChallengeEffect.CurrencySpill => "Currency Spill",
        ChallengeEffect.WeakenedWeapon => "Weakened Weapon",
        ChallengeEffect.ForwardAttacksOnly => "Forward Attacks Only",
        ChallengeEffect.DoubleEnemy => "Double Enemy",
        _ => throw new System.ArgumentOutOfRangeException(nameof(effect)),
    };
}
