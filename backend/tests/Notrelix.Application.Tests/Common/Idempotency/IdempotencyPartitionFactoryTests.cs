using Notrelix.Testing.Application.Fakes;

namespace Notrelix.Application.Tests.Common.Idempotency;

/// <summary>The partition an idempotency key lives in: tenant-qualified, and per person for a request that names no Account.</summary>
public class IdempotencyPartitionFactoryTests
{
    private sealed record GlobalWrite : IIdempotentRequest, IGlobalRequest;

    private sealed record AccountWrite : IIdempotentRequest, IAccountRequest;

    private static IdempotencyPartitionFactory Factory(Action<FakeCurrentTenantContext> setup)
    {
        var tenant = new FakeCurrentTenantContext();
        setup(tenant);
        return new IdempotencyPartitionFactory(tenant);
    }

    [Fact]
    public void AGlobalRequest_IsPartitionedByThePersonAlone_WhateverAccountHintIsSet()
    {
        var user = Guid.NewGuid();
        var other = Guid.NewGuid();

        Factory(t => t.SetUser(user)).BuildPartition(new GlobalWrite()).Should().Be($"user:{user:N}");
        Factory(t => { t.SetUser(user); t.SetAccountHint(Guid.NewGuid()); }).BuildPartition(new GlobalWrite())
            .Should().Be($"user:{user:N}", "the Account hint of the header never splits one person's key");
        Factory(t => t.SetUser(other)).BuildPartition(new GlobalWrite()).Should().NotBe($"user:{user:N}");
    }

    [Fact]
    public void AGlobalRequestWithoutAPerson_FailsClosed()
    {
        var act = () => Factory(_ => { }).BuildPartition(new GlobalWrite());

        act.Should().Throw<SecurityMisconfigurationException>();
    }

    [Fact]
    public void AnAccountRequest_KeepsItsAccountPartition()
    {
        var account = Guid.NewGuid();

        Factory(t => t.SetAccount(account, Guid.NewGuid())).BuildPartition(new AccountWrite())
            .Should().Be($"account:{account:N}");
    }
}
