using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace MochiDock.Core;

/// <summary>
/// The token usage lines of one append-only JSONL log. Each <see cref="Update(string, Func{string, ValueTuple{DateTimeOffset?, AiTokenTotals, string?}?})"/>
/// reads only what was appended since the last one, so a long session log is not read again on every refresh.
/// Not thread safe.
/// </summary>
public sealed class AiTokenLog
{
    private readonly List<(DateTime? Utc, AiTokenTotals Tokens)> _entries = new();
    private readonly HashSet<string> _seen = new(StringComparer.Ordinal);
    private (DateTime? Utc, AiTokenTotals Tokens, string? Key)? _unfinished;
    private long _offset;

    /// <summary>Bytes of complete lines already read.</summary>
    public long BytesRead => _offset;

    public void Update(string path, Func<string, (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)?> parser)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        Update(stream, parser);
    }

    public void Update(Stream stream, Func<string, (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)?> parser)
    {
        if (!ContinuesFromOffset(stream))
        {
            _entries.Clear();
            _seen.Clear();
            _offset = 0;
        }
        _unfinished = null;
        stream.Position = _offset;

        var line = new MemoryStream();
        var buffer = new byte[64 * 1024];
        long position = _offset;
        int read;
        while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            int start = 0, newline;
            while ((newline = Array.IndexOf(buffer, (byte)'\n', start, read - start)) >= 0)
            {
                line.Write(buffer, start, newline - start);
                if (Parse(line, parser) is { } entry) Add(entry);
                line.SetLength(0);
                start = newline + 1;
                _offset = position + start;
            }
            line.Write(buffer, start, read - start);
            position += read;
        }

        // A last line without a newline may still be growing: count it now, and read it again next time.
        if (line.Length > 0) _unfinished = Parse(line, parser);
    }

    /// <summary>Today and 7-day totals. A line without a timestamp counts at the file's write time.</summary>
    public (AiTokenTotals Today, AiTokenTotals Week) Sum(DateTime fileWriteUtc, DateTime todayStartUtc, DateTime weekCutoffUtc)
    {
        var today = default(AiTokenTotals);
        var week = default(AiTokenTotals);
        void Count(DateTime? utc, AiTokenTotals tokens)
        {
            var at = utc ?? fileWriteUtc;
            if (at >= weekCutoffUtc) week = week.Add(tokens);
            if (at >= todayStartUtc) today = today.Add(tokens);
        }

        foreach (var (utc, tokens) in _entries) Count(utc, tokens);
        if (_unfinished is { } last && (last.Key is null || !_seen.Contains(last.Key))) Count(last.Utc, last.Tokens);
        return (today, week);
    }

    // A shorter file, or one without a line break where the last read ended, was rewritten.
    private bool ContinuesFromOffset(Stream stream)
    {
        if (_offset == 0) return true;
        if (stream.Length < _offset) return false;
        stream.Position = _offset - 1;
        return stream.ReadByte() == '\n';
    }

    private void Add((DateTime? Utc, AiTokenTotals Tokens, string? Key) entry)
    {
        // Claude Code repeats a message's full usage on each of its content-block lines.
        if (entry.Key is null || _seen.Add(entry.Key)) _entries.Add((entry.Utc, entry.Tokens));
    }

    private static (DateTime? Utc, AiTokenTotals Tokens, string? Key)? Parse(
        MemoryStream line, Func<string, (DateTimeOffset? Timestamp, AiTokenTotals Tokens, string? Key)?> parser)
    {
        var text = Encoding.UTF8.GetString(line.GetBuffer(), 0, (int)line.Length).Trim('\uFEFF', '\r', ' ');
        return text.Length > 0 && parser(text) is { } p ? (p.Timestamp?.UtcDateTime, p.Tokens, p.Key) : null;
    }
}
