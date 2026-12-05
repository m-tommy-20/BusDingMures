using System.Globalization;
using System.Text;

namespace BusPing.Services;

/// <summary>
/// Diacritic-insensitive search: "Mureseni" matches "Mureșeni", "sapi" matches
/// "Sapientia". Works for Romanian (ă â î ș ț) and Hungarian (ő ű) letters,
/// including the legacy cedilla forms ş/ţ.
/// </summary>
public static class SearchText
{
    public static string Fold(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return string.Empty;
        }

        var decomposed = value.Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);

        foreach (var character in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(character) != UnicodeCategory.NonSpacingMark)
            {
                builder.Append(char.ToLowerInvariant(character));
            }
        }

        return builder.ToString().Normalize(NormalizationForm.FormC);
    }
}
