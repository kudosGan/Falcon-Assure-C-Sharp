using System.Net.Mail;
using Microsoft.Extensions.Logging;

namespace Falcon.Data;

/// <summary>Email. Demo mode and missing SMTP settings never send anything real.</summary>
public sealed class Mail(AppSettings settings, ILogger<Mail>? log = null)
{
    private static readonly HashSet<string> LocalCatchers = ["mailpit", "localhost", "127.0.0.1"];

    public bool Allowed => settings.SmtpHost.Length > 0 &&
        !(settings.DemoMode && !LocalCatchers.Contains(settings.SmtpHost));

    public async Task SendAsync(string to, string subject, string body)
    {
        if (!Allowed)
        {
            log?.LogInformation("mail not sent (no SMTP or demo mode): {Subject} -> {To}", subject, to);
            return;
        }
        try
        {
            using var message = new MailMessage(settings.MailFrom, to, subject.ReplaceLineEndings(" "), body);
            using var smtp = new SmtpClient(settings.SmtpHost, settings.SmtpPort);
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await smtp.SendMailAsync(message, timeout.Token);
        }
        catch (Exception e) when (e is SmtpException or OperationCanceledException or FormatException)
        {
            log?.LogWarning("mail failed: {Error}", e.Message);
        }
    }
}
