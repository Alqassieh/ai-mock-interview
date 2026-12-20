using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Auth;
using MockInterview.Api.Data;
using MockInterview.Api.Email;
using MockInterview.Api.Interviews;
using MockInterview.Api.Jobs;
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

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options => ConfigureCookie(options, "session", TimeSpan.FromDays(7)))
    .AddCookie(CodeEndpoints.PendingScheme, options =>
    {
        ConfigureCookie(options, "pending", PendingSignIns.Lifetime);
        options.SlidingExpiration = false;
    });
builder.Services.AddAuthorization();
builder.Services.AddAuthRateLimit();
builder.Services.AddScoped<PendingSignIns>();
builder.Services.AddScoped<RememberedDevices>();

builder.Services.AddOptions<EmailOptions>().BindConfiguration("Email")
    .Validate(options => options.Host != "" && options.Port > 0 && options.From != "",
        "Email:Host, Email:Port and Email:From are required (see README).")
    .ValidateOnStart();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();

builder.Services.AddHttpClient<ILlmClient, GeminiClient>(client => client.Timeout = TimeSpan.FromSeconds(90))
    .RedactLoggedHeaders([GeminiClient.ApiKeyHeader]);
builder.Services.AddSingleton<PromptLibrary>();
builder.Services.AddScoped<StructuredLlm>();

builder.Services.AddOptions<InterviewOptions>().BindConfiguration("Interview")
    .Validate(options => options.SecondsPerQuestion > 0, "Interview:SecondsPerQuestion must be positive.")
    .ValidateOnStart();
builder.Services.AddScoped<InterviewGenerator>();
builder.Services.AddScoped<Interviewer>();
builder.Services.AddScoped<InterviewEvaluator>();
builder.Services.AddSingleton<EvaluationQueue>();
builder.Services.AddHostedService<EvaluationWorker>();
builder.Services.AddHostedService<EvaluationRecovery>();

builder.Services.AddScoped<ResumeProfiles>();
builder.Services.AddJobs();
builder.Services.AddJobRateLimits();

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
app.UseRateLimiter(); // after authentication, because some limits are per user

app.MapGet("/api/health", async (AppDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new HealthResponse("ok", "connected"))
        : Results.Json(new HealthResponse("error", "disconnected"),
            statusCode: StatusCodes.Status503ServiceUnavailable));

app.MapAuthEndpoints();
app.MapCodeEndpoints();
app.MapResumeEndpoints();
app.MapInterviewEndpoints();
app.MapInterviewSessionEndpoints();
app.MapJobEndpoints();

app.Run();

static void ConfigureCookie(CookieAuthenticationOptions options, string name, TimeSpan lifetime)
{
    options.Cookie.Name = name;
    options.Cookie.HttpOnly = true;
    options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.ExpireTimeSpan = lifetime;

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
}

public record HealthResponse(string Status, string Db);
