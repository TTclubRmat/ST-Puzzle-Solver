// SPDX-License-Identifier: MPL-2.0
using System.IO;
using System.Text;
namespace STPuzzle;

static class Routes
{
    public static string Expand(string text)
    {
        var s = string.Concat(text.ToUpperInvariant().Where(c => !char.IsWhiteSpace(c)));
        StringBuilder path = new();
        for (int i = 0; i < s.Length;)
        {
            char c = s[i++];
            if (!"UDLR".Contains(c)) throw new InvalidDataException("请使用 U、D、L、R 和可选的重复次数。");
            int begin = i, count = 1;
            while (i < s.Length && char.IsAsciiDigit(s[i])) i++;
            if (i > begin && (!int.TryParse(s[begin..i], out count) || count < 1 || count > 10_000_000 - path.Length))
                throw new InvalidDataException("重复次数无效");
            path.Append(c, count);
        }
        return path.ToString();
    }
    public static void CheckBoard(Position b)
    {
        if (b.width < 1 || b.height < 1 || b.tiles == null || (long)b.width * b.height != b.tiles.Length ||
           b.tiles.Any(t => t < 0 || t >= b.tiles.Length) || b.tiles.Distinct().Count() != b.tiles.Length)
            throw new InvalidDataException("请检查数字是否有重复、遗漏或越界，空位用 0 表示。");
    }
    public static void Validate(Position b, string path)
    {
        var a = (int[])b.tiles.Clone();
        int z = Array.IndexOf(a, 0), w = b.width;
        foreach (char c in path)
        {
            int j = c switch { 'U' => z - w, 'D' => z + w, 'L' when z % w != 0 => z - 1, 'R' when z % w < w - 1 => z + 1, _ => -1 };
            if (j < 0 || j >= a.Length) throw new InvalidDataException("路线中有越界或无效方向。");
            (a[j], a[z]) = (a[z], a[j]); z = j;
        }
        for (int i = 0; i < a.Length; i++) if (a[i] != (i + 1) % a.Length) throw new InvalidDataException("这条路径未能复原起始棋盘。");
    }
}
