using Notrelix.API.Endpoints.Accounts.Commands;

namespace Notrelix.API.Endpoints.Accounts;

public static class MapAccountEndpoints
{
    public static IEndpointRouteBuilder RegisterAccountEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app
            .MapGroup("/api/v1/accounts")
            .WithTags("Accounts");

        group.MapListMyAccounts();
        group.MapCreateAccount();
        group.MapGetCurrentAccount();
        group.MapListAccountAudit();
        group.MapRenameAccount();
        group.MapSetAccountLegalName();
        group.MapAccountSecurityPolicy();
        group.MapAccountScim();
        group.MapAccountAdmin();

        return app;
    }
}
