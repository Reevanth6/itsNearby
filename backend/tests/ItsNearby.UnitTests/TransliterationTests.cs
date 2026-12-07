using ItsNearby.Modules.Search;

namespace ItsNearby.UnitTests;

/// <summary>
/// 01 §3.2 step 4, DB-00.13 (ST-031): Kannada in Latin letters as people type it, and the spelling-tolerant sound
/// key that makes "nalli", "nali" and "ನಲ್ಲಿ" one word.
/// </summary>
public sealed class TransliterationTests
{
    [Theory]
    [InlineData("ನಲ್ಲಿ", "nalli")] // a virama joins the consonants (SRCH-02.1)
    [InlineData("ಹತ್ತಿರ", "hattira")]
    [InlineData("ರಿಪೇರಿ", "riperi")] // the long e is written e
    [InlineData("ಬೆಂಗಳೂರು", "bengalooru")] // anusvara before ಗ is n; the long u is oo
    [InlineData("ಪ್ಲಂಬರ್", "plambar")] // anusvara before ಬ is m
    [InlineData("ಮಲ್ಲೇಶ್ವರಂ", "malleshvaram")] // anusvara at the end is m
    [InlineData("ದುಃಖ", "duhkha")] // visarga is h
    [InlineData("ಆನೆ ಈಶ", "aane eesha")] // independent vowels
    [InlineData("ಫ಼ೋನ್", "fon")] // ಫ with a nukta is f
    [InlineData("ಜ಼ೀರೋ", "zeero")] // ಜ with a nukta is z
    [InlineData("ಕ಼", "ka")] // a nukta on another consonant changes nothing
    [InlineData("ಫ಼", "fa")] // a nukta at the end
    [InlineData("ನ", "na")] // the inherent vowel at the end
    [InlineData("ನಲ್ಲಿ 2 tap", "nalli 2 tap")] // other characters pass through
    [InlineData("ಽ೧", "")] // other Kannada characters (avagraha, digits) are dropped
    public void ToLatin_writes_kannada_as_it_is_typed(string kannada, string expected)
    {
        Assert.Equal(expected, KannadaTransliterator.ToLatin(kannada));
    }

    [Theory]
    [InlineData("nalli", "nali")] // doubled letters
    [InlineData("ನಲ್ಲಿ", "nali")] // Kannada through its Latin spelling
    [InlineData("hattira", "hatira")]
    [InlineData("hathira", "hatira")] // an aspirate loses its h
    [InlineData("ಹತ್ತಿರ", "hatira")]
    [InlineData("bengalooru", "bengaluru")] // long vowels
    [InlineData("ಬೆಂಗಳೂರು", "bengaluru")]
    [InlineData("phone", "fone")]
    [InlineData("chhole", "cole")]
    [InlineData("Tap  Repair!", "tap repair")]
    [InlineData("whitefield", "vhitefield")] // w is v
    [InlineData("zeera", "jira")] // z is j
    [InlineData("quick", "kuik")] // q is k, ck is k
    [InlineData("xerox", "kseroks")]
    [InlineData("1100", "1100")] // doubled digits stay
    [InlineData("fans", "fan")] // English plurals are singular
    [InlineData("groceries", "grocery")]
    [InlineData("switches", "svitc")]
    [InlineData("brushes", "brus")]
    [InlineData("boxes", "boks")]
    [InlineData("glasses", "glas")]
    [InlineData("quizzes", "kuij")]
    [InlineData("glass", "glas")] // not a plural
    [InlineData("gas", "gas")] // too short to be a plural
    [InlineData("-- !", "")] // no letters
    public void SoundKey_makes_spelling_variants_equal(string text, string expected)
    {
        Assert.Equal(expected, SoundKey.Of(text));
    }

    [Theory]
    [InlineData("nalli", "nali")]
    [InlineData("ನಲ್ಲಿ", "nalli")]
    [InlineData("kolaayi", "ಕೊಳಾಯಿ")]
    [InlineData("fan", "fans")]
    [InlineData("vaitfild", "ವೈಟ್ಫೀಲ್ಡ್")]
    public void Variants_typed_differently_have_one_key(string typed, string other)
    {
        Assert.Equal(SoundKey.Of(other), SoundKey.Of(typed));
    }
}
