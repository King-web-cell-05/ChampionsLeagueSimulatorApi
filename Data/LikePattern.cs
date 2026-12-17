namespace ChampionsLeagueSimulatorAPI.Data;

/// <summary>
/// Builds ILIKE patterns that treat user input as literal text.
/// Pass <see cref="Escape"/> as the ILIKE escape character.
/// </summary>
public static class LikePattern
{
    public const string Escape = "\\";

    public static string Contains(string term) =>
        "%" + term
            .Replace("\\", "\\\\")
            .Replace("%", "\\%")
            .Replace("_", "\\_") + "%";
}
