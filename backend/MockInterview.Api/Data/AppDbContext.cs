using Microsoft.EntityFrameworkCore;

namespace MockInterview.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<PendingSignIn> PendingSignIns => Set<PendingSignIn>();
    public DbSet<RememberedDevice> RememberedDevices => Set<RememberedDevice>();
    public DbSet<Resume> Resumes => Set<Resume>();
    public DbSet<ResumeProfile> ResumeProfiles => Set<ResumeProfile>();
    public DbSet<Interview> Interviews => Set<Interview>();
    public DbSet<Question> Questions => Set<Question>();
    public DbSet<Answer> Answers => Set<Answer>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobFitReport> JobFitReports => Set<JobFitReport>();
    public DbSet<JobScan> JobScans => Set<JobScan>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>().HasIndex(user => user.GoogleSubjectId).IsUnique();
        modelBuilder.Entity<User>().HasIndex(user => user.Email).IsUnique();

        modelBuilder.Entity<PendingSignIn>(pending =>
        {
            pending.HasOne<User>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            pending.HasIndex(p => p.ExpiresAt);
            pending.Property(p => p.Purpose).HasConversion<string>();
        });

        modelBuilder.Entity<RememberedDevice>(device =>
        {
            device.HasOne<User>().WithMany().HasForeignKey(d => d.UserId);
            device.HasIndex(d => new { d.UserId, d.TokenHash }).IsUnique();
        });

        modelBuilder.Entity<Resume>().HasOne<User>().WithMany().HasForeignKey(resume => resume.UserId);
        modelBuilder.Entity<Resume>().HasIndex(resume => new { resume.UserId, resume.UploadedAt });

        modelBuilder.Entity<ResumeProfile>(profile =>
        {
            profile.HasKey(p => p.ResumeId);
            profile.HasOne<Resume>().WithOne().HasForeignKey<ResumeProfile>(p => p.ResumeId);
        });

        modelBuilder.Entity<Interview>(interview =>
        {
            interview.HasOne<User>().WithMany().HasForeignKey(i => i.UserId);
            interview.HasOne<Resume>().WithMany().HasForeignKey(i => i.ResumeId).OnDelete(DeleteBehavior.SetNull);
            interview.HasOne(i => i.Job).WithMany().HasForeignKey(i => i.JobId).OnDelete(DeleteBehavior.SetNull);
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

        modelBuilder.Entity<Company>(company =>
        {
            company.HasIndex(c => new { c.Ats, c.Slug }).IsUnique();
            company.Property(c => c.Ats)
                .HasConversion(ats => ats.ToApiName(), name => Enum.Parse<Ats>(name, ignoreCase: true));
        });

        modelBuilder.Entity<Job>(job =>
        {
            job.HasIndex(j => new { j.Ats, j.ExternalId }).IsUnique();
            job.HasIndex(j => j.PostedAt);
            job.HasIndex(j => j.LastSeenAt);
            job.Property(j => j.Ats)
                .HasConversion(ats => ats.ToApiName(), name => Enum.Parse<Ats>(name, ignoreCase: true));
            job.Property(j => j.Sponsorship).HasConversion(
                sponsorship => sponsorship.ToApiName(), name => Enum.Parse<Sponsorship>(name, ignoreCase: true));
        });

        modelBuilder.Entity<JobFitReport>(report =>
        {
            report.HasKey(r => new { r.ResumeId, r.JobFingerprint });
            report.HasOne<Resume>().WithMany().HasForeignKey(r => r.ResumeId);
            report.Property(r => r.ReportJson).HasColumnType("jsonb");
        });

        modelBuilder.Entity<JobScan>().HasIndex(scan => scan.FinishedAt);
    }
}
