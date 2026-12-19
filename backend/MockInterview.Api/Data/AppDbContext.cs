using Microsoft.EntityFrameworkCore;

namespace MockInterview.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<Resume> Resumes => Set<Resume>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.GoogleSubjectId).IsUnique();

        modelBuilder.Entity<Resume>().HasOne<User>().WithMany().HasForeignKey(resume => resume.UserId);
        modelBuilder.Entity<Resume>().HasIndex(resume => new { resume.UserId, resume.UploadedAt });
    }
}
