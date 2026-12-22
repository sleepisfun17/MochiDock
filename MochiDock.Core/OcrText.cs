using System.Text;

namespace MochiDock.Core;

/// <summary>Turns what Windows reads in an image (lines of words) into text, and picks between the results of two languages.</summary>
public static class OcrText
{
    /// <summary>One line per line read. Words get a space between them, except where both sides are Chinese, Japanese or Korean script without spaces.</summary>
    public static string Join(IEnumerable<IReadOnlyList<string>> lines)
    {
        var text = new StringBuilder();
        foreach (var words in lines)
        {
            var line = new StringBuilder();
            foreach (string word in words)
            {
                if (word.Length == 0) continue;
                if (line.Length > 0 && !(IsUnspaced(line[^1]) && IsUnspaced(word[0]))) line.Append(' ');
                line.Append(word);
            }
            if (line.Length == 0) continue;
            if (text.Length > 0) text.Append('\n');
            text.Append(line);
        }
        return text.ToString();
    }

    /// <summary>
    /// The text to use when the image was read in the user's own language and in others: the first other result that is mostly
    /// East Asian script, because a Latin reader turns such text into nonsense. Otherwise the user's own language.
    /// </summary>
    public static string Choose(string own, IEnumerable<string> others) =>
        EastAsianShare(own) >= MostlyEastAsian ? own : others.FirstOrDefault(o => EastAsianShare(o) >= MostlyEastAsian) ?? own;

    private const double MostlyEastAsian = 0.4;

    private static double EastAsianShare(string text)
    {
        int letters = text.Count(char.IsLetterOrDigit);
        return letters < 2 ? 0 : text.Count(c => IsUnspaced(c) && char.IsLetter(c) || IsHangul(c)) / (double)letters;
    }

    private static bool IsHangul(char c) => c is >= '\uAC00' and <= '\uD7A3';

    // CJK punctuation, kana, ideographs and full-width forms. Korean is left out: it writes spaces.
    private static bool IsUnspaced(char c) => c is >= '\u3000' and <= '\u30FF' or >= '\u3400' and <= '\u9FFF' or >= '\uF900' and <= '\uFAFF' or >= '\uFF00' and <= '\uFFEF';
}
