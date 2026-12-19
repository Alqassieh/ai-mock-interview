using Microsoft.EntityFrameworkCore;

namespace MockInterview.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options);
