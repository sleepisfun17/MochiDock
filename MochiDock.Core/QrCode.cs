using System.Text;

namespace MochiDock.Core;

/// <summary>
/// Makes the QR code of a short text such as a link (ISO/IEC 18004: byte mode, error correction level M, versions 1 to 10). A true
/// module is dark. The quiet zone around it is up to whoever draws it (<see cref="QuietZone"/> modules on every side).
/// </summary>
public sealed class QrCode
{
    public const int QuietZone = 4, MaxVersion = 10;

    // Per version from 1: all codewords, the error correction ones in each block (level M), and the blocks.
    private static readonly int[] Codewords = [26, 44, 70, 100, 134, 172, 196, 242, 292, 346];
    private static readonly int[] EccPerBlock = [10, 16, 26, 18, 24, 16, 18, 22, 22, 26];
    private static readonly int[] Blocks = [1, 1, 1, 2, 2, 4, 4, 4, 5, 5];

    private readonly bool[,] _dark;
    private readonly bool[,] _fixed;   // finder, timing, alignment, format and version modules: never masked

    public int Version { get; }
    public int Size { get; }
    public int Mask { get; private set; }
    public bool this[int x, int y] => _dark[x, y];

    private QrCode(int version)
    {
        Version = version;
        Size = 17 + 4 * version;
        _dark = new bool[Size, Size];
        _fixed = new bool[Size, Size];
    }

    /// <summary>The code, or null when the text is empty or too long (213 bytes at most).</summary>
    public static QrCode? Create(string? text)
    {
        byte[] bytes = Encoding.UTF8.GetBytes(text ?? "");
        if (bytes.Length == 0) return null;
        int version = Enumerable.Range(1, MaxVersion).FirstOrDefault(v => 4 + CountBits(v) + bytes.Length * 8 <= DataCodewords(v) * 8);
        if (version == 0) return null;

        var code = new QrCode(version);
        code.DrawPatterns();
        code.DrawData(Interleave(Data(bytes, version), version));
        code.ApplyBestMask();
        return code;
    }

    private static int CountBits(int version) => version < 10 ? 8 : 16;
    private static int DataCodewords(int version) => Codewords[version - 1] - EccPerBlock[version - 1] * Blocks[version - 1];

    // ---- The bits ----

    private static byte[] Data(byte[] text, int version)
    {
        var bits = new List<bool>();
        void Add(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add((value >> i & 1) != 0); }
        int capacity = DataCodewords(version) * 8;
        Add(0b0100, 4);
        Add(text.Length, CountBits(version));
        foreach (byte b in text) Add(b, 8);
        Add(0, Math.Min(4, capacity - bits.Count));
        Add(0, (8 - bits.Count % 8) % 8);
        for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11) Add(pad, 8);

        var data = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++) if (bits[i]) data[i / 8] |= (byte)(0x80 >> i % 8);
        return data;
    }

    // Each block gets its own error correction; then the blocks' bytes are taken in turn.
    private static byte[] Interleave(byte[] data, int version)
    {
        int count = Blocks[version - 1], ecc = EccPerBlock[version - 1];
        int shortLength = data.Length / count, longBlocks = data.Length % count;
        byte[] divisor = Divisor(ecc);
        var blocks = new List<(byte[] Data, byte[] Ecc)>();
        for (int i = 0, at = 0; i < count; i++)
        {
            byte[] block = data[at..(at += shortLength + (i >= count - longBlocks ? 1 : 0))];
            blocks.Add((block, Remainder(block, divisor)));
        }
        var all = new List<byte>(Codewords[version - 1]);
        for (int i = 0; i <= shortLength; i++) all.AddRange(blocks.Where(b => i < b.Data.Length).Select(b => b.Data[i]));
        for (int i = 0; i < ecc; i++) all.AddRange(blocks.Select(b => b.Ecc[i]));
        return all.ToArray();
    }

    // Reed-Solomon over GF(2^8) with the polynomial 0x11D.
    private static byte Multiply(byte x, byte y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--) z = z << 1 ^ (z >> 7) * 0x11D ^ (y >> i & 1) * x;
        return (byte)z;
    }

    private static byte[] Divisor(int degree)
    {
        var result = new byte[degree];
        result[^1] = 1;
        byte root = 1;
        for (int i = 0; i < degree; i++, root = Multiply(root, 2))
            for (int j = 0; j < degree; j++)
                result[j] = (byte)(Multiply(result[j], root) ^ (j + 1 < degree ? result[j + 1] : 0));
        return result;
    }

    private static byte[] Remainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (byte b in data)
        {
            byte factor = (byte)(b ^ result[0]);
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[^1] = 0;
            for (int i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
        }
        return result;
    }

    // ---- The modules ----

    private void Set(int x, int y, bool dark) { _dark[x, y] = dark; _fixed[x, y] = true; }

    private void DrawPatterns()
    {
        for (int i = 0; i < Size; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); }
        foreach (var (cx, cy) in new[] { (3, 3), (Size - 4, 3), (3, Size - 4) })
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                    if (cx + dx >= 0 && cx + dx < Size && cy + dy >= 0 && cy + dy < Size)
                        Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not (2 or 4));

        int[] centers = Version == 1 ? [] : Version < 7 ? [6, Size - 7] : [6, 6 + (Size - 13) / 2, Size - 7];
        foreach (int cy in centers)
            foreach (int cx in centers)
            {
                if ((cx, cy) == (6, 6) || (cx, cy) == (6, Size - 7) || (cx, cy) == (Size - 7, 6)) continue;   // a finder is there
                for (int dy = -2; dy <= 2; dy++)
                    for (int dx = -2; dx <= 2; dx++) Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
            }

        DrawFormat(0);   // reserves the modules; drawn again with the chosen mask
        if (Version < 7) return;
        int rest = Version;
        for (int i = 0; i < 12; i++) rest = rest << 1 ^ (rest >> 11) * 0x1F25;
        int bits = Version << 12 | rest;
        for (int i = 0; i < 18; i++)
        {
            bool dark = (bits >> i & 1) != 0;
            int a = Size - 11 + i % 3, b = i / 3;
            Set(a, b, dark);
            Set(b, a, dark);
        }
    }

    private void DrawFormat(int mask)
    {
        int data = 0b00 << 3 | mask, rest = data;   // level M is 00
        for (int i = 0; i < 10; i++) rest = rest << 1 ^ (rest >> 9) * 0x537;
        int bits = (data << 10 | rest) ^ 0x5412;
        bool Bit(int i) => (bits >> i & 1) != 0;

        for (int i = 0; i <= 5; i++) Set(8, i, Bit(i));
        Set(8, 7, Bit(6));
        Set(8, 8, Bit(7));
        Set(7, 8, Bit(8));
        for (int i = 9; i < 15; i++) Set(14 - i, 8, Bit(i));
        for (int i = 0; i < 8; i++) Set(Size - 1 - i, 8, Bit(i));
        for (int i = 8; i < 15; i++) Set(8, Size - 15 + i, Bit(i));
        Set(8, Size - 8, true);
    }

    // In columns of two from the right, up and down in turn, around the fixed modules and the vertical timing line.
    private void DrawData(byte[] data)
    {
        int bit = 0;
        for (int right = Size - 1; right >= 1; right -= 2)
        {
            if (right == 6) right = 5;
            bool up = (right + 1 & 2) == 0;
            for (int step = 0; step < Size; step++)
                for (int j = 0; j < 2; j++)
                {
                    int x = right - j, y = up ? Size - 1 - step : step;
                    if (_fixed[x, y] || bit >= data.Length * 8) continue;
                    _dark[x, y] = (data[bit / 8] >> 7 - bit % 8 & 1) != 0;
                    bit++;
                }
        }
    }

    private static bool Inverts(int mask, int x, int y) => mask switch
    {
        0 => (x + y) % 2 == 0,
        1 => y % 2 == 0,
        2 => x % 3 == 0,
        3 => (x + y) % 3 == 0,
        4 => (x / 3 + y / 2) % 2 == 0,
        5 => x * y % 2 + x * y % 3 == 0,
        6 => (x * y % 2 + x * y % 3) % 2 == 0,
        _ => ((x + y) % 2 + x * y % 3) % 2 == 0
    };

    private void ApplyMask(int mask)
    {
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
                if (!_fixed[x, y] && Inverts(mask, x, y)) _dark[x, y] = !_dark[x, y];
    }

    private void ApplyBestMask()
    {
        int best = int.MaxValue;
        for (int mask = 0; mask < 8; mask++)
        {
            ApplyMask(mask);
            DrawFormat(mask);
            if (Penalty() is var penalty && penalty < best) (best, Mask) = (penalty, mask);
            ApplyMask(mask);   // the same again takes it off
        }
        ApplyMask(Mask);
        DrawFormat(Mask);
    }

    // The standard's four rules: long runs, 2 × 2 blocks, shapes like a finder, and an uneven share of dark modules.
    private int Penalty()
    {
        int penalty = 0, dark = 0;
        for (int a = 0; a < Size; a++)
            for (int direction = 0; direction < 2; direction++)
            {
                bool At(int b) => direction == 0 ? _dark[b, a] : _dark[a, b];
                bool Light(int from, int to) { for (int b = from; b < to; b++) if (b >= 0 && b < Size && At(b)) return false; return true; }
                for (int b = 0, run = 0; b < Size; b++)
                {
                    run = b > 0 && At(b) == At(b - 1) ? run + 1 : 1;
                    if (run == 5) penalty += 3; else if (run > 5) penalty++;
                    if (b + 7 <= Size && At(b) && !At(b + 1) && At(b + 2) && At(b + 3) && At(b + 4) && !At(b + 5) && At(b + 6)
                        && (Light(b - 4, b) || Light(b + 7, b + 11))) penalty += 40;
                }
            }
        for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                if (_dark[x, y]) dark++;
                if (x > 0 && y > 0 && _dark[x, y] == _dark[x - 1, y] && _dark[x, y] == _dark[x, y - 1] && _dark[x, y] == _dark[x - 1, y - 1]) penalty += 3;
            }
        return penalty + Math.Abs(dark * 20 - Size * Size * 10) / (Size * Size) * 10;
    }
}
