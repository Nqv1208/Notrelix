using Notrelix.Application.Features.Notifications.WorkspaceInvitations.Abstractions;
using Notrelix.Application.Features.Notifications.Email;
using Notrelix.Infrastructure.Configuration;
using Notrelix.Infrastructure.Email;
using Notrelix.Infrastructure.Notifications.Links;
using Notrelix.Infrastructure.Notifications.Email;
using Notrelix.Infrastructure.Options;

namespace Notrelix.Infrastructure;

public static class EmailRegistration
{
    public static IServiceCollection AddEmail(
        this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection("Smtp"))
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.Host),
                "Smtp:Host is required when Smtp:Enabled is true.")
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.FromEmail),
                "Smtp:FromEmail is required when Smtp:Enabled is true.")
            .Validate(
                o => !o.Enabled || o.Port is > 0 and <= 65535,
                "Smtp:Port must be between 1 and 65535 when Smtp:Enabled is true.")
            .Validate(
                o => !o.Enabled || o.IsEncryptionSatisfied(),
                "Smtp:EnableSsl must be true unless Smtp:Host is localhost, 127.0.0.1 or ::1.")
            .ValidateOnStart();

        services
            .AddOptions<EmailOptions>()
            .Bind(configuration.GetSection("Email"))
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.ApiKey),
                "Email:ApiKey is required when Email:Enabled is true.")
            .Validate(
                o => !o.Enabled || !string.IsNullOrWhiteSpace(o.FromEmail),
                "Email:FromEmail is required when Email:Enabled is true.")
            .ValidateOnStart();

        var smtpOptions = configuration
            .GetSection("Smtp")
            .Get<SmtpOptions>() ?? new SmtpOptions();

        var emailOptions = configuration
            .GetSection("Email")
            .Get<EmailOptions>() ?? new EmailOptions();

        Type transport;
        if (smtpOptions.Enabled)
        {
            transport = typeof(SmtpEmailService);
        }
        else if (emailOptions.Enabled)
        {
            // ResendEmailService takes IResend, which the SDK does not register on its own (SDK 0.4.0 registration:
            // AddOptions + typed HttpClient + ResendClientOptions + IResend). The key comes from the bound Email options.
            services.AddOptions();
            services.AddHttpClient<ResendClient>();
            services
                .AddOptions<ResendClientOptions>()
                .Configure<IOptions<EmailOptions>>((client, email) => client.ApiToken = email.Value.ApiKey);
            services.AddTransient<IResend, ResendClient>();
            transport = typeof(ResendEmailService);
        }
        else
        {
            transport = typeof(NoopEmailService);
        }

        // Every transport sits behind the decorator that wraps each body in the shared shell once.
        services.AddTransient(transport);
        services.AddTransient<IEmailService>(sp => new BrandedEmailService(
            (IEmailService)sp.GetRequiredService(transport),
            sp.GetRequiredService<IOptions<FrontendOptions>>()));

        services.AddScoped<IEmailOutboxWriter, EmailOutboxWriter>();
        services.AddScoped<IWorkspaceInvitationLinkBuilder, WorkspaceInvitationLinkBuilder>();
        services.AddScoped<IEmailVerificationLinkBuilder, EmailVerificationLinkBuilder>();
        services.AddScoped<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityPageLink, SecurityPageLink>();
        services.AddScoped<IEmailTemplateMaterializer, WorkspaceInvitationEmailMaterializer>();
        services.AddScoped<IEmailTemplateMaterializer, ResourceInvitationEmailMaterializer>();
        services.AddScoped<IEmailTemplateMaterializer, EmailVerificationEmailMaterializer>();
        services.AddScoped<IEmailTemplateMaterializerRegistry, EmailTemplateMaterializerRegistry>();

        services
            .AddOptions<FrontendOptions>()
            .Bind(configuration.GetSection(FrontendOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate(
                o => o.AppBaseUrl is not null
                    && o.AppBaseUrl.IsAbsoluteUri
                    && o.AppBaseUrl.Scheme is "http" or "https",
                "Frontend:AppBaseUrl must be an absolute http(s) URI.")
            .ValidateOnStart();

        return services;
    }
}
