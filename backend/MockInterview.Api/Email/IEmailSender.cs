namespace MockInterview.Api.Email;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken);
}
