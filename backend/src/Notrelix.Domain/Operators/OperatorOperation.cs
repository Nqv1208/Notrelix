namespace Notrelix.Domain.Operators;

/// <summary>
/// An operator command that was carried out, by the id the console chose for it, so a repeat answers with the first result
/// instead of acting again. <see cref="Request"/> is what was asked; the same id with another request is refused.
/// </summary>
public class OperatorOperation : Entity
{
    public Guid OperatorId { get; private set; }
    public string Action { get; private set; } = null!;
    public string Request { get; private set; } = null!;
    public string? ResultJson { get; private set; }
    public DateTimeOffset RequestedAt { get; private set; }

    private OperatorOperation() : base() { }

    public static OperatorOperation Record(Guid id, Guid operatorId, string action, string request, DateTimeOffset at)
    {
        Guard.NotEmpty(id);
        Guard.NotEmpty(operatorId);
        Guard.NotNullOrWhiteSpace(action);
        Guard.NotNullOrWhiteSpace(request);
        return new OperatorOperation { Id = id, OperatorId = operatorId, Action = action, Request = request, RequestedAt = at };
    }

    public void Complete(string resultJson)
    {
        Guard.NotNullOrWhiteSpace(resultJson);
        ResultJson ??= resultJson;
    }
}
