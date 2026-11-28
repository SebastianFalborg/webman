using WebMan.Hub;

namespace WebMan.Hub.Tests;

public class EmotesTests
{
    [Theory]
    [InlineData(":)")]
    [InlineData(":D")]
    [InlineData(";)")]
    [InlineData("<3")]
    [InlineData("xD")]
    public void Whitelist_contains_classics(string emote) =>
        Assert.Contains(emote, Emotes.All);

    [Theory]
    [InlineData("hello")]
    [InlineData("heil hitler")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData(":D extra text")]
    [InlineData("")]
    public void Free_text_is_not_a_valid_emote(string text) =>
        Assert.DoesNotContain(text, Emotes.All);

    [Fact]
    public void Palette_matches_whitelist() =>
        Assert.Equal(Emotes.All.OrderBy(e => e, StringComparer.Ordinal),
            Emotes.Palette.OrderBy(e => e, StringComparer.Ordinal));
}
