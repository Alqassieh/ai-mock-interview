using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Interviews;
using MockInterview.Api.Llm;
using MockInterview.Api.Resumes;

var builder = WebApplication.CreateBuilder(args);

// Supplied by the ConnectionStrings__Default environment variable or user secrets.
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "Connection string 'Default' is missing. Set ConnectionStrings__Default or use user secrets (see README).");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

// Required at startup: without an audience, Google's library would accept tokens issued to any app.
var googleClientId = builder.Configuration["Google:ClientId"];
if (googleClientId?.EndsWith(".apps.googleusercontent.com") != true)
{
    throw new InvalidOperationException(
        "Google:ClientId is missing or is not a Google client ID. Set it with user secrets (see README).");
}

builder.Services.AddSingleton<IGoogleTokenVerifier>(new GoogleTokenVerifier(googleClientId));

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "session";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = TimeSpan.FromDays(7);

        // This is an API: answer with a status code instead of redirecting to a login page.
        options.Events.OnRedirectToLogin = context =>
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        };
        options.Events.OnRedirectToAccessDenied = context =>
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddHttpClient<ILlmClient, GeminiClient>(client => client.Timeout = TimeSpan.FromSeconds(90))
    .RedactLoggedHeaders([GeminiClient.ApiKeyHeader]);
builder.Services.AddSingleton<PromptLibrary>();
builder.Services.AddScoped<StructuredLlm>();

builder.Services.AddOptions<InterviewOptions>().BindConfiguration("Interview")
    .Validate(options => options.SecondsPerQuestion > 0, "Interview:SecondsPerQuestion must be positive.")
    .ValidateOnStart();
builder.Services.AddScoped<InterviewGenerator>();
builder.Services.AddScoped<InterviewEvaluator>();
builder.Services.AddSingleton<EvaluationQueue>();
builder.Services.AddHostedService<EvaluationWorker>();
builder.Services.AddHostedService<EvaluationRecovery>();

// Only set in appsettings.Development.json; with no origin configured, no cross-origin access is allowed.
var allowedOrigin = builder.Configuration["Cors:AllowedOrigin"];
builder.Services.AddCors(options => options.AddDefaultPolicy(policy =>
{
    if (!string.IsNullOrEmpty(allowedOrigin))
    {
        policy.WithOrigins(allowedOrigin).AllowAnyHeader().AllowAnyMethod();
    }
}));

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/api/health", async (AppDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new HealthResponse("ok", "connected"))
        : Results.Json(new HealthResponse("error", "disconnected"),
            statusCode: StatusCodes.Status503ServiceUnavailable));

app.MapAuthEndpoints();
app.MapResumeEndpoints();
app.MapInterviewEndpoints();
app.MapInterviewSessionEndpoints();

app.Run();

public record HealthResponse(string Status, string Db);
