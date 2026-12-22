namespace MochiDock.Core;

public sealed record DropFile(string Name, long Size);
public static class PhoneDropPolicy
{
    public const long MaxFileBytes = 512L * 1024 * 1024;
    public const long MaxBatchBytes = 1024L * 1024 * 1024;
    /// <summary>Text is for the clipboard, so it has the clipboard history's limit. As JSON it can be up to six times as large.</summary>
    public const int MaxTextLength = ClipboardPolicy.MaxTextLength, MaxTextRequestBytes = MaxTextLength * 6 + 64;

    /// <summary>Text from the phone as it goes on the clipboard: Windows line ends, no null characters, nothing around it.</summary>
    public static string CleanText(string? text)
    {
        text = (text ?? "").Replace("\0", "").Trim();
        if (text.Length == 0) throw new ArgumentException("Type or paste some text first.");
        if (text.Length > MaxTextLength) throw new ArgumentException($"The text can have at most {MaxTextLength:N0} characters.");
        return text.ReplaceLineEndings("\r\n");
    }
    public static DropFile[] Validate(IReadOnlyList<DropFile> files)
    {
        if (files.Count is < 1 or > 10) throw new ArgumentException("Choose between 1 and 10 files.");
        long total = 0;
        var result = new List<DropFile>();
        foreach (var file in files)
        {
            if (file is null) throw new ArgumentException("Invalid file entry.");
            if (file.Size < 0 || file.Size > MaxFileBytes) throw new ArgumentException("Each file must be at most 512 MiB.");
            total += file.Size;
            if (total > MaxBatchBytes) throw new ArgumentException("The request exceeds 1 GiB.");
            result.Add(file with { Name = SafeName(file.Name) });
        }
        return result.ToArray();
    }
    /// <summary>The header that makes a browser save a file under its own name, also when the name is not plain English.</summary>
    public static string ContentDisposition(string name)
    {
        string plain = new(name.Select(c => c is < ' ' or > '~' or '"' or '\\' or '%' ? '_' : c).ToArray());
        return $"attachment; filename=\"{plain}\"; filename*=UTF-8''{Uri.EscapeDataString(name)}";
    }
    public static string SafeName(string name)
    {
        name = (name ?? "").Replace('\\', '/').Split('/').Last();
        name = new string(name.Select(c => c < 32 || "<>:\"/\\|?*".Contains(c) || char.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.Format ? '_' : c).ToArray()).Trim().TrimEnd('.',' ');
        if (name.Length > 160) name = name[..160].TrimEnd('.',' ');
        if (string.IsNullOrWhiteSpace(name)) name = "upload";
        string stem = name.Split('.')[0].ToUpperInvariant();
        if (new[] { "CON", "PRN", "AUX", "NUL" }.Contains(stem) || (stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && stem[3] is >= '1' and <= '9')) name = "_" + name;
        return name;
    }
}
