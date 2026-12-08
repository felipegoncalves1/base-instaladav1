using System.Globalization;
using System.Text.RegularExpressions;

namespace Techub.BaseInstalada.Application.Auth;

/// <summary>Leitura das durações das variáveis de ambiente do Node (JWT_EXPIRES_IN, REFRESH_TOKEN_EXPIRES_IN).</summary>
public static partial class NodeDurations
{
    /// <summary>
    /// <c>AuthService.parseDurationToMinutes</c> do Node: número puro = segundos (arredonda para cima, mínimo 1 min);
    /// <c>&lt;n&gt;s|m|h|d</c>. Nulo se não reconhecer.
    /// </summary>
    public static int? ParseMinutes(string? raw)
    {
        var value = (raw ?? string.Empty).Trim();
        if (value.Length == 0) return null;
        if (double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var plain) && plain > 0 && double.IsFinite(plain))
            return Math.Max(1, (int)Math.Ceiling(plain / 60));

        var match = MinutesPattern().Match(value);
        if (!match.Success || !int.TryParse(match.Groups[1].Value, CultureInfo.InvariantCulture, out var amount) || amount <= 0) return null;
        return char.ToLowerInvariant(match.Groups[2].Value[0]) switch
        {
            's' => Math.Max(1, (int)Math.Ceiling(amount / 60.0)),
            'm' => amount,
            'h' => amount * 60,
            'd' => amount * 24 * 60,
            _ => null,
        };
    }

    /// <summary>Minutos do token de acesso entre 1 e 1440 (padrão 15), como o normalizeAccessTokenMinutes do Node.</summary>
    public static int NormalizeAccessTokenMinutes(double? value) =>
        value is not { } v || !double.IsFinite(v) || v <= 0 ? 15 : (int)Math.Min(24 * 60, Math.Max(1, Math.Floor(v)));

    /// <summary>
    /// <c>expiresIn</c> em texto do jsonwebtoken (biblioteca <c>ms</c>): "7d", "12h", "30 minutes", "1.5h"; número sem unidade
    /// = milissegundos ("120" = 120 ms). Devolve os segundos inteiros somados ao <c>iat</c>, ou nulo se não reconhecer.
    /// </summary>
    public static long? ParseJwtExpiresInSeconds(string? raw)
    {
        var value = raw ?? string.Empty;
        if (value.Length is 0 or > 100) return null;
        var match = MsPattern().Match(value);
        if (!match.Success) return null;
        var n = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var unit = match.Groups[2].Success ? match.Groups[2].Value.ToLowerInvariant() : "ms";
        const double s = 1000, m = s * 60, h = m * 60, d = h * 24, w = d * 7, y = d * 365.25;
        double milliseconds = unit switch
        {
            "years" or "year" or "yrs" or "yr" or "y" => n * y,
            "weeks" or "week" or "w" => n * w,
            "days" or "day" or "d" => n * d,
            "hours" or "hour" or "hrs" or "hr" or "h" => n * h,
            "minutes" or "minute" or "mins" or "min" or "m" => n * m,
            "seconds" or "second" or "secs" or "sec" or "s" => n * s,
            _ => n,
        };
        return (long)Math.Floor(milliseconds / 1000);
    }

    [GeneratedRegex(@"^(\d+)\s*([smhd])$", RegexOptions.IgnoreCase)]
    private static partial Regex MinutesPattern();

    [GeneratedRegex(@"^(-?(?:\d+)?\.?\d+) *(milliseconds?|msecs?|ms|seconds?|secs?|s|minutes?|mins?|m|hours?|hrs?|h|days?|d|weeks?|w|years?|yrs?|y)?$", RegexOptions.IgnoreCase)]
    private static partial Regex MsPattern();
}
