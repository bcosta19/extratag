using System.Globalization;
using System.Text.RegularExpressions;

namespace Extratag.Core.Parsing;

/// <summary>Sinal explícito encontrado junto de um valor.</summary>
internal enum SignHint
{
    None,
    Negative,
    Positive,
}

/// <summary>Um valor monetário achado numa linha. <see cref="Value"/> é sempre positivo; o sinal fica em <see cref="Sign"/>.</summary>
internal readonly record struct MoneyToken(decimal Value, SignHint Sign, int Index, int Length);

/// <summary>Data como aparece no PDF; o ano pode faltar ("05/12", "05 DEZ").</summary>
internal readonly record struct PartialDate(int Day, int Month, int? Year);

/// <summary>Reconhece valores e datas no formato brasileiro.</summary>
internal static partial class BrazilianText
{
    private const string MonthPattern =
        @"(?<mon>jan(?:eiro)?|fev(?:ereiro)?|mar(?:[cç]o)?|abr(?:il)?|mai(?:o)?|jun(?:ho)?|jul(?:ho)?|ago(?:sto)?|set(?:embro)?|out(?:ubro)?|nov(?:embro)?|dez(?:embro)?)\.?(?!\p{L})";

    // Valores como "1.234,56", "-50,00", "R$ -12,30", "-R$ 9,90", "50,00 D", "50,00-".
    // O lookbehind impede começar no meio de outro número; o lookahead descarta porcentagens.
    // Um "-" separado do número por espaço só vale como sinal quando há "R$" no meio,
    // senão "LOJA - 50,00" (traço usado como separador) viraria valor negativo.
    [GeneratedRegex(
        @"(?<![\w.,])(?:(?<pre>[-−–+])\s?R\$\s?|R\$\s?(?<pre>[-−–+])?\s?|(?<pre>[-−–+]))?(?<num>\d{1,3}(?:\.\d{3})+,\d{2}|\d+,\d{2})(?![\d%])(?!\s%)(?:(?<suf>-)|\s?(?<suf>[DC]))?(?![\p{L}\d])",
        RegexOptions.CultureInvariant)]
    private static partial Regex MoneyRegex();

    [GeneratedRegex(@"^(?<d>\d{1,2})/(?<m>\d{1,2})(?:/(?<y>\d{4}|\d{2}))?(?![\d/])", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNumericDateRegex();

    [GeneratedRegex(@"^(?<d>\d{1,2})(?:\s+de)?[\s/.-]*" + MonthPattern + @"(?:(?:\s+de)?[\s/.-]*(?<y>(?:19|20)\d{2})(?!\d))?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex LeadingTextDateRegex();

    [GeneratedRegex(@"(?<!\d)(?<d>\d{1,2})/(?<m>\d{1,2})/(?<y>(?:19|20)\d{2})(?!\d)", RegexOptions.CultureInvariant)]
    private static partial Regex AnyNumericFullDateRegex();

    [GeneratedRegex(@"(?<![\p{L}\d])(?<d>\d{1,2})(?:\s+de)?[\s/.-]*" + MonthPattern + @"(?:\s+de)?[\s/.-]*(?<y>(?:19|20)\d{2})(?!\d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex AnyTextFullDateRegex();

    public static IReadOnlyList<MoneyToken> FindMoney(string line)
    {
        var tokens = new List<MoneyToken>();
        foreach (Match match in MoneyRegex().Matches(line))
        {
            var digits = match.Groups["num"].Value.Replace(".", "", StringComparison.Ordinal).Replace(',', '.');
            if (!decimal.TryParse(digits, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value))
                continue;
            tokens.Add(new MoneyToken(value, ReadSign(match), match.Index, match.Length));
        }

        return tokens;
    }

    private static SignHint ReadSign(Match match)
    {
        var prefix = match.Groups["pre"].Value;
        var suffix = match.Groups["suf"].Value;

        if (prefix is "-" or "−" or "–" || suffix is "-" or "D")
            return SignHint.Negative;
        if (prefix is "+" || suffix is "C")
            return SignHint.Positive;
        return SignHint.None;
    }

    /// <summary>Lê uma data no início da linha e resolve o ano que faltar usando <paramref name="reference"/>.</summary>
    public static bool TryParseLeadingDate(string line, DateOnly reference, out DateOnly date, out int length)
    {
        date = default;
        length = 0;

        var match = LeadingNumericDateRegex().Match(line);
        if (!match.Success)
            match = LeadingTextDateRegex().Match(line);
        if (!match.Success || ToPartialDate(match) is not { } partial || Resolve(partial, reference) is not { } resolved)
            return false;

        date = resolved;
        length = match.Length;
        return true;
    }

    /// <summary>
    /// A data completa mais recente do documento (vencimento, fim do período, emissão).
    /// Serve de referência para descobrir o ano de datas como "05/12".
    /// </summary>
    public static DateOnly? FindLatestFullDate(IEnumerable<string> lines, DateOnly ceiling)
    {
        DateOnly? latest = null;
        foreach (var line in lines)
        {
            var matches = AnyNumericFullDateRegex().Matches(line).Concat(AnyTextFullDateRegex().Matches(line));
            foreach (var match in matches)
            {
                if (ToPartialDate(match) is { Year: not null } partial
                    && Resolve(partial, ceiling) is { } date
                    && date <= ceiling
                    && (latest is null || date > latest))
                {
                    latest = date;
                }
            }
        }

        return latest;
    }

    private static PartialDate? ToPartialDate(Match match)
    {
        var day = int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture);
        var month = match.Groups["m"].Success
            ? int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture)
            : MonthFromName(match.Groups["mon"].Value);
        var yearGroup = match.Groups["y"];
        int? year = yearGroup.Success
            ? (yearGroup.Length == 2 ? 2000 : 0) + int.Parse(yearGroup.Value, CultureInfo.InvariantCulture)
            : null;

        return month is >= 1 and <= 12 ? new PartialDate(day, month, year) : null;
    }

    /// <summary>
    /// Sem ano, assume o ano da referência; se o mês passa do mês da referência,
    /// é do ano anterior (compra de dezembro numa fatura que vence em janeiro).
    /// </summary>
    internal static DateOnly? Resolve(PartialDate partial, DateOnly reference)
    {
        var year = partial.Year ?? (partial.Month > reference.Month ? reference.Year - 1 : reference.Year);

        if (year is < 1 or > 9999)
            return null;
        if (partial.Day < 1 || partial.Day > DateTime.DaysInMonth(year, partial.Month))
            return null;
        return new DateOnly(year, partial.Month, partial.Day);
    }

    private static int MonthFromName(string name) =>
        name.ToUpperInvariant()[..3] switch
        {
            "JAN" => 1,
            "FEV" => 2,
            "MAR" => 3,
            "ABR" => 4,
            "MAI" => 5,
            "JUN" => 6,
            "JUL" => 7,
            "AGO" => 8,
            "SET" => 9,
            "OUT" => 10,
            "NOV" => 11,
            "DEZ" => 12,
            _ => 0,
        };
}
