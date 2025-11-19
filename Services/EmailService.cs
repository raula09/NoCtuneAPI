using System.Net;
using System.Net.Mail;

namespace NoctuneAuthApi.Services;

public class EmailService : IEmailService
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _user;
    private readonly string _pass;

    public EmailService(IConfiguration config)
    {
        _host = config["SMTP_HOST"]!;
        _port = int.Parse(config["SMTP_PORT"]!);
        _user = config["SMTP_USER"]!;
        _pass = config["SMTP_PASS"]!;
    }

    public async Task SendAsync(string to, string subject, string body)
    {
        using var client = new SmtpClient(_host, _port)
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(_user, _pass)
        };

        var msg = new MailMessage(_user, to, subject, body)
        {
            IsBodyHtml = true
        };

        await client.SendMailAsync(msg);
    }
}
