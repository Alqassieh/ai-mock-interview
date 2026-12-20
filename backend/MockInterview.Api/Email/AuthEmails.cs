using MockInterview.Api.Data;

namespace MockInterview.Api.Email;

public record EmailContent(string Subject, string Html);

public static class AuthEmails
{
    public static EmailContent Code(SignInPurpose purpose, string code)
    {
        var (intro, notYou) = purpose == SignInPurpose.VerifyEmail
            ? ("Enter this code to confirm your email address:", "If this wasn't you, you can ignore this email.")
            : ("Enter this code to log in:", "If this wasn't you, change your password.");
        return new EmailContent("Your AI Mock Interview code", Page($"""
            <p style="margin:0 0 16px;font-size:15px">{intro}</p>
            <p style="margin:0 0 16px;font-size:36px;font-weight:bold;letter-spacing:8px">{code}</p>
            <p style="margin:0 0 24px;font-size:14px;color:#475569">This code expires in 10 minutes.</p>
            <p style="margin:0;font-size:13px;color:#475569">{notYou}</p>
            """));
    }

    public static EmailContent AlreadyRegistered() => new("You already have an AI Mock Interview account", Page("""
        <p style="margin:0 0 16px;font-size:15px">Someone tried to sign up with your email address, but you already have an account.</p>
        <p style="margin:0 0 24px;font-size:14px;color:#475569">If this was you, log in instead, with your password or with Google.</p>
        <p style="margin:0;font-size:13px;color:#475569">If this wasn't you, you can ignore this email. Nothing has changed.</p>
        """));

    private static string Page(string content) => $"""
        <!DOCTYPE html>
        <html lang="en">
        <body style="margin:0;padding:32px 16px;background:#f8fafc;font-family:Arial,Helvetica,sans-serif;color:#0f172a">
          <div style="max-width:440px;margin:0 auto;padding:32px;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;text-align:center">
            <p style="margin:0 0 24px;font-size:18px;font-weight:bold">AI Mock Interview</p>
            {content}
          </div>
        </body>
        </html>
        """;
}
