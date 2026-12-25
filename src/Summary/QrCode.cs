namespace Practice;

/// <summary>
/// Draws a QR code for a short link. Only one kind is needed: version 4 (33 × 33 squares) with error correction M, which
/// holds up to 62 characters. The longest link to a Telegram bot has exactly that.
/// </summary>
public static class QrCode
{
    const int Side = 33, Border = 4, DataBytes = 64, Blocks = 2, CheckBytes = 18;
    public const int MaxLength = DataBytes - 2;
    /// <summary>The width of the drawing, with the empty border that scanners need.</summary>
    public const int Size = Side + 2 * Border;

    /// <summary>The black squares as an SVG path, one unit for each square.</summary>
    public static string Path(string text)
    {
        var black = Draw(Codewords(text));
        var path = new System.Text.StringBuilder();
        for (var y = 0; y < Side; y++)
            for (var x = 0; x < Side; x++)
                if (black[x, y]) path.Append($"M{x + Border},{y + Border}h1v1h-1z");
        return path.ToString();
    }

    /// <summary>The text as bytes, then bytes that let a scanner repair what it misread, for each of the two blocks.</summary>
    static List<byte> Codewords(string text)
    {
        if (text.Length > MaxLength || !text.All(char.IsAscii)) throw new ArgumentException($"Only up to {MaxLength} ASCII characters fit.");
        // 4 bits that say "bytes" (0100), 8 bits for the length, the text, 4 zeros; then filler.
        var data = new List<byte> { (byte)(0x40 | text.Length >> 4) };
        var previous = text.Length;
        foreach (var c in text) { data.Add((byte)(previous << 4 | c >> 4)); previous = c; }
        data.Add((byte)(previous << 4));
        for (var filler = 0xEC; data.Count < DataBytes; filler ^= 0xEC ^ 0x11) data.Add((byte)filler);

        var blocks = data.Chunk(DataBytes / Blocks).ToList();
        var checks = blocks.Select(Check).ToList();
        // The blocks take turns, so a scratch damages a little of each.
        return [.. Enumerable.Range(0, DataBytes / Blocks).SelectMany(i => blocks.Select(b => b[i])),
                .. Enumerable.Range(0, CheckBytes).SelectMany(i => checks.Select(c => c[i]))];
    }

    /// <summary>Reed-Solomon: the remainder of the data divided by (x - 1)(x - 2)(x - 4)…, in the QR standard's arithmetic.</summary>
    static byte[] Check(byte[] data)
    {
        var divisor = new byte[CheckBytes];
        divisor[^1] = 1;
        for (byte i = 0, root = 1; i < CheckBytes; i++, root = Multiply(root, 2))
            for (var j = 0; j < CheckBytes; j++)
                divisor[j] = (byte)(Multiply(divisor[j], root) ^ (j + 1 < CheckBytes ? divisor[j + 1] : 0));
        var rest = new byte[CheckBytes];
        foreach (var b in data)
        {
            var factor = (byte)(b ^ rest[0]);
            for (var j = 0; j < CheckBytes; j++) rest[j] = (byte)((j + 1 < CheckBytes ? rest[j + 1] : 0) ^ Multiply(divisor[j], factor));
        }
        return rest;
    }

    static byte Multiply(byte a, byte b)
    {
        var product = 0;
        for (var i = 7; i >= 0; i--) product = product << 1 ^ (product >> 7) * 0x11D ^ (b >> i & 1) * a;
        return (byte)product;
    }

    static bool[,] Draw(List<byte> codewords)
    {
        var black = new bool[Side, Side];
        var used = new bool[Side, Side]; // squares that aren't for data
        void Set(int x, int y, bool on)
        {
            if (x is < 0 or >= Side || y is < 0 or >= Side) return;
            black[x, y] = on;
            used[x, y] = true;
        }
        for (var i = 0; i < Side; i++) { Set(6, i, i % 2 == 0); Set(i, 6, i % 2 == 0); } // the dotted lines
        foreach (var (cx, cy) in new[] { (3, 3), (Side - 4, 3), (3, Side - 4) }) // the three big corners, with their white edge
            for (var dx = -4; dx <= 4; dx++)
                for (var dy = -4; dy <= 4; dy++)
                    Set(cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) is not (2 or 4));
        for (var dx = -2; dx <= 2; dx++) // the small one
            for (var dy = -2; dy <= 2; dy++)
                Set(26 + dx, 26 + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);

        const int format = 0b101010000010010; // error correction M with mask 0, twice
        for (var i = 0; i < 15; i++)
        {
            var on = (format >> i & 1) == 1;
            if (i < 8) { Set(8, i < 6 ? i : i + 1, on); Set(Side - 1 - i, 8, on); }
            else { Set(i == 8 ? 7 : 14 - i, 8, on); Set(8, Side - 15 + i, on); }
        }
        Set(8, Side - 8, true);

        // The data goes up and down in columns of two, from the right. Mask 0 flips every other square, so there are no big
        // areas of one color.
        var bit = 0;
        for (var right = Side - 1; right > 0; right -= 2)
        {
            if (right == 6) right--; // the dotted line
            var up = (right + 1 & 2) == 0;
            for (var step = 0; step < Side; step++)
                for (var x = right; x > right - 2; x--)
                {
                    var y = up ? Side - 1 - step : step;
                    if (used[x, y]) continue;
                    var on = bit < codewords.Count * 8 && (codewords[bit / 8] >> 7 - bit % 8 & 1) == 1;
                    bit++;
                    black[x, y] = on ^ (x + y) % 2 == 0;
                }
        }
        return black;
    }
}
