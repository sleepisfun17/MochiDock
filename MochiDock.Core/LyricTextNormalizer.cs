using System.Text;

namespace MochiDock.Core;

public static class LyricTextNormalizer
{
    public static string NormalizeDisplayLine(string? line)
    {
        if (string.IsNullOrEmpty(line))
            return "";

        StringBuilder? sb = null;
        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            char normalized = NormalizeChar(c);
            if (normalized != c)
            {
                sb ??= new StringBuilder(line.Length).Append(line, 0, i);
                sb.Append(normalized);
            }
            else if (sb != null)
            {
                sb.Append(c);
            }
        }

        return sb?.ToString() ?? line;
    }

    private static char NormalizeChar(char c)
    {
        if (c == '\u3000')
            return ' ';

        if ((c >= '\uFF10' && c <= '\uFF19') || // Fullwidth 0-9
            (c >= '\uFF21' && c <= '\uFF3A') || // Fullwidth A-Z
            (c >= '\uFF41' && c <= '\uFF5A'))   // Fullwidth a-z
        {
            return (char)(c - 0xFEE0);
        }

        return c switch
        {
            '！' => '!',
            '？' => '?',
            '＇' => '\'',
            '＂' => '"',
            '（' => '(',
            '）' => ')',
            '：' => ':',
            '；' => ';',
            '－' => '-',
            '～' => '~',
            '＆' => '&',
            '＋' => '+',
            '＝' => '=',
            '／' => '/',
            _ => c,
        };
    }
}
