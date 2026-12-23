using System;
using System.Collections.Generic;
using System.Text;

/// <summary>
/// Minimal QR Code encoder (ISO/IEC 18004): byte mode, error correction level M,
/// versions 1–10 (up to 213 UTF-8 bytes, far more than an invite link needs).
///
/// Own code instead of ZXing.Net on purpose: the invite only needs encoding, and this
/// keeps the build free of a third-party DLL (no download, no license file to track).
/// Algorithm follows the public spec in the same order as Nayuki's reference encoder.
/// Pure C# (no UnityEngine) so it can be checked outside Unity: see QrTexture for display.
/// </summary>
public static class QrCode
{
    private const int MaxVersion = 10;

    // Level M only. Index = version (0 unused). Per the spec's error correction table.
    private static readonly int[] EccCodewordsPerBlock = { -1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26 };
    private static readonly int[] NumBlocks            = { -1,  1,  1,  1,  2,  2,  4,  4,  4,  5,  5 };
    private const int FormatBitsLevelM = 0; // the 2 format bits for level M are 00

    /// <summary>
    /// Encodes <paramref name="text"/> as UTF-8. Returns modules[y, x], true = dark, with no
    /// quiet zone (the caller adds the 4-module white border).
    /// </summary>
    /// <exception cref="ArgumentException">Text longer than version 10-M can hold.</exception>
    public static bool[,] Encode(string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text ?? string.Empty);
        int version = PickVersion(data.Length);
        byte[] codewords = AddEccAndInterleave(MakeDataCodewords(data, version), version);
        return new Builder(version).Build(codewords);
    }

    private static int PickVersion(int byteCount)
    {
        for (int v = 1; v <= MaxVersion; v++)
        {
            int countBits = v <= 9 ? 8 : 16;
            if (4 + countBits + byteCount * 8 <= DataCodewords(v) * 8) return v;
        }
        throw new ArgumentException($"QR: {byteCount} bytes don't fit in version {MaxVersion}-M");
    }

    private static int RawDataModules(int ver)
    {
        int result = (16 * ver + 128) * ver + 64;
        if (ver >= 2)
        {
            int numAlign = ver / 7 + 2;
            result -= (25 * numAlign - 10) * numAlign - 55;
            if (ver >= 7) result -= 36;
        }
        return result;
    }

    private static int DataCodewords(int ver) =>
        RawDataModules(ver) / 8 - EccCodewordsPerBlock[ver] * NumBlocks[ver];

    // Mode indicator + length + bytes + terminator + padding to full capacity.
    private static byte[] MakeDataCodewords(byte[] data, int ver)
    {
        var bits = new List<bool>();
        void Append(int value, int count) { for (int i = count - 1; i >= 0; i--) bits.Add(((value >> i) & 1) != 0); }

        Append(0b0100, 4); // byte mode
        Append(data.Length, ver <= 9 ? 8 : 16);
        foreach (byte b in data) Append(b, 8);

        int capacity = DataCodewords(ver) * 8;
        Append(0, Math.Min(4, capacity - bits.Count));
        Append(0, (8 - bits.Count % 8) % 8);
        for (int pad = 0xEC; bits.Count < capacity; pad ^= 0xEC ^ 0x11) Append(pad, 8);

        var result = new byte[bits.Count / 8];
        for (int i = 0; i < bits.Count; i++)
            if (bits[i]) result[i >> 3] |= (byte)(1 << (7 - (i & 7)));
        return result;
    }

    // Splits data into blocks, adds Reed-Solomon ECC to each, interleaves them (spec 7.6).
    private static byte[] AddEccAndInterleave(byte[] data, int ver)
    {
        int numBlocks = NumBlocks[ver];
        int eccLen = EccCodewordsPerBlock[ver];
        int rawCodewords = RawDataModules(ver) / 8;
        int numShortBlocks = numBlocks - rawCodewords % numBlocks;
        int shortBlockLen = rawCodewords / numBlocks;

        byte[] divisor = ReedSolomonDivisor(eccLen);
        var blocks = new List<byte[]>();
        for (int i = 0, k = 0; i < numBlocks; i++)
        {
            int datLen = shortBlockLen - eccLen + (i < numShortBlocks ? 0 : 1);
            var dat = new byte[datLen];
            Array.Copy(data, k, dat, 0, datLen);
            k += datLen;
            byte[] ecc = ReedSolomonRemainder(dat, divisor);
            // Short blocks get a placeholder byte so all blocks line up; skipped below.
            var block = new byte[shortBlockLen + 1];
            Array.Copy(dat, block, datLen);
            Array.Copy(ecc, 0, block, block.Length - eccLen, eccLen);
            blocks.Add(block);
        }

        var result = new List<byte>(rawCodewords);
        for (int i = 0; i < shortBlockLen + 1; i++)
            for (int j = 0; j < numBlocks; j++)
                if (i != shortBlockLen - eccLen || j >= numShortBlocks)
                    result.Add(blocks[j][i]);
        return result.ToArray();
    }

    private static byte[] ReedSolomonDivisor(int degree)
    {
        var result = new byte[degree];
        result[degree - 1] = 1;
        int root = 1;
        for (int i = 0; i < degree; i++)
        {
            for (int j = 0; j < degree; j++)
            {
                result[j] = Multiply(result[j], root);
                if (j + 1 < degree) result[j] ^= result[j + 1];
            }
            root = Multiply(root, 0x02);
        }
        return result;
    }

    private static byte[] ReedSolomonRemainder(byte[] data, byte[] divisor)
    {
        var result = new byte[divisor.Length];
        foreach (byte b in data)
        {
            int factor = b ^ result[0];
            Array.Copy(result, 1, result, 0, result.Length - 1);
            result[result.Length - 1] = 0;
            for (int i = 0; i < result.Length; i++) result[i] ^= Multiply(divisor[i], factor);
        }
        return result;
    }

    // GF(2^8) multiply modulo x^8 + x^4 + x^3 + x^2 + 1 (0x11D).
    private static byte Multiply(int x, int y)
    {
        int z = 0;
        for (int i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((y >> i) & 1) * x;
        }
        return (byte)z;
    }

    // Draws function patterns, data and the best of the 8 masks into a module grid.
    private sealed class Builder
    {
        private readonly int _version;
        private readonly int _size;
        private readonly bool[,] _modules;
        private readonly bool[,] _isFunction;

        public Builder(int version)
        {
            _version = version;
            _size = version * 4 + 17;
            _modules = new bool[_size, _size];
            _isFunction = new bool[_size, _size];
        }

        public bool[,] Build(byte[] codewords)
        {
            DrawFunctionPatterns();
            DrawCodewords(codewords);

            int bestMask = 0, bestPenalty = int.MaxValue;
            for (int mask = 0; mask < 8; mask++)
            {
                ApplyMask(mask);
                DrawFormatBits(mask);
                int penalty = Penalty();
                if (penalty < bestPenalty) { bestPenalty = penalty; bestMask = mask; }
                ApplyMask(mask); // XOR again = undo
            }
            ApplyMask(bestMask);
            DrawFormatBits(bestMask);
            return _modules;
        }

        private void Set(int x, int y, bool dark)
        {
            _modules[y, x] = dark;
            _isFunction[y, x] = true;
        }

        private void DrawFunctionPatterns()
        {
            for (int i = 0; i < _size; i++)
            {
                Set(6, i, i % 2 == 0);
                Set(i, 6, i % 2 == 0);
            }
            DrawFinder(3, 3);
            DrawFinder(_size - 4, 3);
            DrawFinder(3, _size - 4);

            int[] align = AlignmentPositions();
            int n = align.Length;
            for (int i = 0; i < n; i++)
                for (int j = 0; j < n; j++)
                    if (!(i == 0 && j == 0 || i == 0 && j == n - 1 || i == n - 1 && j == 0)) // finder corners
                        DrawAlignment(align[i], align[j]);

            DrawFormatBits(0); // placeholder, redrawn per mask
            DrawVersion();
        }

        private void DrawFinder(int cx, int cy)
        {
            for (int dy = -4; dy <= 4; dy++)
                for (int dx = -4; dx <= 4; dx++)
                {
                    int dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                    int x = cx + dx, y = cy + dy;
                    if (x >= 0 && x < _size && y >= 0 && y < _size) Set(x, y, dist != 2 && dist != 4);
                }
        }

        private void DrawAlignment(int cx, int cy)
        {
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                    Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
        }

        private int[] AlignmentPositions()
        {
            if (_version == 1) return Array.Empty<int>();
            int numAlign = _version / 7 + 2;
            int step = (_version * 4 + numAlign * 2 + 1) / (numAlign * 2 - 2) * 2;
            var result = new int[numAlign];
            result[0] = 6;
            for (int i = numAlign - 1, pos = _size - 7; i >= 1; i--, pos -= step) result[i] = pos;
            return result;
        }

        private void DrawFormatBits(int mask)
        {
            int data = FormatBitsLevelM << 3 | mask;
            int rem = data;
            for (int i = 0; i < 10; i++) rem = (rem << 1) ^ ((rem >> 9) * 0x537);
            int bits = (data << 10 | rem) ^ 0x5412;

            for (int i = 0; i <= 5; i++) Set(8, i, Bit(bits, i));
            Set(8, 7, Bit(bits, 6));
            Set(8, 8, Bit(bits, 7));
            Set(7, 8, Bit(bits, 8));
            for (int i = 9; i < 15; i++) Set(14 - i, 8, Bit(bits, i));

            for (int i = 0; i < 8; i++) Set(_size - 1 - i, 8, Bit(bits, i));
            for (int i = 8; i < 15; i++) Set(8, _size - 15 + i, Bit(bits, i));
            Set(8, _size - 8, true); // always dark
        }

        private void DrawVersion()
        {
            if (_version < 7) return;
            int rem = _version;
            for (int i = 0; i < 12; i++) rem = (rem << 1) ^ ((rem >> 11) * 0x1F25);
            int bits = _version << 12 | rem;
            for (int i = 0; i < 18; i++)
            {
                bool bit = Bit(bits, i);
                int a = _size - 11 + i % 3, b = i / 3;
                Set(a, b, bit);
                Set(b, a, bit);
            }
        }

        // Zigzag from the bottom-right corner, two columns at a time, skipping column 6.
        private void DrawCodewords(byte[] data)
        {
            int i = 0;
            for (int right = _size - 1; right >= 1; right -= 2)
            {
                if (right == 6) right = 5;
                for (int vert = 0; vert < _size; vert++)
                    for (int j = 0; j < 2; j++)
                    {
                        int x = right - j;
                        bool upward = ((right + 1) & 2) == 0;
                        int y = upward ? _size - 1 - vert : vert;
                        if (!_isFunction[y, x] && i < data.Length * 8)
                        {
                            _modules[y, x] = ((data[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                            i++;
                        }
                    }
            }
        }

        private void ApplyMask(int mask)
        {
            for (int y = 0; y < _size; y++)
                for (int x = 0; x < _size; x++)
                {
                    if (_isFunction[y, x]) continue;
                    bool invert;
                    switch (mask)
                    {
                        case 0: invert = (x + y) % 2 == 0; break;
                        case 1: invert = y % 2 == 0; break;
                        case 2: invert = x % 3 == 0; break;
                        case 3: invert = (x + y) % 3 == 0; break;
                        case 4: invert = (x / 3 + y / 2) % 2 == 0; break;
                        case 5: invert = x * y % 2 + x * y % 3 == 0; break;
                        case 6: invert = (x * y % 2 + x * y % 3) % 2 == 0; break;
                        default: invert = ((x + y) % 2 + x * y % 3) % 2 == 0; break;
                    }
                    if (invert) _modules[y, x] = !_modules[y, x];
                }
        }

        // Spec penalty rules N1–N4. Only picks the most readable mask: any mask decodes.
        private int Penalty()
        {
            int result = 0;
            for (int pass = 0; pass < 2; pass++) // rows, then columns
                for (int a = 0; a < _size; a++)
                {
                    int run = 1;
                    for (int b = 1; b <= _size; b++)
                    {
                        if (b < _size && Get(pass, a, b) == Get(pass, a, b - 1)) { run++; continue; }
                        if (run >= 5) result += 3 + run - 5;
                        run = 1;
                    }
                    for (int b = 0; b + 11 <= _size; b++)
                        if (IsFinderLike(pass, a, b)) result += 40;
                }

            for (int y = 0; y < _size - 1; y++)
                for (int x = 0; x < _size - 1; x++)
                {
                    bool c = _modules[y, x];
                    if (c == _modules[y, x + 1] && c == _modules[y + 1, x] && c == _modules[y + 1, x + 1]) result += 3;
                }

            int dark = 0;
            foreach (bool m in _modules) if (m) dark++;
            int total = _size * _size;
            int k = (Math.Abs(dark * 20 - total * 10) + total - 1) / total - 1;
            return result + k * 10;
        }

        private bool Get(int pass, int a, int b) => pass == 0 ? _modules[a, b] : _modules[b, a];

        // 1011101 with 4 light modules before or after it.
        private bool IsFinderLike(int pass, int a, int b)
        {
            bool[] p1 = { true, false, true, true, true, false, true, false, false, false, false };
            bool[] p2 = { false, false, false, false, true, false, true, true, true, false, true };
            bool m1 = true, m2 = true;
            for (int i = 0; i < 11; i++)
            {
                bool v = Get(pass, a, b + i);
                if (v != p1[i]) m1 = false;
                if (v != p2[i]) m2 = false;
            }
            return m1 || m2;
        }

        private static bool Bit(int x, int i) => ((x >> i) & 1) != 0;
    }
}
