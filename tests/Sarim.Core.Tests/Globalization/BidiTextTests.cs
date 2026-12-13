using System.Globalization;
using Sarim.Core.Globalization;

namespace Sarim.Core.Tests.Globalization;

/// <summary>
/// User-entered names (blocklists, schedules) are dropped into sentences of the other script. Without an isolate
/// the Unicode bidi algorithm lets an Arabic name capture the neighbouring digits and punctuation of an English
/// sentence ("Blocks 40 ,التواصل الاجتماعي hours a week"), and vice versa.
/// </summary>
public class BidiTextTests
{
    private const char Fsi = '⁨';
    private const char Pdi = '⁩';

    [Fact]
    public void Isolate_wraps_the_name_in_first_strong_isolate_and_pop_directional_isolate()
    {
        Assert.Equal($"{Fsi}Social media{Pdi}", BidiText.Isolate("Social media"));
        Assert.Equal($"{Fsi}التواصل الاجتماعي{Pdi}", BidiText.Isolate("التواصل الاجتماعي"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Isolate_leaves_missing_names_empty(string? name) => Assert.Equal("", BidiText.Isolate(name));

    [Fact]
    public void Isolate_is_idempotent()
    {
        var once = BidiText.Isolate("العمل");
        Assert.Equal(once, BidiText.Isolate(once));
    }

    [Fact]
    public void Isolate_strips_bidi_controls_typed_into_the_name_so_it_cannot_escape_its_isolate()
    {
        // A stray PDI or RLO inside the name would close the isolate early or reverse the rest of the sentence.
        var isolated = BidiText.Isolate("a⁩b‮c⁦d‬e");

        Assert.Equal($"{Fsi}abcde{Pdi}", isolated);
    }

    [Fact]
    public void Arabic_name_inside_an_english_sentence_stays_between_its_own_isolates()
    {
        var text = string.Format(CultureInfo.InvariantCulture, "Blocks {0}, {1} a week", BidiText.Isolate("التواصل الاجتماعي"), "40 hours");

        Assert.Equal($"Blocks {Fsi}التواصل الاجتماعي{Pdi}, 40 hours a week", text);
        // The digits and comma sit outside the isolate, in the English sentence's own run.
        Assert.True(text.IndexOf(Pdi) < text.IndexOf(", 40", StringComparison.Ordinal));
    }

    [Fact]
    public void English_name_inside_an_arabic_sentence_stays_between_its_own_isolates()
    {
        var text = string.Format(CultureInfo.InvariantCulture, "تحجب «{0}»، {1} أسبوعيًا", BidiText.Isolate("Social media 2"), "40 ساعة");

        Assert.Equal($"تحجب «{Fsi}Social media 2{Pdi}»، 40 ساعة أسبوعيًا", text);
    }

    [Fact]
    public void Isolates_balance_in_a_sentence_with_several_names()
    {
        var text = $"{BidiText.Isolate("Work")} → {BidiText.Isolate("العمل")}";

        Assert.Equal(text.Count(c => c == Fsi), text.Count(c => c == Pdi));
        Assert.Equal(2, text.Count(c => c == Fsi));
    }
}
