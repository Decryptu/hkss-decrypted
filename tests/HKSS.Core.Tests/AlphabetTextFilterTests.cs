using HKSS.Core;
using Xunit;

namespace HKSS.Core.Tests;

public sealed class AlphabetTextFilterTests
{
    [Fact]
    public void HidesMissingLettersWithoutChangingRichTextTags()
    {
        int mask = 1 << AlphabetTextFilter.GetLetterIndex('A');
        Assert.Equal("<color=#fff>A-a !</color>", AlphabetTextFilter.Filter("<color=#fff>A-ab G!</color>", mask));
    }

    [Fact]
    public void AllLettersRestoreTheOriginalText()
    {
        const string text = "Hallownest: 100%!";
        Assert.Equal(text, AlphabetTextFilter.Filter(text, AlphabetTextFilter.FullMask));
    }
}
