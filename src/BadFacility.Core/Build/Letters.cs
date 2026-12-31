using System.Numerics;

namespace BadFacility.Core;

/// <summary>Stencil letters, five squares wide and seven high, for the names on the walls. Each row of a letter is one or two flat strips.</summary>
internal static class Letters
{
    // Seven rows from the top, five bits each.
    private static readonly Dictionary<char, string> Rows = new()
    {
        ['A'] = "01110 10001 10001 11111 10001 10001 10001", ['B'] = "11110 10001 10001 11110 10001 10001 11110", ['C'] = "01111 10000 10000 10000 10000 10000 01111",
        ['D'] = "11110 10001 10001 10001 10001 10001 11110", ['E'] = "11111 10000 10000 11110 10000 10000 11111", ['F'] = "11111 10000 10000 11110 10000 10000 10000",
        ['G'] = "01111 10000 10000 10011 10001 10001 01111", ['H'] = "10001 10001 10001 11111 10001 10001 10001", ['I'] = "11111 00100 00100 00100 00100 00100 11111",
        ['J'] = "00111 00010 00010 00010 00010 10010 01100", ['K'] = "10001 10010 10100 11000 10100 10010 10001", ['L'] = "10000 10000 10000 10000 10000 10000 11111",
        ['M'] = "10001 11011 10101 10101 10001 10001 10001", ['N'] = "10001 11001 10101 10011 10001 10001 10001", ['O'] = "01110 10001 10001 10001 10001 10001 01110",
        ['P'] = "11110 10001 10001 11110 10000 10000 10000", ['Q'] = "01110 10001 10001 10001 10101 10010 01101", ['R'] = "11110 10001 10001 11110 10100 10010 10001",
        ['S'] = "01111 10000 10000 01110 00001 00001 11110", ['T'] = "11111 00100 00100 00100 00100 00100 00100", ['U'] = "10001 10001 10001 10001 10001 10001 01110",
        ['V'] = "10001 10001 10001 10001 10001 01010 00100", ['W'] = "10001 10001 10001 10101 10101 11011 10001", ['X'] = "10001 10001 01010 00100 01010 10001 10001",
        ['Y'] = "10001 10001 01010 00100 00100 00100 00100", ['Z'] = "11111 00001 00010 00100 01000 10000 11111",
        ['0'] = "01110 10001 10011 10101 11001 10001 01110", ['1'] = "00100 01100 00100 00100 00100 00100 01110", ['2'] = "01110 10001 00001 00110 01000 10000 11111",
        ['3'] = "11110 00001 00001 01110 00001 00001 11110", ['4'] = "00010 00110 01010 10010 11111 00010 00010", ['5'] = "11111 10000 11110 00001 00001 10001 01110",
        ['6'] = "01110 10000 10000 11110 10001 10001 01110", ['7'] = "11111 00001 00010 00100 00100 00100 00100", ['8'] = "01110 10001 10001 01110 10001 10001 01110",
        ['9'] = "01110 10001 10001 01111 00001 00001 01110", ['-'] = "00000 00000 00000 11111 00000 00000 00000", ['>'] = "00100 00110 11111 11111 11111 00110 00100", ['<'] = "00100 01100 11111 11111 11111 01100 00100",
    };

    public static float Width(string text, float height) => (text.Length * 6 - 1) * height / 7;

    /// <param name="at">The upper left corner, as somebody sees it who stands in front of the wall.</param>
    /// <param name="front">Out of the wall.</param>
    public static void Write(MeshBuilder b, string text, Vector3 at, Vector3 front, float height, Vector3 color)
    {
        var right = Vector3.Cross(Vector3.UnitY, front);
        float dot = height / 7;
        for (int i = 0; i < text.Length; i++)
        {
            if (!Rows.TryGetValue(char.ToUpperInvariant(text[i]), out var rows)) continue;
            var lines = rows.Split(' ');
            for (int y = 0; y < 7; y++)
                for (int x = 0; x < 5; x++)
                {
                    if (lines[y][x] == '0') continue;
                    int end = x; while (end < 5 && lines[y][end] == '1') end++;
                    Vector3 a = at + right * ((i * 6 + x) * dot) - Vector3.UnitY * (y * dot), wide = right * ((end - x) * dot), down = -Vector3.UnitY * dot;
                    b.Quad(a, a + wide, a + wide + down, a + down, front, Material.Paint, color);
                    x = end;
                }
        }
    }
}
