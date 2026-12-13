using System.Globalization;
using Sarim.Core.Globalization;

namespace Sarim.Core.Tests.Globalization;

/// <summary>
/// User-entered names (blocklists, schedules) are dropped into sentences of the other script. Without isolation
/// the Unicode bidi algorithm lets an Arabic name capture the neighbouring digits and punctuation of an English
/// sentence ("Blocks 40 ,التواصل الاجتماعي hours a week"), and vice versa.
/// </summary>
public class BidiTextTests
{
    private const char Fsi = '\u2068';
    private const char Pdi = '\u2069';
    private const char Lrm = '\u200E';
    private const char Rlm = '\u200F';

    [Fact]
    public void Isolate_wraps_the_name_in_fsi_pdi_with_the_sentence_direction_mark_on_both_sides()
    {
        Assert.Equal($"{Lrm}{Fsi}التواصل الاجتماعي{Pdi}{Lrm}", BidiText.Isolate("التواصل الاجتماعي"));
        Assert.Equal($"{Rlm}{Fsi}Social media{Pdi}{Rlm}", BidiText.Isolate("Social media", rightToLeftContext: true));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("\u2069\u200E")]
    public void Isolate_leaves_missing_names_empty(string? name) => Assert.Equal("", BidiText.Isolate(name));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Isolate_is_idempotent(bool rightToLeft)
    {
        var once = BidiText.Isolate("العمل 2", rightToLeft);
        Assert.Equal(once, BidiText.Isolate(once, rightToLeft));
    }

    [Fact]
    public void Isolate_strips_bidi_controls_typed_into_the_name_so_it_cannot_escape_its_island()
    {
        // A stray PDI, RLO or mark inside the name would close the isolate early or reverse the rest of the sentence.
        var isolated = BidiText.Isolate("a\u2069b\u202Ec\u2066d\u202Ce\u200Ff\u061Cg");

        Assert.Equal($"{Lrm}{Fsi}abcdefg{Pdi}{Lrm}", isolated);
    }

    [Fact]
    public void Arabic_name_inside_an_english_sentence_is_closed_by_a_left_to_right_mark_before_the_digits()
    {
        var text = string.Format(CultureInfo.InvariantCulture, "Blocks {0}, {1} a week", BidiText.Isolate("التواصل الاجتماعي"), "40 hours");

        Assert.Equal($"Blocks {Lrm}{Fsi}التواصل الاجتماعي{Pdi}{Lrm}, 40 hours a week", text);
        // The last strong character before ", 40" is the LRM, so the comma and digits stay in the English run.
        Assert.Equal(Lrm, text[text.IndexOf(", 40", StringComparison.Ordinal) - 1]);
    }

    [Fact]
    public void English_name_inside_an_arabic_sentence_is_closed_by_a_right_to_left_mark()
    {
        var text = string.Format(CultureInfo.InvariantCulture, "تحجب «{0}»، {1} أسبوعيًا", BidiText.Isolate("Social media 2", rightToLeftContext: true), "40 ساعة");

        Assert.Equal($"تحجب «{Rlm}{Fsi}Social media 2{Pdi}{Rlm}»، 40 ساعة أسبوعيًا", text);
        Assert.Equal(Rlm, text[text.IndexOf("»", StringComparison.Ordinal) - 1]);
    }

    [Fact]
    public void Isolates_balance_in_a_sentence_with_several_names()
    {
        var text = $"{BidiText.Isolate("Work")} → {BidiText.Isolate("العمل")}";

        Assert.Equal(text.Count(c => c == Fsi), text.Count(c => c == Pdi));
        Assert.Equal(2, text.Count(c => c == Fsi));
    }
}
