using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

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
    }
}
