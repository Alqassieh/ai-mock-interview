using Microsoft.EntityFrameworkCore;

namespace MockInterview.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<EmailCode> EmailCodes => Set<EmailCode>();
    public DbSet<BackupCode> BackupCodes => Set<BackupCode>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Answer> Answers => Set<Answer>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.GoogleSubjectId).IsUnique();
        modelBuilder.Entity<User>().HasIndex(user => user.Email).IsUnique();

        modelBuilder.Entity<EmailCode>(code =>
        {
            code.HasKey(c => new { c.UserId, c.Purpose });
            code.HasOne<User>().WithMany().HasForeignKey(c => c.UserId);
            code.Property(c => c.Purpose).HasConversion<string>();
        });

        modelBuilder.Entity<BackupCode>().HasOne<User>().WithMany().HasForeignKey(code => code.UserId);

        modelBuilder.Entity<Resume>().HasOne<User>().WithMany().HasForeignKey(resume => resume.UserId);
        modelBuilder.Entity<Resume>().HasIndex(resume => new { resume.UserId, resume.UploadedAt });

        modelBuilder.Entity<Interview>(interview =>
        {
            interview.HasOne<User>().WithMany().HasForeignKey(i => i.UserId);
            interview.HasOne<Resume>().WithMany().HasForeignKey(i => i.ResumeId).OnDelete(DeleteBehavior.SetNull);
            interview.HasIndex(i => new { i.UserId, i.CreatedAt });
            interview.Property(i => i.JobTitle).HasMaxLength(100);
            interview.Property(i => i.Status).HasConversion<string>();
            interview.Property(i => i.AnalysisJson).HasColumnType("jsonb");
            interview.Property(i => i.SummaryJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<Question>(question =>
        {
            question.HasIndex(q => new { q.InterviewId, q.Order }).IsUnique();
            question.HasOne<Question>().WithMany().HasForeignKey(q => q.ParentQuestionId)
                .OnDelete(DeleteBehavior.Cascade);
            question.Property(q => q.Type).HasConversion<string>();
        });
    }
}
