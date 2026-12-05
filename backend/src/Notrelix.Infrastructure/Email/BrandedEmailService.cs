using Notrelix.Infrastructure.Configuration;

namespace Notrelix.Infrastructure.Email;

/// <summary>
/// The one place an email body gets its shell: every template returns a content fragment, and this decorator wraps it with
/// <see cref="EmailLayout"/> before the transport sends it. A body that is already a full document (a row queued before the shell
/// existed) passes through unchanged.
/// </summary>
public sealed class BrandedEmailService(IEmailService inner, IOptions<FrontendOptions> frontend) : IEmailService
{
    public IEmailService Inner => inner;

    public Task<EmailDeliveryResult> SendAsync(EmailDeliveryRequest request, CancellationToken cancellationToken = default)
    {
        var appBaseUrl = frontend.AppBaseUrlOrNull();
        var brand = appBaseUrl is null ? EmailBrand.None : EmailBrand.FromAppBaseUrl(appBaseUrl);
        return inner.SendAsync(request with { BodyHtml = Brand(request.BodyHtml, brand) }, cancellationToken);
    }

    public static string Brand(string bodyHtml, EmailBrand brand)
    {
        var start = bodyHtml.AsSpan().TrimStart();
        return start.StartsWith("<!DOCTYPE", StringComparison.OrdinalIgnoreCase)
            || start.StartsWith("<html", StringComparison.OrdinalIgnoreCase)
            ? bodyHtml
            : EmailLayout.Wrap(bodyHtml, brand);
    }
}
