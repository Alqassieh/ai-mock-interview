using MailKit;
using MailKit.Net.Smtp;
using MailKit.Security;
using Microsoft.Extensions.Options;
using MimeKit;

namespace MockInterview.Api.Email;

public class EmailOptions
{
    public string Host { get; set; } = "";
    public int Port { get; set; }
    public string From { get; set; } = "";
}

public class SmtpEmailSender(IOptions<EmailOptions> options) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string html, CancellationToken cancellationToken)
    {
        var message = new MimeMessage
        {
            Subject = subject,
            Body = new TextPart("html") { Text = html },
        };
        message.From.Add(MailboxAddress.Parse(options.Value.From));
        message.To.Add(MailboxAddress.Parse(to));

        // The user is waiting for the response, so don't use MailKit's default of two minutes.
        using var client = new SmtpClient { Timeout = 10_000 };
        await client.ConnectAsync(
            options.Value.Host, options.Value.Port, SecureSocketOptions.Auto, cancellationToken);
        await client.SendAsync(message, cancellationToken);
        await client.DisconnectAsync(quit: true, cancellationToken);
    }
}
