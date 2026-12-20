using System.Text.RegularExpressions;

namespace MockInterview.Api.Jobs;

/// <summary>
/// Decides whether a job is in the US. An allowlist: a location that isn't recognized is not in the US, because a
/// missing job does less harm than a wrong one.
/// </summary>
public static partial class UsLocation
{
    private const string StateNames =
        "Alabama|Alaska|Arizona|Arkansas|California|Colorado|Connecticut|Delaware|Florida|Georgia|Hawaii|Idaho|"
        + "Illinois|Indiana|Iowa|Kansas|Kentucky|Louisiana|Maine|Maryland|Massachusetts|Michigan|Minnesota|"
        + "Mississippi|Missouri|Montana|Nebraska|Nevada|New Hampshire|New Jersey|New Mexico|New York|"
        + "North Carolina|North Dakota|Ohio|Oklahoma|Oregon|Pennsylvania|Rhode Island|South Carolina|"
        + "South Dakota|Tennessee|Texas|Utah|Vermont|Virginia|Washington|West Virginia|Wisconsin|Wyoming|"
        + "District of Columbia|Puerto Rico";

    private const string StateCodes =
        "AL|AK|AZ|AR|CA|CO|CT|DE|FL|GA|HI|ID|IL|IN|IA|KS|KY|LA|ME|MD|MA|MI|MN|MS|MO|MT|NE|NV|NH|NJ|NM|NY|NC|ND|"
        + "OH|OK|OR|PA|RI|SC|SD|TN|TX|UT|VT|VA|WA|WV|WI|WY|DC|PR";

    // Without cities that share their name with a better-known or similarly large place elsewhere,
    // such as Cambridge, Birmingham, Manchester or Dublin.
    private const string Cities =
        "New York City|NYC|Brooklyn|Manhattan|San Francisco|SF Bay Area|Bay Area|Silicon Valley|Los Angeles|"
        + "Chicago|Houston|Phoenix|Philadelphia|San Antonio|San Diego|Dallas|Fort Worth|Austin|San Jose|"
        + "Jacksonville|Columbus|Charlotte|Indianapolis|Seattle|Denver|Boston|Nashville|Detroit|Las Vegas|"
        + "Memphis|Louisville|Baltimore|Milwaukee|Albuquerque|Tucson|Sacramento|Kansas City|Atlanta|Omaha|"
        + "Raleigh|Durham|Miami|Oakland|Minneapolis|Saint Paul|St\\. Paul|Tulsa|Tampa|Orlando|St\\. Louis|Saint Louis|"
        + "Pittsburgh|Cincinnati|Cleveland|Salt Lake City|Boulder|Palo Alto|Mountain View|Menlo Park|"
        + "Redwood City|South San Francisco|San Mateo|Sunnyvale|Santa Clara|Cupertino|Santa Monica|Culver City|"
        + "Irvine|Bellevue|Redmond|Scottsdale|Plano|Jersey City|Ann Arbor|Honolulu|Anchorage|Boise|"
        + "Huntsville|Chattanooga|Greenville|Providence|Arlington|Reston|McLean";

    private const string ForeignCountries =
        "Afghanistan|Albania|Algeria|Argentina|Armenia|Australia|Austria|Azerbaijan|Bahrain|Bangladesh|Belarus|"
        + "Belgium|Bolivia|Bosnia|Brazil|Brasil|Bulgaria|Cambodia|Cameroon|Canada|Chile|China|Colombia|Costa Rica|"
        + "Croatia|Cyprus|Czechia|Czech Republic|Denmark|Dominican Republic|Ecuador|Egypt|El Salvador|England|"
        + "Estonia|Ethiopia|Finland|France|Germany|Deutschland|Ghana|Greece|Guatemala|Honduras|Hong Kong|Hungary|"
        + "Iceland|India|Indonesia|Iraq|Ireland|Israel|Italy|Jamaica|Japan|Jordan|Kazakhstan|Kenya|Korea|Kuwait|"
        + "Latvia|Lebanon|Lithuania|Luxembourg|Macedonia|Malaysia|Malta|(?<!New )Mexico|México|Moldova|Morocco|"
        + "Nepal|Netherlands|New Zealand|Nicaragua|Nigeria|Northern Ireland|Norway|Oman|Pakistan|Panama|Paraguay|"
        + "Peru|Philippines|Poland|Portugal|Qatar|Romania|Russia|Rwanda|Saudi Arabia|Scotland|Senegal|Serbia|"
        + "Singapore|Slovakia|Slovenia|South Africa|Spain|España|Sri Lanka|Sweden|Switzerland|Taiwan|Tanzania|"
        + "Thailand|Tunisia|Turkey|Türkiye|Uganda|Ukraine|United Arab Emirates|United Kingdom|Uruguay|Uzbekistan|"
        + "Venezuela|Vietnam|Wales|Zambia|Zimbabwe|Tbilisi";

    /// <param name="location">As written by the company, possibly several places separated by semicolons.</param>
    public static bool IsUs(string location)
    {
        if (UnitedStates().IsMatch(location))
        {
            return true;
        }

        // A job that is open in several places is fine if one of them is in the US.
        return location.Split([';', '|']).Any(IsUsPlace) || IsBareRemote(location);
    }

    private static bool IsUsPlace(string place) =>
        !ForeignCountry().IsMatch(place)
        && !ForeignCityWithStateCode().IsMatch(place)
        && (StateCode().IsMatch(place) || StateOrCity().IsMatch(place));

    /// <summary>"Remote", "Hybrid" or "Fully remote", without saying where.</summary>
    private static bool IsBareRemote(string location)
    {
        var words = location.ToLowerInvariant().Split([' ', ',', '-', '/', '(', ')', '%', ';'],
            StringSplitOptions.RemoveEmptyEntries);
        return words.Any(word => word is "remote" or "hybrid")
            && words.All(word => word is "remote" or "hybrid" or "fully" or "100" or "or" or "and");
    }

    // Case-sensitive, so that the words "us", "in", "or" and "me" don't count.
    [GeneratedRegex(@"(?i:\bUnited States\b)|\bUSA?\b|\bU\.S\.")]
    private static partial Regex UnitedStates();

    [GeneratedRegex($@"(?<!\w)(?:(?i:{ForeignCountries})|UK|U\.K\.|UAE|EMEA|APAC|LATAM)(?!\w)")]
    private static partial Regex ForeignCountry();

    // Country codes that are also state codes: Berlin isn't in Delaware and Tel Aviv isn't in Illinois.
    [GeneratedRegex(@"\b(?:"
        + @"(?:Berlin|Munich|München|Hamburg|Frankfurt|Cologne|Köln|Düsseldorf|Stuttgart|Leipzig)\W+DE"
        + @"|(?:Bangalore|Bengaluru|Hyderabad|Pune|Mumbai|Delhi|New Delhi|Gurgaon|Gurugram|Noida|Chennai|Kolkata|Ahmedabad)\W+IN"
        + @"|(?:Tel Aviv|Tel Aviv-Yafo|Jerusalem|Haifa|Herzliya|Ramat Gan|Petah Tikva)\W+IL"
        + @"|(?:Toronto|Montreal|Montréal|Vancouver|Ottawa|Calgary|Edmonton|Waterloo|Winnipeg|Halifax)\W+CA"
        + @"|(?:Bogota|Bogotá|Medellin|Medellín|Cali|Barranquilla)\W+CO"
        + @"|(?:Buenos Aires|Cordoba|Córdoba|Rosario|Mendoza)\W+AR"
        + @"|(?:Jakarta|Bali|Bandung)\W+ID"
        + @"|(?:Casablanca|Rabat|Marrakesh)\W+MA)\b")]
    private static partial Regex ForeignCityWithStateCode();

    // Only after a separator or at the start, as in "Austin, TX", "Remote - CA" or "NY / SF".
    [GeneratedRegex($@"(?:^|[,/(–—-])\s*(?:{StateCodes})\b")]
    private static partial Regex StateCode();

    [GeneratedRegex($@"\b(?:(?i:{StateNames}|{Cities})|SF|D\.C\.)(?!\w)")]
    private static partial Regex StateOrCity();
}
