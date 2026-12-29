using System.Reflection;
using System.Text.RegularExpressions;
using Notrelix.API;
using Notrelix.Application.Features.Billing.Webhooks;
using Notrelix.Domain.Billing.Subscriptions;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Architecture.Tests.DataAccess;

/// <summary>
/// The product never takes or keeps a card: the provider's hosted pages collect it. No entity, request, answer or setting of
/// ours may have a member that would hold a card number, its security code or its full expiry.
/// </summary>
public class CardDataArchitectureTests
{
    private static readonly Regex CardMember = new(
        "^(Pan|Cvc|Cvv|CardNumber|CardNo|CardCvc|CardCvv|SecurityCode|CardSecurityCode|PrimaryAccountNumber|Track[12]Data)$",
        RegexOptions.IgnoreCase);

    [Fact]
    public void NoTypeOfTheProduct_HasAMemberForACardNumberOrSecurityCode()
    {
        Assembly[] product =
        [
            typeof(Subscription).Assembly, typeof(BillingReceiptPayload).Assembly,
            typeof(ApplicationDbContext).Assembly, typeof(Program).Assembly,
        ];

        var members = product.SelectMany(a => a.GetTypes())
            .SelectMany(t => t.GetMembers(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            .Where(m => m is PropertyInfo or FieldInfo && CardMember.IsMatch(m.Name))
            .Select(m => $"{m.DeclaringType!.FullName}.{m.Name}")
            .ToList();

        members.Should().BeEmpty("card data is collected and held by the payment provider only");
    }
}
