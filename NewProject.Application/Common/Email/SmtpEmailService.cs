using System.Net;
using System.Net.Mail;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace NewProject.Application.Common.Email
{
    public class EmailOptions
    {
        public const string SectionName = "Email";

        public bool Enabled { get; set; }
        public string Host { get; set; } = string.Empty;
        public int Port { get; set; } = 25;
        public bool EnableSsl { get; set; }
        public string? UserName { get; set; }
        public string? Password { get; set; }
        public string From { get; set; } = string.Empty;
        public string FromDisplayName { get; set; } = "MultiFormat";

        // Si tiene valor, todos los correos se redirigen a esta direccion (modo prueba).
        public string? TestRecipient { get; set; }

        // URL publica de la app, usada en el boton de los correos.
        public string AppUrl { get; set; } = "https://juainet1/DotNet/";
    }

    public class SmtpEmailService : IEmailService
    {
        private readonly EmailOptions _options;
        private readonly ILogger<SmtpEmailService> _logger;

        public SmtpEmailService(IOptions<EmailOptions> options, ILogger<SmtpEmailService> logger)
        {
            _options = options.Value;
            _logger = logger;
        }

        public async Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            if (!_options.Enabled || string.IsNullOrWhiteSpace(_options.Host) || string.IsNullOrWhiteSpace(_options.From))
            {
                _logger.LogInformation("Correo deshabilitado. Asunto: {Subject}", message.Subject);
                return;
            }

            var recipients = string.IsNullOrWhiteSpace(_options.TestRecipient)
                ? message.To.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList()
                : new List<string> { _options.TestRecipient! };

            if (recipients.Count == 0)
            {
                return;
            }

            var subject = message.Subject;
            var body = message.Body;
            if (!string.IsNullOrWhiteSpace(_options.TestRecipient))
            {
                var original = string.Join(", ", message.To);
                body = message.IsHtml
                    ? $"<div style=\"font-family:Segoe UI,Arial,sans-serif;background:#fff3e6;border:1px solid #fb8421;color:#162852;padding:8px 12px;font-size:12px;margin-bottom:8px\"><b>MODO PRUEBA</b> &middot; Destinatarios originales: {System.Net.WebUtility.HtmlEncode(original)}</div>{body}"
                    : $"[MODO PRUEBA] Destinatarios originales: {original}\r\n\r\n{body}";
            }

            try
            {
                using var mail = new MailMessage
                {
                    From = new MailAddress(_options.From, _options.FromDisplayName),
                    Subject = subject,
                    Body = body,
                    IsBodyHtml = message.IsHtml,
                    SubjectEncoding = System.Text.Encoding.UTF8,
                    BodyEncoding = System.Text.Encoding.UTF8
                };
                foreach (var recipient in recipients)
                {
                    mail.To.Add(recipient);
                }

                using var client = new SmtpClient(_options.Host, _options.Port)
                {
                    EnableSsl = _options.EnableSsl,
                    DeliveryMethod = SmtpDeliveryMethod.Network,
                    UseDefaultCredentials = false
                };
                if (!string.IsNullOrWhiteSpace(_options.UserName))
                {
                    client.Credentials = new NetworkCredential(_options.UserName, _options.Password);
                }

                await client.SendMailAsync(mail, cancellationToken);
                _logger.LogInformation("Correo enviado a {Recipients}. Asunto: {Subject}", string.Join(", ", recipients), subject);
            }
            catch (Exception ex)
            {
                // El correo nunca debe romper la operacion que lo origino.
                _logger.LogError(ex, "Error al enviar correo a {Recipients}. Asunto: {Subject}", string.Join(", ", recipients), subject);
            }
        }
    }
}
