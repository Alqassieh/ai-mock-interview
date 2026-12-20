using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MockInterview.Api.Interviews;
using MockInterview.Api.Jobs;

namespace MockInterview.Api.Tests;

// Runs against the real database, so Postgres must be up (docker compose up -d) and migrated.
public class ApiFactory : WebApplicationFactory<Program>
{
    public ApiFactory()
    {
        // The session cookie is Secure, so the test client only sends it back over https.
        ClientOptions.BaseAddress = new Uri("https://localhost");
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Google:ClientId", "test.apps.googleusercontent.com");
        builder.UseSetting("Llm:ApiKey", ""); // tests must never call the real AI service

        // Don't wait between attempts.
        for (var i = 0; i < 3; i++)
        {
            builder.UseSetting($"Interview:EvaluationRetrySeconds:{i}", "0");
        }

        // The database is shared with the development app: don't evaluate its interrupted interviews,
        // and never scan the real job boards.
        builder.ConfigureTestServices(services =>
        {
            services.Remove(services.Single(service => service.ImplementationType == typeof(EvaluationRecovery)));
            services.Remove(services.Single(service => service.ImplementationType == typeof(JobScanService)));
        });
    }
}
