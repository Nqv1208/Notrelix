using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Notrelix.API;
using Notrelix.Application.Common.Email;
using Notrelix.Infrastructure.Data.Notifications;
using Notrelix.Integration.Tests.Containers;
using Notrelix.Integration.Tests.Rls;
using Notrelix.Testing.Application.Fakes;
using Npgsql;

namespace Notrelix.Integration.Tests.Messaging;

/// <summary>
/// UC-PLT-G05: the email dispatcher's claim, send and settle loop, on a real database as the worker login. The row-level
/// rules are unit-tested in <c>EmailOutboxMessageTests</c>; these run the hosted dispatcher itself: a queued mail is sent
/// once and its attempt recorded, and a mail whose first send fails is retried by the next poll and still sent once.
/// </summary>
[Collection("DatabaseAppRole")]
[Trait("Category", "RlsAppRole")]
public sealed class EmailDispatcherLoopIntegrationTests : IAsyncLifetime
{
    private readonly AppRoleTestContainer _fixture;

    public EmailDispatcherLoopIntegrationTests(AppRoleTestContainer fixture) => _fixture = fixture;

    public Task InitializeAsync() => _fixture.ResetAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    private async Task<Guid> QueueAsync()
    {
        var message = EmailOutboxMessage.CreateRendered(
            new QueueRenderedEmailRequest(
                $"g05-{Guid.NewGuid():N}", "reader@example.com", "Reader", "Hello", "<p>Hello</p>", "Hello",
                WorkspaceId: null, RecipientUserId: null, SourceContext: "test", TemplateKey: "g05.test"),
            DateTimeOffset.UtcNow.AddSeconds(-1));
        await using var owner = _fixture.CreateOwnerContext(new FakeCurrentTenantContext());
        owner.EmailOutboxMessages.Add(message);
        await owner.SaveChangesAsync();
        return message.Id;
    }

    private WebApplicationFactory<Program> StartHost(FakeEmailService email) =>
        AppRoleHost.CreateFactory(_fixture, _fixture.AppConnectionString).WithWebHostBuilder(b =>
            b.ConfigureTestServices(services =>
            {
                services.RemoveAll<IEmailService>();
                services.AddSingleton<IEmailService>(email);
            }));

    private async Task<string> ScalarAsync(string sql)
    {
        await using var c = new NpgsqlConnection(_fixture.OwnerConnectionString);
        await c.OpenAsync();
        await using var command = new NpgsqlCommand(sql, c);
        return Convert.ToString(await command.ExecuteScalarAsync()) ?? "";
    }

    private async Task WaitForStatusAsync(Guid id, string status)
    {
        var deadline = DateTime.UtcNow.AddSeconds(75);
        while (DateTime.UtcNow < deadline)
        {
            if (await ScalarAsync($"SELECT status FROM notifications.email_outbox WHERE id = '{id}'") == status) return;
            await Task.Delay(500);
        }

        throw new TimeoutException($"email {id} did not reach {status}");
    }

    [Fact]
    public async Task A_queued_mail_is_sent_once_and_its_attempt_is_recorded()
    {
        var id = await QueueAsync();
        var email = new FakeEmailService(failFirst: 0);
        using var host = StartHost(email);
        using var client = host.CreateClient(); // starts the host, and with it the dispatcher

        await WaitForStatusAsync(id, "Sent");
        await Task.Delay(TimeSpan.FromSeconds(12)); // longer than one poll: a second pass must find nothing to send

        email.Sent.Should().Be(1);
        (await ScalarAsync($"SELECT count(*) FROM notifications.email_delivery_attempts WHERE email_outbox_id = '{id}' AND status = 'Sent'")).Should().Be("1");
    }

    [Fact]
    public async Task A_mail_whose_first_send_fails_is_retried_on_the_next_poll_and_sent_once()
    {
        var id = await QueueAsync();
        var email = new FakeEmailService(failFirst: 1);
        using var host = StartHost(email);
        using var client = host.CreateClient();

        await WaitForStatusAsync(id, "Sent");

        email.Calls.Should().Be(2, "one refused send and the retry");
        email.Sent.Should().Be(1, "the recovered attempt delivers the mail once");
        (await ScalarAsync($"SELECT retry_count FROM notifications.email_outbox WHERE id = '{id}'")).Should().Be("1");
        (await ScalarAsync($"SELECT string_agg(status, ',' ORDER BY attempt_no) FROM notifications.email_delivery_attempts WHERE email_outbox_id = '{id}'")).Should().Be("Failed,Sent");
    }

    private sealed class FakeEmailService(int failFirst) : IEmailService
    {
        private int _calls;
        private int _sent;
        public int Calls => Volatile.Read(ref _calls);
        public int Sent => Volatile.Read(ref _sent);

        public Task<EmailDeliveryResult> SendAsync(EmailDeliveryRequest request, CancellationToken cancellationToken = default)
        {
            if (Interlocked.Increment(ref _calls) <= failFirst) throw new InvalidOperationException("mail server unavailable");
            Interlocked.Increment(ref _sent);
            return Task.FromResult(new EmailDeliveryResult("fake", "provider-id"));
        }
    }
}
