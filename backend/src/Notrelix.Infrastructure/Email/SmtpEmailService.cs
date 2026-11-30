using System.Net;
using System.Net.Mail;

namespace Notrelix.Infrastructure.Email
{
    public sealed class SmtpEmailService(IOptions<SmtpOptions> smtpOptions) : IEmailService
    {
        private readonly SmtpOptions _options = smtpOptions.Value;

        public async Task<EmailDeliveryResult> SendAsync(
            EmailDeliveryRequest request,
            CancellationToken cancellationToken = default)
        {
            using var message = BuildMessage(request, new MailAddress(_options.FromEmail, _options.FromName));

            using var client = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.EnableSsl
            };

            if (!string.IsNullOrWhiteSpace(_options.Username))
            {
                client.Credentials = new NetworkCredential(_options.Username, _options.Password);
            }

            await client.SendMailAsync(message, cancellationToken);
            return new EmailDeliveryResult("smtp", request.IdempotencyKey);
        }

        // With a text part the message is multipart/alternative; clients show the LAST alternative they support, so the
        // text/plain view goes first and the HTML view last.
        internal static MailMessage BuildMessage(EmailDeliveryRequest request, MailAddress from)
        {
            var message = new MailMessage
            {
                From = from,
                Subject = request.Subject,
            };
            if (string.IsNullOrWhiteSpace(request.BodyText))
            {
                message.Body = request.BodyHtml;
                message.IsBodyHtml = true;
            }
            else
            {
                message.AlternateViews.Add(
                    AlternateView.CreateAlternateViewFromString(request.BodyText, Encoding.UTF8, "text/plain"));
                message.AlternateViews.Add(
                    AlternateView.CreateAlternateViewFromString(request.BodyHtml, Encoding.UTF8, "text/html"));
            }

            message.To.Add(request.RecipientEmail);
            message.Headers.Add(
                "Message-ID",
                $"<{request.IdempotencyKey}@mail.notrelix>");
            return message;
        }
    }
}
