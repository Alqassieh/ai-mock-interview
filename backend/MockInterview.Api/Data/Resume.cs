namespace MockInterview.Api.Data;

public class Resume
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public required string FileName { get; set; }
    public required string ExtractedText { get; set; }
    public DateTime UploadedAt { get; set; }
}
