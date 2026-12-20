using System.Globalization;
using System.Text.RegularExpressions;

namespace MockInterview.Api.Jobs;

/// <summary>Finds the pay in a description. Other amounts, such as "$20M–$50M in volume", are ignored.</summary>
public static partial class SalaryRule
{
    public static string? Find(string text)
    {
        foreach (Match match in Range().Matches(text))
        {
            var low = Parse(match, "low");
            var high = Parse(match, "high");

            // "$120-150K"
            if (match.Groups["highk"].Success && !match.Groups["lowk"].Success && low < 1000)
            {
                low *= 1000;
            }

            if (Format(Math.Min(low, high), Math.Max(low, high), match.Groups["hour"].Success) is { } range)
            {
                return range;
            }
        }

        foreach (Match match in Single().Matches(text))
        {
            var amount = Parse(match, "low");
            if (Format(amount, amount, match.Groups["hour"].Success) is { } pay)
            {
                return pay;
            }
        }

        return null;
    }

    private static string? Format(decimal low, decimal high, bool hourly)
    {
        // Outside of these limits it is something else, such as a bonus or a budget.
        if (hourly ? low < 7 || high > 1000 : low < 15_000 || high > 2_000_000)
        {
            return null;
        }

        var range = low == high ? Format(low) : $"{Format(low)} - {Format(high)}";
        return hourly ? range + "/hr" : range;
    }

    private static string Format(decimal amount) =>
        "$" + amount.ToString(amount % 1 == 0 ? "N0" : "N2", CultureInfo.InvariantCulture);

    private static decimal Parse(Match match, string group) =>
        decimal.Parse(match.Groups[group].Value.Replace(",", ""), CultureInfo.InvariantCulture)
        * (match.Groups[group + "k"].Success ? 1000 : 1);

    private const string Hour = @"(?<hour>\s?(?:USD\s?)?(?:/|per|an)\s?(?:hour|hr)\b)";

    [GeneratedRegex(
        @"\$\s?(?<low>\d{1,3}(?:,\d{3})+(?:\.\d\d)?|\d{1,7}(?:\.\d{1,2})?)\s?(?<lowk>K\b)?(?:\s?USD)?(?:\s?/\s?(?:hour|hr|year|yr))?"
        + @"(?:\s*(?:-|–|—|to|and))+\s*"
        + @"(?:USD\s?)?\$?\s?(?<high>\d{1,3}(?:,\d{3})+(?:\.\d\d)?|\d{1,7}(?:\.\d{1,2})?)(?![\d,]*\d)\s?(?<highk>K\b)?"
        + @"(?!\s?(?:[MBT]\b|million|billion|trillion))" + Hour + "?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Range();

    // A single amount only counts with a unit.
    [GeneratedRegex(
        @"\$\s?(?<low>\d{1,3}(?:,\d{3})+(?:\.\d\d)?|\d{1,7}(?:\.\d{1,2})?)\s?(?<lowk>K\b)?"
        + "(?:" + Hour + @"|\s?(?:USD\s?)?(?:/|per|a)\s?(?:year|yr|annum)\b|\s?(?:USD\s?)?(?:annually|annual salary|base salary))",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Single();
}
