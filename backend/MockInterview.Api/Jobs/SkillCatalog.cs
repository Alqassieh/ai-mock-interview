using System.Text.RegularExpressions;

namespace MockInterview.Api.Jobs;

/// <summary>
/// The tech skills that are recognized in job descriptions and resumes. Using the same list for both is what makes
/// them comparable.
/// </summary>
public static class SkillCatalog
{
    private record Skill(string Name, Regex Pattern);

    // The first name is the one that is shown. Words that are also normal English ("react quickly", "go to market")
    // are in the second list, which is case-sensitive.
    private static readonly string[][] Names =
    [
        // Languages
        ["C#", "csharp", "c sharp"], ["C++", "cpp"], ["Java"], ["JavaScript", "ECMAScript", "ES6"],
        ["TypeScript", "JS/TS", "TS/JS"], ["Python", "Python3"], ["Golang"], ["Ruby"], ["PHP"], ["Kotlin"], ["Scala"],
        ["Objective-C"], ["MATLAB"], ["Perl"], ["Elixir"], ["Haskell"], ["Solidity"], ["SQL"], ["Bash", "shell scripting"],
        ["PowerShell"], ["HTML", "HTML5"], ["CSS", "CSS3"], ["Sass", "SCSS"],
        // Web and mobile
        ["React", "React.js", "ReactJS"], ["React Native"], ["Next.js", "NextJS"], ["Angular", "AngularJS"],
        ["Vue", "Vue.js", "VueJS"], ["Svelte", "SvelteKit"], ["Redux"], ["Tailwind CSS", "Tailwind"],
        ["Node.js", "NodeJS"], ["Express", "Express.js", "ExpressJS", "Node/Express"], ["NestJS", "Nest.js"],
        [".NET", ".NET Core", "dotnet", "ASP.NET", "ASP.NET Core"], ["Entity Framework", "EF Core"],
        ["Spring", "Spring Boot", "SpringBoot", "Spring Framework", "Spring MVC", "Java/Spring"], ["Django"], ["Flask"], ["FastAPI"],
        ["Ruby on Rails", "Rails"], ["Laravel"], ["GraphQL"], ["REST APIs", "RESTful", "REST API"], ["gRPC"],
        ["Android"], ["iOS"], ["Flutter"], ["SwiftUI"],
        // Data
        ["PostgreSQL", "Postgres"], ["MySQL"], ["SQL Server", "MSSQL", "T-SQL"], ["Oracle Database", "PL/SQL"],
        ["SQLite"], ["MongoDB", "Mongo"], ["Redis"], ["Elasticsearch", "Elastic Search", "OpenSearch"],
        ["DynamoDB"], ["Cassandra"], ["Snowflake"], ["BigQuery"], ["Redshift"], ["Databricks"],
        ["Apache Spark", "PySpark"], ["Kafka"], ["RabbitMQ"], ["Airflow"], ["dbt"], ["Tableau"], ["Power BI", "PowerBI"],
        // AI
        ["Machine Learning"], ["Deep Learning"], ["PyTorch"], ["TensorFlow"], ["scikit-learn", "sklearn"],
        ["pandas"], ["NumPy"], ["NLP", "natural language processing"], ["LLMs", "LLM", "large language models"],
        ["Computer Vision"],
        // Cloud and tools
        ["AWS", "Amazon Web Services"], ["Azure"], ["Google Cloud", "GCP"], ["Docker"],
        ["Kubernetes", "K8s"], ["Terraform"], ["Ansible"], ["Jenkins"], ["GitHub Actions"],
        ["CI/CD", "CICD", "continuous integration"], ["Linux", "Unix"], ["Git"], ["Datadog"], ["Prometheus"],
        ["Grafana"], ["Microservices", "microservice"], ["Figma"], ["Jira"], ["Salesforce"], ["Selenium"],
        ["Playwright"], ["Cypress"],
    ];

    private static readonly string[][] CaseSensitive =
    [
        ["JavaScript", "JS"], ["Swift"], ["Rust"], ["Apache Spark", "Spark"],
        ["Excel", "Microsoft Excel"], ["Looker"], ["Unity", "Unity3D"],
    ];

    private static readonly string[] EnglishWords = ["React", "Flask", "Flutter", "Angular"];

    // These are too common as names ("Silver Spring", "American Express", "Unity") to count on their own.
    private static readonly string[] NeedAlias = ["Express", "Spring", "Unity"];

    // "Go" is only the language in a list or next to a word that says so, not in "Go-to-market" or "Go above".
    private const string Go =
        @"(?<=[,/(•-] ?|\b(?:in|and|or|with|using|like) )Go(?= ?[,/);.](?! ?No\b|No[A-Z-])| (?:and|or|programming|developer|engineer|services?|experience)\b|\s*$)"
        + @"|(?<![\w-])Go(?= (?:programming|developer)\b)";

    private static readonly Skill[] Skills = Build();

    /// <summary>The skills mentioned in the text, in the order of the list.</summary>
    public static string[] Find(string text) =>
        [.. Skills.Where(skill => skill.Pattern.IsMatch(text)).Select(skill => skill.Name).Distinct()];

    private static Skill[] Build()
    {
        var patterns = new List<Skill>();
        foreach (var names in Names)
        {
            var ambiguous = EnglishWords.Contains(names[0]) || names.Contains("Rails");
            patterns.Add(new Skill(names[0] == "Golang" ? "Go" : names[0], Pattern(names, ignoreCase: !ambiguous)));
        }

        patterns.AddRange(CaseSensitive.Select(names => new Skill(names[0], Pattern(names, ignoreCase: false))));
        patterns.Add(new Skill("Go", new Regex(Go, RegexOptions.Compiled | RegexOptions.Multiline)));
        return [.. patterns];
    }

    // Not \b, which doesn't work next to the symbols in "C#", "C++" and ".NET". The dots keep "JS" out of "Node.js".
    private static Regex Pattern(string[] names, bool ignoreCase) => new(
        $@"(?<![A-Za-z0-9_]|[A-Za-z0-9]\.)(?:{string.Join('|', names.Where(name => !NeedAlias.Contains(name)).OrderByDescending(name => name.Length).Select(Regex.Escape))})(?![A-Za-z0-9_+#])",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | (ignoreCase ? RegexOptions.IgnoreCase : RegexOptions.None));
}
