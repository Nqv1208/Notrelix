using Notrelix.Application.Features.Identity.Auth.Throttling;
using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Logging.Abstractions;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.Identity.Auth.Commands.ChangePassword;
using Notrelix.Application.Features.Identity.Auth.Commands.Login;
using Notrelix.Application.Features.Identity.Mfa;
using Notrelix.Application.Features.Identity.Mfa.Abstractions;
using Notrelix.Application.Features.Identity.Mfa.Commands.CompleteMfaChallenge;
using Notrelix.Application.Features.Identity.Mfa.Commands.DisableMfa;
using Notrelix.Application.Features.Identity.Mfa.Commands.RegenerateRecoveryCodes;
using Notrelix.Application.Features.Identity.Mfa.Commands.StartMfaEnrollment;
using Notrelix.Application.Features.Identity.Mfa.Commands.VerifyMfaEnrollment;
using Notrelix.Application.Features.Identity.Mfa.DTOs;
using Notrelix.Application.Features.Identity.Mfa.Services;
using Notrelix.Application.Features.Identity.Security.Abstractions;
using Notrelix.Application.Features.Identity.Security.DTOs;
using Notrelix.Application.Features.Identity.Security.Services;
using Notrelix.Domain.Identity.Mfa;
using Notrelix.Domain.Identity.Security;
using Notrelix.Domain.SharedKernel;
using Notrelix.Domain.Identity.Sessions;
using Notrelix.Domain.Identity.Users;
using Notrelix.Infrastructure.Caching;
using Notrelix.Infrastructure.Data;
using Notrelix.Infrastructure.Identity.Mfa;
using Notrelix.Infrastructure.Identity.Security;
using Notrelix.Integration.Tests.Containers;
using StackExchange.Redis;

namespace Notrelix.Integration.Tests.Auth;

/// <summary>
/// MFA lifecycle certification (Phase 10): enrollment, TOTP challenge
/// completion, recovery-code single use, regeneration, and disablement
/// against the real PostgreSQL + Redis production graph.
/// </summary>
[Collection("Cache")]
[Trait("Category", "Integration")]
public sealed class MfaFlowTests : IAsyncLifetime
{
    private const string Email = "mfa@example.com";

    private readonly CacheTestContainer _fixture;
    private MfaTestServices _services = null!;
    private User _user = null!;

    public MfaFlowTests(CacheTestContainer fixture)
    {
        _fixture = fixture;
    }

    public Task InitializeAsync()
    {
        _services = new MfaTestServices(_fixture);
        return SeedUserAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task SeedUserAsync()
    {
        await _fixture.ResetAsync();
        await using var context = _fixture.CreatePostgresOwnerContext();
        _user = User.Create(Email, "MFA User", "hashed", DateTimeOffset.UtcNow, hasPasswordCredential: true);
        context.Users.Add(_user);
        await context.SaveChangesAsync();
    }

    [Fact]
    public async Task Enrollment_TotpChallenge_Login_CompletesFullFlow()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        enrollment.Succeeded.Should().BeTrue();

        var code = ComputeTotpCode(enrollment.Data!.Secret, DateTimeOffset.UtcNow);
        var verification = await _services.SendVerifyEnrollment(_user.Id, enrollment.Data.MfaMethodId, code);
        verification.Succeeded.Should().BeTrue();
        verification.Data!.RecoveryCodes.Should().HaveCount(MfaPolicy.RecoveryCodeCount);

        var login = await _services.SendLogin(Email);
        login.Succeeded.Should().BeTrue();
        login.Data!.MfaRequired.Should().BeTrue();
        login.Data.AccessToken.Should().BeNull();

        var challenge = await _services.SendCompleteChallenge(
            login.Data.MfaChallengeToken!, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        challenge.Succeeded.Should().BeTrue();
        challenge.Data!.AccessToken.Should().NotBeNullOrWhiteSpace();
        challenge.Data.MfaRequired.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Sessions.Where(s => s.UserId == _user.Id && s.RevokedAt == null).Count().Should().Be(1);
        }
    }

    [Fact]
    public async Task ParallelActivations_OfOnePendingMethod_OneWins_AndOnlyOneRecoveryBatchExists()
    {
        await SeedSecuritySettingsAsync();
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        var code = ComputeTotpCode(enrollment.Data!.Secret, DateTimeOffset.UtcNow);

        // Two sessions, two valid proofs, the same code; both read 'pending' before either commits.
        var outcomes = await _services.SendVerifyEnrollmentsInParallel(
            _user.Id, (enrollment.Data.MfaMethodId, code), (enrollment.Data.MfaMethodId, code));

        AssertOneWinnerOneCleanLoser(outcomes);
        await AssertOneActiveFactorAndOneBatchAsync();
    }

    [Fact]
    public async Task ParallelActivations_OfTwoPendingMethods_OneWins_AndTheDatabaseKeepsOneActiveFactor()
    {
        await SeedSecuritySettingsAsync();
        // Two Starts in flight at once leave two pending methods (a sequential Start disables the older one).
        var first = await _services.SendStartEnrollment(_user.Id);
        var code = ComputeTotpCode(first.Data!.Secret, DateTimeOffset.UtcNow);
        Guid secondId;
        await using (var seed = _fixture.CreatePostgresOwnerContext())
        {
            var pending = seed.UserMfaMethods.Single(m => m.Id == first.Data.MfaMethodId);
            var second = UserMfaMethod.Create(_user.Id, MfaMethodType.AuthenticatorApp, DateTimeOffset.UtcNow, pending.SecretRef);
            seed.UserMfaMethods.Add(second);
            await seed.SaveChangesAsync();
            secondId = second.Id;
        }

        var outcomes = await _services.SendVerifyEnrollmentsInParallel(
            _user.Id, (first.Data.MfaMethodId, code), (secondId, code));

        AssertOneWinnerOneCleanLoser(outcomes);
        await AssertOneActiveFactorAndOneBatchAsync();
    }

    [Fact]
    public async Task TheDatabase_RefusesASecondActiveFactorOfTheSameKind_ForOnePerson()
    {
        Guid otherUserId;
        await using (var seed = _fixture.CreatePostgresOwnerContext())
        {
            var other = User.Create("other-mfa@example.com", "Other", "hashed", DateTimeOffset.UtcNow, hasPasswordCredential: true);
            seed.Users.Add(other);
            await seed.SaveChangesAsync();
            otherUserId = other.Id;
        }

        UserMfaMethod ActiveFor(Guid userId)
        {
            var method = UserMfaMethod.Create(userId, MfaMethodType.AuthenticatorApp, DateTimeOffset.UtcNow, SecretRef.Create("protected"));
            method.Verify(DateTimeOffset.UtcNow);
            return method;
        }

        await using (var first = _fixture.CreatePostgresOwnerContext())
        {
            first.UserMfaMethods.AddRange(ActiveFor(_user.Id), ActiveFor(otherUserId));
            await first.SaveChangesAsync();
        }

        await using var second = _fixture.CreatePostgresOwnerContext();
        second.UserMfaMethods.Add(ActiveFor(_user.Id));
        var refused = await FluentActions.Awaiting(() => second.SaveChangesAsync())
            .Should().ThrowAsync<Microsoft.EntityFrameworkCore.DbUpdateException>();
        refused.Which.InnerException!.Message.Should().Contain("ux_user_mfa_methods_active_per_type");
    }

    // A settings row that already exists (a person who turned the factor off before) must not be what serialises the race.
    private async Task SeedSecuritySettingsAsync()
    {
        await using var seed = _fixture.CreatePostgresOwnerContext();
        seed.UserSecuritySettings.Add(UserSecuritySettings.Create(_user.Id, DateTimeOffset.UtcNow));
        await seed.SaveChangesAsync();
    }

    // The loser fails at commit with a database conflict: the data session answers it as 412 (stale version)
    // or ExceptionMappingBehavior as 409 (unique index), never a 500; its whole transaction is rolled back.
    private static void AssertOneWinnerOneCleanLoser(
        (Result<MfaEnrollmentActivationResult>? Result, Exception? Error)[] outcomes)
    {
        outcomes.Count(o => o.Error is null && o.Result!.Succeeded).Should().Be(1);
        outcomes.Single(o => o.Error is not null).Error.Should().BeAssignableTo<Microsoft.EntityFrameworkCore.DbUpdateException>();
    }

    private async Task AssertOneActiveFactorAndOneBatchAsync()
    {
        await using var context = _fixture.CreatePostgresOwnerContext();
        context.UserMfaMethods.Count(m => m.UserId == _user.Id && m.Status == MfaMethodStatus.Active).Should().Be(1);
        context.MfaRecoveryBatches.Count(b => b.UserId == _user.Id).Should().Be(1);
    }

    [Fact]
    public async Task ProviderStepUpProofs_AreBoundToUserSessionAndPurpose_AndSpendOnce()
    {
        var sessionId = Guid.CreateVersion7();
        const StepUpPurpose purpose = StepUpPurpose.EnrollMfa;

        // One re-authentication buys two different proofs for enrolment (the start and the activation).
        var start = await _services.GrantProviderProof(_user.Id, sessionId, purpose);
        var activation = await _services.GrantProviderProof(_user.Id, sessionId, purpose);
        start.Should().NotBe(activation);

        // Another session, another purpose or another person spends nothing.
        var otherSession = await _services.GrantProviderProof(_user.Id, sessionId, purpose);
        (await _services.SpendProof(otherSession, _user.Id, Guid.CreateVersion7(), purpose)).Succeeded.Should().BeFalse();
        var otherPurpose = await _services.GrantProviderProof(_user.Id, sessionId, StepUpPurpose.RevokeOtherSessions);
        (await _services.SpendProof(otherPurpose, _user.Id, sessionId, purpose)).Succeeded.Should().BeFalse();
        var otherPerson = await _services.GrantProviderProof(_user.Id, sessionId, purpose);
        (await _services.SpendProof(otherPerson, Guid.CreateVersion7(), sessionId, purpose)).Succeeded.Should().BeFalse();

        // The right caller spends each once, and a replay is refused.
        (await _services.SpendProof(start, _user.Id, sessionId, purpose)).Succeeded.Should().BeTrue();
        (await _services.SpendProof(start, _user.Id, sessionId, purpose)).Succeeded.Should().BeFalse();
        (await _services.SpendProof(activation, _user.Id, sessionId, purpose)).Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task ProviderStepUpProof_IsSpentByExactlyOneOfManyParallelCallers()
    {
        var sessionId = Guid.CreateVersion7();
        var proof = await _services.GrantProviderProof(_user.Id, sessionId, StepUpPurpose.RevokeOtherSessions);

        var spent = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => _services.SpendProof(proof, _user.Id, sessionId, StepUpPurpose.RevokeOtherSessions)));

        spent.Count(r => r.Succeeded).Should().Be(1);
    }

    [Fact]
    public async Task StartEnrollment_WithoutStepUpProof_IsRefusedAndCreatesNothing()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id, withProof: false);

        enrollment.Succeeded.Should().BeFalse();
        enrollment.TypedErrors.Should().Contain(e => e.Code == "identity.security.step-up-required");
        await using var context = _fixture.CreatePostgresOwnerContext();
        context.UserMfaMethods.Count(m => m.UserId == _user.Id).Should().Be(0);
    }

    [Fact]
    public async Task ChallengeToken_IsSingleUse()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        var verification = await _services.SendVerifyEnrollment(
            _user.Id, enrollment.Data!.MfaMethodId, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        verification.Succeeded.Should().BeTrue();

        var login = await _services.SendLogin(Email);
        var token = login.Data!.MfaChallengeToken!;

        var first = await _services.SendCompleteChallenge(token, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        first.Succeeded.Should().BeTrue();

        var replay = await _services.SendCompleteChallenge(token, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        replay.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task RecoveryCode_CompletesChallenge_AndIsSingleUse()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        var verification = await _services.SendVerifyEnrollment(
            _user.Id, enrollment.Data!.MfaMethodId, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        var recoveryCode = verification.Data!.RecoveryCodes.First();

        var login = await _services.SendLogin(Email);
        var first = await _services.SendCompleteChallenge(login.Data!.MfaChallengeToken!, recoveryCode);
        first.Succeeded.Should().BeTrue();

        var secondLogin = await _services.SendLogin(Email);
        var second = await _services.SendCompleteChallenge(secondLogin.Data!.MfaChallengeToken!, recoveryCode);
        second.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            var consumed = context.MfaRecoveryBatches
                .Include(b => b.Codes)
                .SelectMany(b => b.Codes)
                .Count(c => c.ConsumedAt != null);
            consumed.Should().Be(1);
        }
    }

    [Fact]
    public async Task RegenerateRecoveryCodes_InvalidatesOldBatch_AndNewCodesWork()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        var verification = await _services.SendVerifyEnrollment(
            _user.Id, enrollment.Data!.MfaMethodId, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        var oldCode = verification.Data!.RecoveryCodes.First();

        var sessionId = Guid.CreateVersion7();
        var stepUpProof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.RegenerateRecoveryCodes,
            ComputeTotpCode(enrollment.Data!.Secret, DateTimeOffset.UtcNow));
        stepUpProof.Succeeded.Should().BeTrue(
            $"step-up proof should be issued: {string.Join(", ", stepUpProof.Errors)}");

        var regenerated = await _services.SendRegenerateRecoveryCodes(_user.Id, sessionId, stepUpProof.Data!.ProofToken);
        regenerated.Succeeded.Should().BeTrue();
        regenerated.Data!.RecoveryCodes.Should().HaveCount(MfaPolicy.RecoveryCodeCount);
        regenerated.Data.RecoveryCodes.Should().NotContain(oldCode);

        var login = await _services.SendLogin(Email);
        var viaNewCode = await _services.SendCompleteChallenge(login.Data!.MfaChallengeToken!, regenerated.Data.RecoveryCodes.First());
        viaNewCode.Succeeded.Should().BeTrue();

        var secondLogin = await _services.SendLogin(Email);
        var viaOldCode = await _services.SendCompleteChallenge(secondLogin.Data!.MfaChallengeToken!, oldCode);
        viaOldCode.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task DisableMfa_RevokesSessionsAndRemovesChallengeRequirement()
    {
        var enrollment = await _services.SendStartEnrollment(_user.Id);
        var verification = await _services.SendVerifyEnrollment(
            _user.Id, enrollment.Data!.MfaMethodId, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        verification.Succeeded.Should().BeTrue();

        var sessionId = Guid.CreateVersion7();
        var stepUpProof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.DisableMfa,
            ComputeTotpCode(enrollment.Data!.Secret, DateTimeOffset.UtcNow));
        stepUpProof.Succeeded.Should().BeTrue(
            $"step-up proof should be issued: {string.Join(", ", stepUpProof.Errors)}");

        var disabled = await _services.SendDisableMfa(_user.Id, sessionId, stepUpProof.Data!.ProofToken);
        disabled.Succeeded.Should().BeTrue();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            var methods = context.UserMfaMethods.Where(m => m.UserId == _user.Id).ToList();
            methods.Should().OnlyContain(m => m.Status == MfaMethodStatus.Disabled);
            context.MfaRecoveryBatches.Where(b => b.UserId == _user.Id)
                .Should().OnlyContain(b => b.InvalidatedAt != null);
            var settings = context.UserSecuritySettings.SingleOrDefault(s => s.UserId == _user.Id);
            settings.Should().NotBeNull();
        }

        var login = await _services.SendLogin(Email);
        login.Succeeded.Should().BeTrue();
        login.Data!.MfaRequired.Should().BeFalse();
        login.Data.AccessToken.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task CompleteChallenge_WithUnknownToken_Fails()
    {
        var result = await _services.SendCompleteChallenge("unknown-token", "123456");

        result.Succeeded.Should().BeFalse();
    }

    // ---------------------------------------------------------------
    // P11-BLK-001 — raw challenge cannot authorize a sensitive mutation
    // ---------------------------------------------------------------

    [Fact]
    public async Task RawMfaChallenge_CannotAuthorize_DisableMfa()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var requirement = await _services.SendStepUpRequirement(_user.Id, sessionId, StepUpPurpose.DisableMfa);
        requirement.Succeeded.Should().BeTrue();

        var disabled = await _services.SendDisableMfa(_user.Id, sessionId, requirement.Data!.ChallengeToken!);
        disabled.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.UserMfaMethods.Where(m => m.UserId == _user.Id)
                .Should().OnlyContain(m => m.Status == MfaMethodStatus.Active);
            context.MfaRecoveryBatches.Where(b => b.UserId == _user.Id)
                .Should().OnlyContain(b => b.InvalidatedAt == null);
            context.Sessions.Where(s => s.UserId == _user.Id && s.RevokedAt != null)
                .Should().BeEmpty();
        }
    }

    [Fact]
    public async Task RawMfaChallenge_CannotAuthorize_RegenerateRecoveryCodes()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var requirement = await _services.SendStepUpRequirement(_user.Id, sessionId, StepUpPurpose.RegenerateRecoveryCodes);
        requirement.Succeeded.Should().BeTrue();

        var regenerated = await _services.SendRegenerateRecoveryCodes(_user.Id, sessionId, requirement.Data!.ChallengeToken!);
        regenerated.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.MfaRecoveryBatches.Where(b => b.UserId == _user.Id)
                .Should().OnlyContain(b => b.InvalidatedAt == null);
        }
    }

    [Fact]
    public async Task ProofForWrongPurpose_CannotAuthorize_DisableMfa()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.UnlinkOAuth,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue($"step-up proof should be issued: {string.Join(", ", proof.Errors)}");

        var disabled = await _services.SendDisableMfa(_user.Id, sessionId, proof.Data!.ProofToken);
        disabled.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.UserMfaMethods.Where(m => m.UserId == _user.Id)
                .Should().OnlyContain(m => m.Status == MfaMethodStatus.Active);
        }
    }

    [Fact]
    public async Task ProofForAnotherSession_CannotAuthorizeMutation()
    {
        await EnrollAsync();
        var sessionA = Guid.CreateVersion7();
        var sessionB = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionA, StepUpPurpose.DisableMfa,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var disabled = await _services.SendDisableMfa(_user.Id, sessionB, proof.Data!.ProofToken);
        disabled.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.UserMfaMethods.Where(m => m.UserId == _user.Id)
                .Should().OnlyContain(m => m.Status == MfaMethodStatus.Active);
        }
    }

    [Fact]
    public async Task ProofForAnotherUser_CannotAuthorizeMutation()
    {
        var other = User.Create("mfa-other@example.com", "MFA Other", "hashed", DateTimeOffset.UtcNow, hasPasswordCredential: true);
        await using (var seed = _fixture.CreatePostgresOwnerContext())
        {
            seed.Users.Add(other);
            await seed.SaveChangesAsync();
        }

        await EnrollAsync();
        var ownSecret = LastEnrollment.Secret;
        await EnrollAsync(other.Id);

        var sessionId = Guid.CreateVersion7();
        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.DisableMfa,
            ComputeTotpCode(ownSecret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var disabled = await _services.SendDisableMfa(other.Id, sessionId, proof.Data!.ProofToken);
        disabled.Succeeded.Should().BeFalse();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.UserMfaMethods.Where(m => m.UserId == other.Id)
                .Should().OnlyContain(m => m.Status == MfaMethodStatus.Active);
        }
    }

    [Fact]
    public async Task VerifiedProof_SucceedsOnce_AndReplayIsRejected()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.RegenerateRecoveryCodes,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var first = await _services.SendRegenerateRecoveryCodes(_user.Id, sessionId, proof.Data!.ProofToken);
        first.Succeeded.Should().BeTrue();
        first.Data!.RecoveryCodes.Should().HaveCount(MfaPolicy.RecoveryCodeCount);

        var replay = await _services.SendRegenerateRecoveryCodes(_user.Id, sessionId, proof.Data!.ProofToken);
        replay.Succeeded.Should().BeFalse();
    }

    // ---------------------------------------------------------------
    // P11-BLK-002 — atomic single-use consumption under concurrency
    // ---------------------------------------------------------------

    [Fact]
    public async Task AtomicConsume_UnderConcurrency_OnlyOneCallerWins()
    {
        var sessionId = Guid.CreateVersion7();
        var now = DateTimeOffset.UtcNow;

        var proofToken = Guid.NewGuid().ToString("N");
        var proofPayload = new StepUpProofPayload(_user.Id, sessionId, StepUpPurpose.DisableMfa, now, now.AddMinutes(5));
        await _services.ProofStore.StoreAsync(proofToken, proofPayload, TimeSpan.FromMinutes(5));

        var proofResults = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => _services.ProofStore.ConsumeAsync(proofToken)));
        proofResults.Count(r => r is not null).Should().Be(1);

        var challengeToken = Guid.NewGuid().ToString("N");
        var challengePayload = new MfaChallengePayload(
            Guid.CreateVersion7(), _user.Id, MfaChallengePurpose.PasswordLogin, now, now.AddMinutes(5));
        await _services.ChallengeStore.StoreAsync(challengeToken, challengePayload, TimeSpan.FromMinutes(5));

        var challengeResults = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(_ => _services.ChallengeStore.ConsumeAsync(challengeToken)));
        challengeResults.Count(r => r is not null).Should().Be(1);
    }

    // ---------------------------------------------------------------
    // P11-BLK-003 — login-vs-step-up challenge purpose isolation
    // ---------------------------------------------------------------

    [Fact]
    public async Task StepUpChallenge_CannotCompleteLogin()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var requirement = await _services.SendStepUpRequirement(_user.Id, sessionId, StepUpPurpose.DisableMfa);
        requirement.Succeeded.Should().BeTrue();

        var complete = await _services.SendCompleteChallenge(
            requirement.Data!.ChallengeToken!, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        complete.Succeeded.Should().BeFalse();
        complete.Data.Should().BeNull();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Sessions.Where(s => s.UserId == _user.Id && s.RevokedAt == null).Should().BeEmpty();
            context.Users.Single(u => u.Id == _user.Id).LastLoginAt.Should().BeNull();
        }
    }

    [Fact]
    public async Task LoginChallenge_CannotIssueStepUpProof()
    {
        await EnrollAsync();

        var login = await _services.SendLogin(Email);
        login.Succeeded.Should().BeTrue();
        login.Data!.MfaRequired.Should().BeTrue();

        var sessionId = Guid.CreateVersion7();
        var proof = await _services.SendCompleteStepUpMfa(
            _user.Id, sessionId, StepUpPurpose.DisableMfa,
            login.Data.MfaChallengeToken!, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));

        proof.Succeeded.Should().BeFalse();

        var mutation = await _services.SendDisableMfa(_user.Id, sessionId, "any-proof-token");
        mutation.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task ExactStepUpPurpose_IsEnforced()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var requirement = await _services.SendStepUpRequirement(_user.Id, sessionId, StepUpPurpose.UnlinkOAuth);
        requirement.Succeeded.Should().BeTrue();

        var proof = await _services.SendCompleteStepUpMfa(
            _user.Id, sessionId, StepUpPurpose.DisableMfa,
            requirement.Data!.ChallengeToken!, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));

        proof.Succeeded.Should().BeFalse();
    }

    // ---------------------------------------------------------------
    // P11-BLK-004 — bounded multi-attempt challenge + abuse control
    // ---------------------------------------------------------------

    [Fact]
    public async Task InvalidCodeAttempts_DoNotDestroyChallenge_BeforeLimit()
    {
        await EnrollAsync();

        var login = await _services.SendLogin(Email);
        login.Data!.MfaRequired.Should().BeTrue();
        var token = login.Data!.MfaChallengeToken!;

        for (var i = 0; i < 4; i++)
        {
            var attempt = await _services.SendCompleteChallenge(token, "000000");
            attempt.Succeeded.Should().BeFalse();
        }

        var valid = await _services.SendCompleteChallenge(
            token, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        valid.Succeeded.Should().BeTrue();

        var replay = await _services.SendCompleteChallenge(
            token, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        replay.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task AttemptLimitExhausted_InvalidatesChallenge()
    {
        await EnrollAsync();

        var login = await _services.SendLogin(Email);
        login.Data!.MfaRequired.Should().BeTrue();
        var token = login.Data!.MfaChallengeToken!;

        for (var i = 0; i < 5; i++)
        {
            var attempt = await _services.SendCompleteChallenge(token, "000000");
            attempt.Succeeded.Should().BeFalse();
        }

        var sixth = await _services.SendCompleteChallenge(
            token, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        sixth.Succeeded.Should().BeFalse();
    }

    [Fact]
    public async Task ConcurrentValidCodes_OnlyOneSessionIsIssued()
    {
        await EnrollAsync();

        var login = await _services.SendLogin(Email);
        login.Data!.MfaRequired.Should().BeTrue();
        var token = login.Data!.MfaChallengeToken!;
        var code = ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow);

        var results = await Task.WhenAll(
            _services.SendCompleteChallenge(token, code),
            _services.SendCompleteChallenge(token, code));

        results.Count(r => r.Succeeded).Should().Be(1);

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Sessions.Where(s => s.UserId == _user.Id && s.RevokedAt == null).Count().Should().Be(1);
        }
    }

    [Fact]
    public async Task AttemptBudget_IsCumulativePerChallenge_NotWallClockWindow()
    {
        var now = DateTimeOffset.UtcNow;
        var token = Guid.NewGuid().ToString("N");
        var payload = new MfaChallengePayload(
            Guid.CreateVersion7(), _user.Id, MfaChallengePurpose.PasswordLogin, now, now.Add(MfaPolicy.ChallengeTtl));
        await _services.ChallengeStore.StoreAsync(token, payload, MfaPolicy.ChallengeTtl);

        for (var i = 0; i < MfaPolicy.ChallengeMaxAttempts; i++)
        {
            var attempt = await _services.ChallengeStore.RecordAttemptAsync(
                token, MfaPolicy.ChallengeMaxAttempts, MfaPolicy.ChallengeTtl);
            attempt.Exceeded.Should().BeFalse();
            attempt.Attempts.Should().Be(i + 1);
        }

        var stillPeekable = await _services.ChallengeStore.PeekAsync(token);
        stillPeekable.Should().NotBeNull();

        var sixth = await _services.ChallengeStore.RecordAttemptAsync(
            token, MfaPolicy.ChallengeMaxAttempts, MfaPolicy.ChallengeTtl);
        sixth.Exceeded.Should().BeTrue();
        sixth.Attempts.Should().Be(MfaPolicy.ChallengeMaxAttempts + 1);

        var invalidated = await _services.ChallengeStore.PeekAsync(token);
        invalidated.Should().BeNull();
    }

    [Fact]
    public async Task AttemptBudget_IsIndependentPerChallenge()
    {
        var now = DateTimeOffset.UtcNow;
        var firstToken = Guid.NewGuid().ToString("N");
        var secondToken = Guid.NewGuid().ToString("N");

        var firstPayload = new MfaChallengePayload(
            Guid.CreateVersion7(), _user.Id, MfaChallengePurpose.PasswordLogin, now, now.Add(MfaPolicy.ChallengeTtl));
        var secondPayload = new MfaChallengePayload(
            Guid.CreateVersion7(), _user.Id, MfaChallengePurpose.PasswordLogin, now, now.Add(MfaPolicy.ChallengeTtl));
        await _services.ChallengeStore.StoreAsync(firstToken, firstPayload, MfaPolicy.ChallengeTtl);
        await _services.ChallengeStore.StoreAsync(secondToken, secondPayload, MfaPolicy.ChallengeTtl);

        for (var i = 0; i < MfaPolicy.ChallengeMaxAttempts; i++)
        {
            (await _services.ChallengeStore.RecordAttemptAsync(firstToken, MfaPolicy.ChallengeMaxAttempts, MfaPolicy.ChallengeTtl))
                .Exceeded.Should().BeFalse();
        }

        var secondFirstAttempt = await _services.ChallengeStore.RecordAttemptAsync(
            secondToken, MfaPolicy.ChallengeMaxAttempts, MfaPolicy.ChallengeTtl);
        secondFirstAttempt.Attempts.Should().Be(1);
        secondFirstAttempt.Exceeded.Should().BeFalse();

        (await _services.ChallengeStore.PeekAsync(secondToken)).Should().NotBeNull();
    }

    // ---------------------------------------------------------------
    // IA-SEC-002-CRED — ChangePassword step-up matrix (directive 9.5)
    // ---------------------------------------------------------------

    private async Task SeedActiveSessionAsync()
    {
        await using var context = _fixture.CreatePostgresOwnerContext();
        var session = UserSession.Create(
            _user.Id, RefreshTokenHash.Create($"refresh-{Guid.NewGuid()}"),
            DateTimeOffset.UtcNow.AddDays(30), DateTimeOffset.UtcNow);
        context.Sessions.Add(session);
        await context.SaveChangesAsync();
    }

    private async Task AssertPasswordUnchangedAsync()
    {
        await using var context = _fixture.CreatePostgresOwnerContext();
        context.Users.Single(u => u.Id == _user.Id).PasswordHash.Should().Be("hashed");
    }

    [Fact]
    public async Task ChangePassword_NoMfa_CorrectPassword_Succeeds()
    {
        var result = await _services.SendChangePassword(_user.Id, null, "Password1!", null);
        result.Succeeded.Should().BeTrue();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Users.Single(u => u.Id == _user.Id).PasswordHash.Should().Be("new-hashed-password");
        }
    }

    [Fact]
    public async Task ChangePassword_NoMfa_WrongPassword_Rejects()
    {
        var result = await _services.SendChangePassword(_user.Id, null, "wrong-password", null);
        result.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();
    }

    [Fact]
    public async Task ChangePassword_Mfa_CorrectPassword_NoProof_Rejects()
    {
        await EnrollAsync();
        var result = await _services.SendChangePassword(_user.Id, Guid.CreateVersion7(), "Password1!", null);
        result.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();
    }

    [Fact]
    public async Task ChangePassword_Mfa_CorrectPassword_RawChallengeToken_Rejects()
    {
        await EnrollAsync();

        var login = await _services.SendLogin(Email);
        login.Data!.MfaRequired.Should().BeTrue();
        var rawChallenge = login.Data!.MfaChallengeToken!;

        var changed = await _services.SendChangePassword(_user.Id, Guid.CreateVersion7(), "Password1!", rawChallenge);
        changed.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();

        var completed = await _services.SendCompleteChallenge(
            rawChallenge, ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        completed.Succeeded.Should().BeTrue();
    }

    [Fact]
    public async Task ChangePassword_Mfa_CorrectPassword_WrongPurposeProof_Rejects()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.DisableMfa,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var changed = await _services.SendChangePassword(_user.Id, sessionId, "Password1!", proof.Data!.ProofToken);
        changed.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();
    }

    [Fact]
    public async Task ChangePassword_Mfa_CorrectPassword_ProofFromAnotherSession_Rejects()
    {
        await EnrollAsync();
        var sessionA = Guid.CreateVersion7();
        var sessionB = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionA, StepUpPurpose.ChangePassword,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var changed = await _services.SendChangePassword(_user.Id, sessionB, "Password1!", proof.Data!.ProofToken);
        changed.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();
    }

    [Fact]
    public async Task ChangePassword_Mfa_CorrectPassword_ValidProof_SucceedsAndRevokesSessions()
    {
        await EnrollAsync();
        await SeedActiveSessionAsync();
        var sessionId = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.ChangePassword,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var changed = await _services.SendChangePassword(_user.Id, sessionId, "Password1!", proof.Data!.ProofToken);
        changed.Succeeded.Should().BeTrue();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Users.Single(u => u.Id == _user.Id).PasswordHash.Should().Be("new-hashed-password");
            context.Sessions.Where(s => s.UserId == _user.Id)
                .Should().OnlyContain(s => s.Status == SessionStatus.Revoked);
        }
    }

    [Fact]
    public async Task ChangePassword_Mfa_WrongPassword_ValidProof_RejectsAndProofNotBurned()
    {
        await EnrollAsync();
        var sessionId = Guid.CreateVersion7();

        var proof = await _services.SendStepUpMfaProof(
            _user.Id, sessionId, StepUpPurpose.ChangePassword,
            ComputeTotpCode(LastEnrollment.Secret, DateTimeOffset.UtcNow));
        proof.Succeeded.Should().BeTrue();

        var first = await _services.SendChangePassword(_user.Id, sessionId, "wrong-password", proof.Data!.ProofToken);
        first.Succeeded.Should().BeFalse();
        await AssertPasswordUnchangedAsync();

        var second = await _services.SendChangePassword(_user.Id, sessionId, "Password1!", proof.Data!.ProofToken);
        second.Succeeded.Should().BeTrue();

        await using (var context = _fixture.CreatePostgresOwnerContext())
        {
            context.Users.Single(u => u.Id == _user.Id).PasswordHash.Should().Be("new-hashed-password");
        }
    }

    private MfaEnrollmentStartResult LastEnrollment { get; set; } = null!;

    private async Task EnrollAsync(Guid? userId = null)
    {
        var target = userId ?? _user.Id;
        var enrollment = await _services.SendStartEnrollment(target);
        enrollment.Succeeded.Should().BeTrue();

        var verification = await _services.SendVerifyEnrollment(
            target, enrollment.Data!.MfaMethodId, ComputeTotpCode(enrollment.Data.Secret, DateTimeOffset.UtcNow));
        verification.Succeeded.Should().BeTrue();

        LastEnrollment = enrollment.Data;
    }

    private static string ComputeTotpCode(string base32Secret, DateTimeOffset now)
    {
        var secret = Base32Decode(base32Secret);
        var counter = now.ToUnixTimeSeconds() / MfaPolicy.TotpTimeStepSeconds;

        var counterBytes = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counterBytes[i] = (byte)(counter & 0xFF);
            counter >>= 8;
        }

        using var hmac = new HMACSHA1(secret);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | ((hash[offset + 1] & 0xFF) << 16)
                     | ((hash[offset + 2] & 0xFF) << 8)
                     | (hash[offset + 3] & 0xFF);

        return (binary % 1_000_000).ToString("D6", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var clean = input.TrimEnd('=').ToUpperInvariant();
        var bits = new List<bool>(clean.Length * 5);
        foreach (var c in clean)
        {
            var value = alphabet.IndexOf(c);
            if (value < 0)
            {
                throw new FormatException($"Invalid base32 character: {c}");
            }

            for (var i = 4; i >= 0; i--)
            {
                bits.Add(((value >> i) & 1) == 1);
            }
        }

        var bytes = new List<byte>();
        for (var i = 0; i + 7 < bits.Count; i += 8)
        {
            byte value = 0;
            for (var j = 0; j < 8; j++)
            {
                value = (byte)((value << 1) | (bits[i + j] ? 1 : 0));
            }

            bytes.Add(value);
        }

        return bytes.ToArray();
    }

    /// <summary>
    /// Wires the real production MFA services (Data Protection, Redis-backed
    /// challenge store, session issuer) against the shared containers.
    /// </summary>
    private sealed class MfaTestServices
    {
        private readonly CacheTestContainer _fixture;
        private readonly IDataProtector _protector;
        private readonly MfaTotpService _totp;
        private readonly MfaRecoveryCodeGenerator _recoveryGenerator;
        private readonly IMfaChallengeStore _challengeStore;
        private readonly IStepUpProofStore _proofStore;
        private readonly IDistributedCache _distributedCache;
        private readonly IConnectionMultiplexer _multiplexer;
        private readonly Mock<IDateTimeProvider> _time;
        private readonly Mock<IJwtBlacklistService> _jwtBlacklist;
        private readonly Mock<IJwtService> _jwt;

        public MfaTestServices(CacheTestContainer fixture)
        {
            _fixture = fixture;
            var provider = DataProtectionProvider.Create(
                new DirectoryInfo(Path.Combine(Path.GetTempPath(), $"notrelix-mfa-it-{Guid.NewGuid():N}")));
            _protector = provider.CreateProtector("Notrelix.Mfa.Totp.Secret.v1");

            _totp = new MfaTotpService(provider);

            var redisConfig = ConfigurationOptions.Parse(_fixture.RedisConnectionString);
            redisConfig.AbortOnConnectFail = false;
            var multiplexer = ConnectionMultiplexer.Connect(redisConfig);
            var distributedCache = new RedisCache(new RedisCacheOptions
            {
                Configuration = _fixture.RedisConnectionString,
                InstanceName = "Notrelix_",
            });
            _distributedCache = distributedCache;
            _multiplexer = multiplexer;
            _challengeStore = new MfaChallengeStore(new RedisCacheService(distributedCache, multiplexer));
            _proofStore = new StepUpProofStore(new RedisCacheService(distributedCache, multiplexer));

            _recoveryGenerator = new MfaRecoveryCodeGenerator();

            _time = new Mock<IDateTimeProvider>();
            _time.Setup(x => x.UtcNow).Returns(() => DateTimeOffset.UtcNow);

            _jwtBlacklist = new Mock<IJwtBlacklistService>();
            _jwt = new Mock<IJwtService>();
            _jwt.Setup(x => x.GenerateAccessToken(It.IsAny<User>(), It.IsAny<Guid?>())).Returns("access-token");
            _jwt.Setup(x => x.GenerateRefreshToken()).Returns("refresh-token");
        }

        public IMfaChallengeStore ChallengeStore => _challengeStore;

        public IStepUpProofStore ProofStore => _proofStore;

        private Mock<ICurrentRequestContext> Actor(Guid userId, Guid? sessionId = null)
        {
            var ctx = new Mock<ICurrentRequestContext>();
            ctx.Setup(x => x.UserId).Returns(userId);
            if (sessionId is not null)
                ctx.Setup(x => x.SessionId).Returns(sessionId);
            return ctx;
        }

        private IMfaCodeVerifier CodeVerifier(ApplicationDbContext context) =>
            new MfaCodeVerifier(context, _totp, _recoveryGenerator, new MfaCodeUseGuard(new RedisCacheService(_distributedCache, _multiplexer)));

        private ISecurityStepUpService StepUp(ApplicationDbContext context, bool passwordMatches = false)
        {
            var hasher = new Mock<IPasswordHasher>();
            hasher.Setup(x => x.VerifyPassword(It.IsAny<string>(), It.IsAny<string>())).Returns(passwordMatches);
            return new SecurityStepUpService(
                context, _challengeStore, _proofStore, CodeVerifier(context),
                hasher.Object, _time.Object, Mock.Of<ILoginThrottle>());
        }

        /// <summary>A single-use EnrollMfa proof for a person who has no factor yet: their password, once.</summary>
        private async Task<string> EnrollProofAsync(ApplicationDbContext context, Guid userId, Guid sessionId)
        {
            var proof = await StepUp(context, passwordMatches: true).CompletePasswordAsync(
                userId, sessionId, StepUpPurpose.EnrollMfa, "Password1!", null, CancellationToken.None);
            proof.Succeeded.Should().BeTrue($"enrol proof should be issued: {string.Join(", ", proof.Errors)}");
            return proof.Data!.ProofToken;
        }

        private IAuthSessionIssuer SessionIssuer(ApplicationDbContext context) =>
            new AuthSessionIssuer(_jwt.Object, context, _time.Object, new Mock<IClientMetadata>().Object, Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), Mock.Of<Notrelix.Application.Features.Accounts.Public.Domains.IAccountDomainAutoJoin>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<AuthSessionIssuer>.Instance);

        public async Task<Result<MfaEnrollmentStartResult>> SendStartEnrollment(Guid userId, bool withProof = true)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var sessionId = Guid.CreateVersion7();
            var handler = new StartMfaEnrollmentCommandHandler(
                context, Actor(userId, sessionId).Object, _totp, StepUp(context), _time.Object, NullLogger<StartMfaEnrollmentCommandHandler>.Instance);
            var proof = withProof ? await EnrollProofAsync(context, userId, sessionId) : string.Empty;
            var result = await handler.Handle(new StartMfaEnrollmentCommand { StepUpToken = proof }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        public async Task<Result<MfaEnrollmentActivationResult>> SendVerifyEnrollment(Guid userId, Guid methodId, string code)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var sessionId = Guid.CreateVersion7();
            var handler = new VerifyMfaEnrollmentCommandHandler(
                context, Actor(userId, sessionId).Object, _totp, _recoveryGenerator, StepUp(context), _jwtBlacklist.Object, _time.Object,
                Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(),
                Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityNotice>(),
                NullLogger<VerifyMfaEnrollmentCommandHandler>.Instance);
            var proof = await EnrollProofAsync(context, userId, sessionId);
            var result = await handler.Handle(new VerifyMfaEnrollmentCommand { MfaMethodId = methodId, Code = code, StepUpToken = proof }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        /// <summary>
        /// Every attempt runs its own handler, session and proof, and all of them have read the method before any commits.
        /// </summary>
        public async Task<(Result<MfaEnrollmentActivationResult>? Result, Exception? Error)[]> SendVerifyEnrollmentsInParallel(
            Guid userId, params (Guid MethodId, string Code)[] attempts)
        {
            var allRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var arrived = 0;

            async Task<(Result<MfaEnrollmentActivationResult>?, Exception?)> One((Guid MethodId, string Code) attempt)
            {
                await using var context = _fixture.CreatePostgresOwnerContext();
                var sessionId = Guid.CreateVersion7();
                var handler = new VerifyMfaEnrollmentCommandHandler(
                    context, Actor(userId, sessionId).Object, _totp, _recoveryGenerator, StepUp(context), _jwtBlacklist.Object, _time.Object,
                    Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(),
                    Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityNotice>(),
                    NullLogger<VerifyMfaEnrollmentCommandHandler>.Instance);
                var proof = await EnrollProofAsync(context, userId, sessionId);
                var result = await handler.Handle(
                    new VerifyMfaEnrollmentCommand { MfaMethodId = attempt.MethodId, Code = attempt.Code, StepUpToken = proof }, CancellationToken.None);
                if (Interlocked.Increment(ref arrived) == attempts.Length) allRead.SetResult();
                await allRead.Task;
                try
                {
                    await context.SaveChangesAsync();
                    return (result, null);
                }
                catch (Exception ex)
                {
                    return (null, ex);
                }
            }

            return await Task.WhenAll(attempts.Select(a => Task.Run(() => One(a))));
        }

        public async Task<string> GrantProviderProof(Guid userId, Guid sessionId, StepUpPurpose purpose)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var proof = await StepUp(context).GrantOAuthProofAsync(userId, sessionId, purpose, null, CancellationToken.None);
            proof.Succeeded.Should().BeTrue();
            return proof.Data!.ProofToken;
        }

        public async Task<Result> SpendProof(string proofToken, Guid userId, Guid sessionId, StepUpPurpose purpose)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            return await StepUp(context).ConsumeAsync(proofToken, userId, sessionId, purpose, CancellationToken.None);
        }

        public async Task<Result<MfaEnrollmentVerifyResult>> SendRegenerateRecoveryCodes(Guid userId, Guid sessionId, string stepUpToken)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var handler = new RegenerateRecoveryCodesCommandHandler(
                context, Actor(userId, sessionId).Object, _recoveryGenerator, StepUp(context), _time.Object,
                NullLogger<RegenerateRecoveryCodesCommandHandler>.Instance, Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>());
            var result = await handler.Handle(new RegenerateRecoveryCodesCommand { StepUpToken = stepUpToken }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        public async Task<Result> SendDisableMfa(Guid userId, Guid sessionId, string stepUpToken)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var handler = new DisableMfaCommandHandler(
                context, Actor(userId, sessionId).Object, new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context), _jwtBlacklist.Object, StepUp(context), _time.Object, Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityNotice>(),
                NullLogger<DisableMfaCommandHandler>.Instance);
            var result = await handler.Handle(new DisableMfaCommand { StepUpToken = stepUpToken }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        public async Task<Result<StepUpProofResult>> SendStepUpMfaProof(Guid userId, Guid sessionId, StepUpPurpose purpose, string code)
        {
            var requirement = await SendStepUpRequirement(userId, sessionId, purpose);
            if (!requirement.Succeeded || requirement.Data?.ChallengeToken is not { } challengeToken)
            {
                return Result<StepUpProofResult>.Failure("Step-up requirement could not be satisfied.");
            }
            return await SendCompleteStepUpMfa(userId, sessionId, purpose, challengeToken, code);
        }

        public async Task<Result<StepUpRequirementResult>> SendStepUpRequirement(Guid userId, Guid sessionId, StepUpPurpose purpose)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            return await StepUp(context).GetRequirementAsync(userId, sessionId, purpose, CancellationToken.None);
        }

        public async Task<Result<StepUpProofResult>> SendCompleteStepUpMfa(
            Guid userId, Guid sessionId, StepUpPurpose purpose, string challengeToken, string code)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            return await StepUp(context).CompleteMfaAsync(
                userId, sessionId, purpose, challengeToken, code, null, CancellationToken.None);
        }

        public async Task<Result<AuthResult>> SendLogin(string email)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var passwordHasher = new Mock<IPasswordHasher>();
            passwordHasher.Setup(x => x.VerifyPassword(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
            var handler = new LoginCommandHandler(
                context, passwordHasher.Object, SessionIssuer(context), _challengeStore, new Notrelix.Application.Features.Accounts.Security.AccountSecurityPolicyFactsProvider(context), Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), _time.Object,
                NullLogger<LoginCommandHandler>.Instance, new Notrelix.Testing.Application.Fakes.FakeAccountSsoFacts());
            var result = await handler.Handle(new LoginCommand { Email = email, Password = "Password1!" }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        public async Task<Result> SendChangePassword(Guid userId, Guid? sessionId, string currentPassword, string? stepUpToken)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var passwordHasher = new Mock<IPasswordHasher>();
            passwordHasher.Setup(x => x.VerifyPassword("Password1!", It.IsAny<string>())).Returns(true);
            passwordHasher.Setup(x => x.HashPassword(It.IsAny<string>())).Returns("new-hashed-password");
            var handler = new ChangePasswordCommandHandler(
                context, Actor(userId, sessionId).Object, passwordHasher.Object, _jwtBlacklist.Object,
                _time.Object,
                StepUp(context), Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityNotice>());
            var result = await handler.Handle(new ChangePasswordCommand
            {
                CurrentPassword = currentPassword,
                NewPassword = "NewPassword123!",
                StepUpToken = stepUpToken
            }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }

        public async Task<Result<AuthResult>> SendCompleteChallenge(string token, string code)
        {
            await using var context = _fixture.CreatePostgresOwnerContext();
            var handler = new CompleteMfaChallengeCommandHandler(
                context, _challengeStore, CodeVerifier(context),
                Mock.Of<ILoginThrottle>(), Mock.Of<Notrelix.Application.Features.Identity.Security.Abstractions.ISecurityActivityRecorder>(), SessionIssuer(context), _time.Object,
                NullLogger<CompleteMfaChallengeCommandHandler>.Instance);
            var result = await handler.Handle(new CompleteMfaChallengeCommand { ChallengeToken = token, Code = code }, CancellationToken.None);
            await context.SaveChangesAsync();
            return result;
        }
    }
}