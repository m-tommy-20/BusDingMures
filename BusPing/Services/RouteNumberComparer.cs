namespace BusPing.Services;

/// <summary>
/// Orders route labels by their number first, then by suffix: 1, 2, 2B, 2E,
/// 3, 10B, 19L, ... instead of plain character order.
/// </summary>
public sealed class RouteNumberComparer : IComparer<string>
{
    public static readonly RouteNumberComparer Instance = new();

    public int Compare(string? x, string? y)
    {
        if (ReferenceEquals(x, y))
        {
            return 0;
        }

        if (x is null)
        {
            return -1;
        }

        if (y is null)
        {
            return 1;
        }

        var (numberX, suffixX) = Split(x);
        var (numberY, suffixY) = Split(y);

        var byNumber = numberX.CompareTo(numberY);
        if (byNumber != 0)
        {
            return byNumber;
        }

        var bySuffix = string.Compare(suffixX, suffixY, StringComparison.OrdinalIgnoreCase);
        return bySuffix != 0
            ? bySuffix
            : string.Compare(x, y, StringComparison.OrdinalIgnoreCase);
    }

    private static (int Number, string Suffix) Split(string value)
    {
        var text = value.Trim();
        var index = 0;

        while (index < text.Length && char.IsDigit(text[index]))
        {
            index++;
        }

        if (index == 0 || !int.TryParse(text[..index], out var number))
        {
            // Non-numeric labels go after all numbered lines.
            return (int.MaxValue, text);
        }

        return (number, text[index..].Trim());
    }
}
