namespace MockInterview.Api.Email;

public static class CodeEmail
{
    public const string Subject = "Your AI Mock Interview code";

    public static string Html(string code) => $"""
        <!DOCTYPE html>
        <html lang="en">
        <body style="margin:0;padding:32px 16px;background:#f8fafc;font-family:Arial,Helvetica,sans-serif;color:#0f172a">
          <div style="max-width:440px;margin:0 auto;padding:32px;background:#ffffff;border:1px solid #e2e8f0;border-radius:12px;text-align:center">
            <p style="margin:0 0 24px;font-size:18px;font-weight:bold">AI Mock Interview</p>
            <p style="margin:0 0 16px;font-size:15px">Your verification code is:</p>
            <p style="margin:0 0 16px;font-size:36px;font-weight:bold;letter-spacing:8px">{code}</p>
            <p style="margin:0 0 24px;font-size:14px;color:#475569">This code expires in 10 minutes.</p>
            <p style="margin:0;font-size:13px;color:#475569">If this wasn't you, change your password.</p>
          </div>
        </body>
        </html>
        """;
}
