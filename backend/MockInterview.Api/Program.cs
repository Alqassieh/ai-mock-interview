using Microsoft.EntityFrameworkCore;
using MockInterview.Api.Data;

var builder = WebApplication.CreateBuilder(args);

// Supplied by the ConnectionStrings__Default environment variable or user secrets.
var connectionString = builder.Configuration.GetConnectionString("Default")
    ?? throw new InvalidOperationException(
        "Connection string 'Default' is missing. Set ConnectionStrings__Default or use user secrets (see README).");

builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));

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

app.MapGet("/api/health", async (AppDbContext db, CancellationToken cancellationToken) =>
    await db.Database.CanConnectAsync(cancellationToken)
        ? Results.Ok(new HealthResponse("ok", "connected"))
        : Results.Json(new HealthResponse("error", "disconnected"),
            statusCode: StatusCodes.Status503ServiceUnavailable));

app.Run();

public record HealthResponse(string Status, string Db);
