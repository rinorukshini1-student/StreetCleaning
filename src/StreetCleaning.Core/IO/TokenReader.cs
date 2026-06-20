using System.Globalization;
using System.Text;

namespace StreetCleaning.Core.IO;

/// <summary>
/// A forward-only, whitespace-delimited token reader over a <see cref="TextReader"/>.
/// Streams the input so that very large instances (up to 100k streets) are parsed
/// without materializing the whole file as a single string.
/// </summary>
public sealed class TokenReader
{
    private readonly TextReader _reader;
    private readonly char[] _buffer = new char[1 << 16];
    private int _len;
    private int _pos;
    private readonly StringBuilder _sb = new();
    private readonly List<string?> _lookahead = new();

    public TokenReader(TextReader reader)
    {
        _reader = reader;
    }

    public long TokensRead { get; private set; }

    private bool FillBuffer()
    {
        _len = _reader.Read(_buffer, 0, _buffer.Length);
        _pos = 0;
        return _len > 0;
    }

    /// <summary>
    /// Returns the token <paramref name="ahead"/> positions from the current cursor without
    /// consuming it (0 = the very next token). Returns null past end of stream. Used by the
    /// parser to auto-detect whether the optional coordinate section is present.
    /// </summary>
    public string? Peek(int ahead)
    {
        while (_lookahead.Count <= ahead)
            _lookahead.Add(RawNextOrNull());
        return _lookahead[ahead];
    }

    /// <summary>Reads the next whitespace-delimited token, or null at end of stream.</summary>
    public string? NextOrNull()
    {
        string? token;
        if (_lookahead.Count > 0)
        {
            token = _lookahead[0];
            _lookahead.RemoveAt(0);
        }
        else
        {
            token = RawNextOrNull();
        }

        if (token is not null) TokensRead++;
        return token;
    }

    private string? RawNextOrNull()
    {
        // Skip leading whitespace.
        while (true)
        {
            if (_pos >= _len && !FillBuffer()) return null;
            if (!char.IsWhiteSpace(_buffer[_pos])) break;
            _pos++;
        }

        _sb.Clear();
        while (true)
        {
            if (_pos >= _len && !FillBuffer()) break;
            char c = _buffer[_pos];
            if (char.IsWhiteSpace(c)) break;
            _sb.Append(c);
            _pos++;
        }

        return _sb.ToString();
    }

    public string Next() =>
        NextOrNull() ?? throw new FormatException("Unexpected end of input while reading a token.");

    public int NextInt()
    {
        string t = Next();
        if (!int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v))
            throw new FormatException($"Expected an integer but got '{t}'.");
        return v;
    }

    public double NextDouble()
    {
        string t = Next();
        if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
            throw new FormatException($"Expected a decimal number but got '{t}'.");
        return v;
    }
}
