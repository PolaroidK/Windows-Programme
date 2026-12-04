using System.Numerics;
using System.Text.RegularExpressions;

namespace UpdateChecker.Services;

public static class VersionService
{
    private static readonly Regex NumberPattern = new(@"\d+(?:\.\d+)*(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?", RegexOptions.Compiled);
    public static IComparer<string?> Comparer { get; } = System.Collections.Generic.Comparer<string?>.Create((a, b) =>
        Compare(a, b) ?? (Parse(a) is null ? (Parse(b) is null ? 0 : -1) : 1));

    public static int? Compare(string? left, string? right)
    {
        var a = Parse(left); var b = Parse(right);
        if (a is null || b is null) return null;
        for (var i = 0; i < Math.Max(a.Value.Numbers.Length, b.Value.Numbers.Length); i++)
        {
            var av = i < a.Value.Numbers.Length ? a.Value.Numbers[i] : BigInteger.Zero;
            var bv = i < b.Value.Numbers.Length ? b.Value.Numbers[i] : BigInteger.Zero;
            if (av != bv) return av.CompareTo(bv);
        }
        var ap = a.Value.PreRelease; var bp = b.Value.PreRelease;
        if (ap == bp) return 0;
        if (ap is null) return 1;
        if (bp is null) return -1;
        var aa = ap.Split('.'); var bb = bp.Split('.');
        for (var i = 0; i < Math.Min(aa.Length, bb.Length); i++)
        {
            var an = BigInteger.TryParse(aa[i], out var av); var bn = BigInteger.TryParse(bb[i], out var bv);
            var result = an && bn ? av.CompareTo(bv) : an != bn ? (an ? -1 : 1) : string.CompareOrdinal(aa[i], bb[i]);
            if (result != 0) return result;
        }
        return aa.Length.CompareTo(bb.Length);
    }

    private static (BigInteger[] Numbers, string? PreRelease)? Parse(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return null;
        var match = NumberPattern.Match(input);
        if (!match.Success) return null;
        var value = match.Value.Split('+')[0];
        var parts = value.Split('-', 2);
        return (parts[0].Split('.').Select(BigInteger.Parse).ToArray(), parts.Length == 2 ? parts[1] : null);
    }
}
