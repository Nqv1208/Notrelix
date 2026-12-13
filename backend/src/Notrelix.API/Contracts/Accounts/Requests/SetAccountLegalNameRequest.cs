namespace Notrelix.API.Contracts.Accounts.Requests;

public sealed record SetAccountLegalNameRequest(string? LegalName, long ExpectedVersion);
