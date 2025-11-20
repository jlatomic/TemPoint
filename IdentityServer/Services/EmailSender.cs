using System.Text;
using Microsoft.Extensions.Options;

namespace softvertical.tempoint.IdentityServer.Services;

public interface IEmailSender
{
    Task SendAsync(string to, string subject, string htmlBody);
}

public class DevFileEmailSender : IEmailSender
{
    private readonly EmailOptions _opts;
    public DevFileEmailSender(IOptions<EmailOptions> opts) { _opts = opts.Value; Directory.CreateDirectory(_opts.PickupDirectory); }
    public async Task SendAsync(string to, string subject, string htmlBody)
    {
        var file = Path.Combine(_opts.PickupDirectory, $"{DateTime.UtcNow:yyyyMMdd_HHmmssfff}_{Sanitize(to)}.eml");
        var content = $"To: {to} Subject: {subject} Content-Type: text/html; charset=utf-8 {htmlBody}";
        await File.WriteAllTextAsync(file, content, Encoding.UTF8);
    }
    private static string Sanitize(string s) => string.Join("_", s.Split(Path.GetInvalidFileNameChars()));
}

public class EmailOptions
{
    public string PickupDirectory { get; set; } = Path.Combine(AppContext.BaseDirectory, "_emails");
}
