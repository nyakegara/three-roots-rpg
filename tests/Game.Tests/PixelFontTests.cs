using Game.MonoGame;
using Xunit;

namespace Game.Tests;

public sealed class PixelFontTests
{
    [Theory]
    [InlineData('—')]
    [InlineData('–')]
    [InlineData('−')]
    public void DialogueDashes_UseTheExistingDashGlyph(char character)
    {
        Assert.NotNull(PixelFont.GetGlyph(character));
        Assert.Equal(PixelFont.GetGlyph('-'), PixelFont.GetGlyph(character));
    }

    [Fact]
    public void ExclamationMark_HasASevenRowGlyphWithSeparateDot()
    {
        var rows = Assert.IsAssignableFrom<IReadOnlyList<string>>(PixelFont.GetGlyph('!'));
        Assert.Equal(7, rows.Count);
        Assert.All(rows, row => Assert.Equal(5, row.Length));
        Assert.Equal("00000", rows[5]);
        Assert.Equal("00100", rows[6]);
    }

    [Theory]
    [InlineData('Й', 'И', "00100")]
    [InlineData('Ё', 'Е', "00000")]
    public void Accents_KeepTheFullCapitalBelowThem(char letter, char capital, string secondRow)
    {
        var rows = PixelFont.GetGlyph(letter)!;
        Assert.Equal("01010", rows[0]);
        Assert.Equal(secondRow, rows[1]);
        Assert.Equal(PixelFont.GetGlyph(capital)!, rows.Skip(2));
    }

    [Theory]
    [InlineData('й', 'Й')]
    [InlineData('ё', 'Ё')]
    [InlineData('a', 'A')]
    public void GlyphLookup_PreservesUppercaseRendering(char lower, char upper) =>
        Assert.Equal(PixelFont.GetGlyph(upper), PixelFont.GetGlyph(lower));
}
