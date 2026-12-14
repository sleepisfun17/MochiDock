using System.Text.RegularExpressions;

namespace MochiDock.Core;

/// <summary>
/// Finds the one-time / verification code in a mail's subject and preview text, for the Email card's Copy Code button.
/// Every plausible token is scored (a token right after "code:" beats a hyphenated fragment elsewhere in the mail), and
/// links, addresses and domains are removed first so their fragments can never win. Returns null when nothing qualifies.
/// </summary>
public static class VerificationCodeExtractor
{
    // A mail must mention a code at all; otherwise no number in it is treated as one.
    static readonly Regex TriggerKeywords = new(
        @"\b(?:(?<!(?:source|bar|qr|zip|postal|area|country|color|colour|error|status|exit|return|http|promo|coupon|discount|referral)\s+)code(?!\s+(?:review|base|quality|style|block|snippet))|verification|verify|verifikasi|otp|passcode|security\s*code|pin|kode|one-time|auth|token)\b" +
        @"|(?:認証コード|確認コード|セキュリティコード|(?<!\p{IsKatakana})コード(?!\p{IsKatakana})|認証番号|確認番号|暗証番号|ワンタイム|パスコード|ログイン" +
        @"|验证码|驗證碼|校验码|動態碼|动态码" +
        @"|인증\s*코드|인증\s*번호|보안\s*코드|코드)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    // Words whose next few tokens are taken as "the code" ("code: 110445", "kode verifikasi Anda 5521", "OTP 849201", "コード「852010」").
    static readonly Regex LabelKeywords = new(
        @"\b(?:(?<!(?:source|bar|qr|zip|postal|area|country|color|colour|error|status|exit|return|http|promo|coupon|discount|referral)\s+)code(?!\s+(?:review|base|quality|style|block|snippet))|otp|passcode|pin|kode|token)\b" +
        @"|(?:認証コード|確認コード|セキュリティコード|(?<!\p{IsKatakana})コード(?!\p{IsKatakana})|認証番号|確認番号|暗証番号|パスコード" +
        @"|验证码|驗證碼|校验码" +
        @"|인증\s*코드|인증\s*번호|코드)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    static readonly Regex Urls = new(@"(?:https?://|www\.)\S+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    static readonly Regex EmailAddresses = new(@"\S+@\S+", RegexOptions.CultureInvariant);
    static readonly Regex Domains = new(@"\b(?:[\w-]+\.)+[A-Za-z]{2,}\b(?:/\S*)?", RegexOptions.CultureInvariant);

    static readonly Regex Tokens = new(@"[A-Za-z0-9]+(?:-[A-Za-z0-9]+)?", RegexOptions.CultureInvariant);
    static readonly Regex Digits = new(@"^\d{4,8}$", RegexOptions.CultureInvariant);
    static readonly Regex Formatted = new(@"^(?:[A-Z0-9]{2,4}-[A-Z0-9]{3,8}|G-\d{4,8})$", RegexOptions.CultureInvariant);
    static readonly Regex MixedUpper = new(@"^(?=[A-Z0-9]*\d)(?=[A-Z0-9]*[A-Z])[A-Z0-9]{5,8}$", RegexOptions.CultureInvariant);

    const int LabelledScore = 100, FormattedScore = 70, DigitsScore = 40;
    const int KeywordBeforeBonus = 30, KeywordAfterBonus = 10, RepeatedBonus = 15, SubjectBonus = 10, BracketBonus = 20;
    const int KeywordWindow = 80, LabelLookahead = 3;

    static readonly string[] CurrencyMarks = { "$", "€", "£", "¥", "￥", "rp", "idr", "usd", "jpy", "eur" };

    public static string? Extract(string? subject, string? body, DateTime? receivedAt = null)
    {
        string cleanSubject = Clean(subject);
        string text = (cleanSubject + " \n " + Clean(body)).Trim();
        if (text.Length == 0 || !TriggerKeywords.IsMatch(text)) return null;
        int subjectEnd = cleanSubject.Length;

        var tokens = Tokens.Matches(text).Cast<Match>().ToList();
        var keywordSpans = TriggerKeywords.Matches(text).Cast<Match>().Select(m => (Start: m.Index, End: m.Index + m.Length)).ToList();
        var scores = new Dictionary<string, (int Score, int Index)>(StringComparer.Ordinal);

        void Offer(Match token, int score)
        {
            if (token.Index < subjectEnd) score += SubjectBonus;
            if (!scores.TryGetValue(token.Value, out var best) || score > best.Score)
                scores[token.Value] = (score, best.Score == 0 ? token.Index : Math.Min(best.Index, token.Index));
            else if (token.Index < best.Index)
                scores[token.Value] = (best.Score, token.Index);
        }

        // Labelled: the first code-like token within a few tokens after "code", "OTP", "kode", ...
        foreach (Match label in LabelKeywords.Matches(text))
        {
            int labelEnd = label.Index + label.Length;
            int seen = 0;
            foreach (var token in tokens.Where(t => t.Index >= labelEnd))
            {
                if (seen++ >= LabelLookahead) break;
                if (IsCode(text, token)) { Offer(token, LabelledScore - 5 * (seen - 1)); break; }
            }
        }

        // Everything else that looks like a code, weighted by how close it is to a keyword.
        string? mmdd = receivedAt?.ToString("MMdd");
        string? yyyymmdd = receivedAt?.ToString("yyyyMMdd");
        foreach (var token in tokens)
        {
            if (!IsCode(text, token)) continue;
            if (Digits.IsMatch(token.Value))
            {
                if (token.Value == mmdd || token.Value == yyyymmdd) continue;
                bool nearBefore = keywordSpans.Any(k => k.End <= token.Index && token.Index - k.End <= KeywordWindow);
                bool nearAfter = !nearBefore && keywordSpans.Any(k => k.Start >= token.Index + token.Length && k.Start - (token.Index + token.Length) <= KeywordWindow);
                bool inBrackets = IsInCjkBrackets(text, token);
                if (!nearBefore && !nearAfter && !inBrackets) continue;

                int score = DigitsScore;
                if (nearBefore) score += KeywordBeforeBonus;
                else if (nearAfter) score += KeywordAfterBonus;
                if (inBrackets) score += BracketBonus;
                Offer(token, score);
            }
            else Offer(token, FormattedScore);
        }

        if (scores.Count == 0) return null;
        foreach (var value in tokens.Where(t => scores.ContainsKey(t.Value)).GroupBy(t => t.Value).Where(g => g.Count() > 1).Select(g => g.Key))
            scores[value] = (scores[value].Score + RepeatedBonus, scores[value].Index);

        return scores.OrderByDescending(s => s.Value.Score).ThenBy(s => s.Value.Index).First().Key;
    }

    /// <summary>Links, email addresses and domains are blanked so fragments of them are never offered as a code.</summary>
    static string Clean(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        text = NormalizeFullWidth(text);
        text = Urls.Replace(text, " ");
        text = EmailAddresses.Replace(text, " ");
        return Domains.Replace(text, " ").Trim();
    }

    static string NormalizeFullWidth(string text)
    {
        var chars = text.ToCharArray();
        bool changed = false;
        for (int i = 0; i < chars.Length; i++)
        {
            char c = chars[i];
            if (c is >= '\uFF10' and <= '\uFF19') { chars[i] = (char)('0' + (c - '\uFF10')); changed = true; }
            else if (c is >= '\uFF21' and <= '\uFF3A') { chars[i] = (char)('A' + (c - '\uFF21')); changed = true; }
            else if (c is >= '\uFF41' and <= '\uFF5A') { chars[i] = (char)('a' + (c - '\uFF41')); changed = true; }
        }
        return changed ? new string(chars) : text;
    }

    static bool IsInCjkBrackets(string text, Match token)
    {
        int before = token.Index - 1, after = token.Index + token.Length;
        if (before < 0 || after >= text.Length) return false;
        return (text[before], text[after]) is ('「', '」') or ('【', '】') or ('『', '』') or ('［', '］') or ('（', '）');
    }

    static bool IsCode(string text, Match token)
    {
        string value = token.Value;
        if (Digits.IsMatch(value))
            return !IsYear(value) && !IsPartOfLargerNumber(text, token) && !IsMoney(text, token);
        // Hyphenated or mixed codes must not contain lowercase letters: that rules out words ("one-time", "sign-up") and link fragments.
        return Formatted.IsMatch(value) && value.Any(char.IsDigit) || MixedUpper.IsMatch(value);
    }

    static bool IsYear(string digits) => digits.Length == 4 && int.TryParse(digits, out int year) && year is >= 1970 and <= 2050;

    // Times, dates, decimals, percentages and phone-number groups: "21:14", "2026/11/19", "1.50", "15%", "+62 812 3456".
    static bool IsPartOfLargerNumber(string text, Match token)
    {
        int before = token.Index - 1, after = token.Index + token.Length;
        char prev = before >= 0 ? text[before] : ' ';
        char next = after < text.Length ? text[after] : ' ';
        if (prev is ':' or '/' or '+' || next is ':' or '/' or '%') return true;
        if ((prev is '.' or ',') && before > 0 && char.IsDigit(text[before - 1])) return true;
        if ((next is '.' or ',') && after + 1 < text.Length && char.IsDigit(text[after + 1])) return true;
        // A digit group separated by a single space ("812 3456 7890") is a phone number, not a code.
        if (prev == ' ' && before > 0 && char.IsDigit(text[before - 1])) return true;
        if (next == ' ' && after + 1 < text.Length && char.IsDigit(text[after + 1])) return true;
        return false;
    }

    static bool IsMoney(string text, Match token)
    {
        int after = token.Index + token.Length;
        if (after < text.Length && text[after] == '円') return true;
        int start = Math.Max(0, token.Index - 5);
        string lead = text.Substring(start, token.Index - start).ToLowerInvariant();
        return CurrencyMarks.Any(mark => lead.TrimEnd().EndsWith(mark, StringComparison.Ordinal));
    }
}
