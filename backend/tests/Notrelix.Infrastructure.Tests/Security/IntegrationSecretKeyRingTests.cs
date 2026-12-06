using Microsoft.AspNetCore.DataProtection;
using Notrelix.Infrastructure.Options;
using Dpo = Notrelix.Infrastructure.Options.DataProtectionOptions;
using Notrelix.Infrastructure.Security.Encryption;

namespace Notrelix.Infrastructure.Tests.Security;

/// <summary>
/// Restart safety of the stored credentials: the secret blobs are encrypted with the Data Protection key ring, so a
/// restart that loses the ring loses every webhook secret and OAuth token. Production must therefore persist the
/// ring, and a ring persisted to the same place must open what an earlier process sealed.
/// </summary>
public sealed class IntegrationSecretKeyRingTests : IDisposable
{
    private const string Secret = "whsec_restart-proof-4711";
    private readonly string _keys = Path.Combine(Path.GetTempPath(), "notrelix-ring-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_keys)) Directory.Delete(_keys, recursive: true);
    }

    private SecretEncryptor Persisted(string application = "Notrelix") =>
        new(DataProtectionProvider.Create(new DirectoryInfo(_keys), o => o.SetApplicationName(application)));

    [Fact]
    public void ASecretSealedBeforeARestart_IsOpenedAfterIt_WhenTheRingIsPersisted()
    {
        var sealedBefore = Persisted().Encrypt(Secret);

        var afterRestart = Persisted();

        afterRestart.Decrypt(sealedBefore).Should().Be(Secret);
    }

    [Fact]
    public void ASecretSealedByAnEphemeralRing_IsLostAfterARestart()
    {
        // The failure the persisted ring prevents: a new process with a fresh in-memory ring cannot open the old blob.
        var sealedBefore = new SecretEncryptor(new EphemeralDataProtectionProvider()).Encrypt(Secret);

        var act = () => new SecretEncryptor(new EphemeralDataProtectionProvider()).Decrypt(sealedBefore);

        act.Should().Throw<System.Security.Cryptography.CryptographicException>();
    }

    [Fact]
    public void TheSealedBlob_IsNotThePlaintext()
    {
        var sealedSecret = Persisted().Encrypt(Secret);

        sealedSecret.Should().NotContain(Secret).And.NotContain("whsec_");
        Convert.FromBase64String(sealedSecret).Should().NotBeEquivalentTo(System.Text.Encoding.UTF8.GetBytes(Secret));
    }

    [Fact]
    public void ACredentialBlob_CannotBeOpenedWithAnotherPurpose()
    {
        var encryptor = Persisted();
        var sealedSecret = encryptor.Encrypt(Secret);

        var act = () => encryptor.Unprotect(sealedSecret, CalendarPayloadPurpose);

        act.Should().Throw<System.Security.Cryptography.CryptographicException>("a blob sealed for credentials is not a calendar payload");
    }

    private const string CalendarPayloadPurpose = "Notrelix.Integrations.CalendarWebhooks.v1";

    [Fact]
    public void ProductionWithoutAPersistedRing_IsRefusedAtStartup()
    {
        var result = new DataProtectionOptionsValidator("Production").Validate(null, new Dpo { PersistKeys = false });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("PersistKeys must be true in production");
    }

    [Fact]
    public void ProductionWithARelativeKeyPath_IsRefusedAtStartup()
    {
        var result = new DataProtectionOptionsValidator("Production")
            .Validate(null, new Dpo { PersistKeys = true, KeysPath = "App_Data/keys" });

        result.Failed.Should().BeTrue();
        result.FailureMessage.Should().Contain("absolute path");
    }

    [Fact]
    public void ProductionWithAPersistedAbsoluteRing_IsAccepted_AndDevelopmentMayRunWithoutOne()
    {
        new DataProtectionOptionsValidator("Production")
            .Validate(null, new Dpo { PersistKeys = true, KeysPath = "/var/lib/notrelix/keys" })
            .Succeeded.Should().BeTrue();
        new DataProtectionOptionsValidator("Development")
            .Validate(null, new Dpo { PersistKeys = false })
            .Succeeded.Should().BeTrue();
    }
}
