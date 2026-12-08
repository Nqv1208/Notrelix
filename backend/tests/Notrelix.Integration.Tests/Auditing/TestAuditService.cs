using Moq;
using Notrelix.Application.Common.Auditing;
using Notrelix.Application.Common.Context;
using Notrelix.Application.Common.Time;
using Notrelix.Infrastructure.Auditing;
using Notrelix.Infrastructure.Data;

namespace Notrelix.Integration.Tests.Auditing;

/// <summary>
/// The real audit writer over the given context, with a mocked client, for a hand-built host that runs a handler which
/// records audit. The row joins the context's unit of work, exactly as it does in the composed host.
/// </summary>
internal static class TestAuditService
{
    public static IAuditService For(ApplicationDbContext context)
    {
        var clock = new Mock<IDateTimeProvider>();
        clock.Setup(c => c.UtcNow).Returns(DateTimeOffset.UtcNow);
        return new AuditService(context, clock.Object, new Mock<IClientMetadata>().Object, new Mock<IExecutionContextReader>().Object);
    }
}
