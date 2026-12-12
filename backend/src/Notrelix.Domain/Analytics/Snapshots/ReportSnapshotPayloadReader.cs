namespace Notrelix.Domain.Analytics.Snapshots;

/// <summary>
/// Reads a stored snapshot payload by the schema it was written under. Version 1 is the current schema; a payload from a
/// schema this build does not know fails with a clear error instead of being guessed at, and an older schema stays readable.
/// </summary>
public static class ReportSnapshotPayloadReader
{
    public const int CurrentSchemaVersion = 1;

    public static ReportSnapshotPayload Read(ReportSnapshotPayload stored)
    {
        Guard.NotNull(stored);
        if (stored.SchemaVersion > CurrentSchemaVersion)
            throw new InvalidOperationException(
                $"Snapshot schema {stored.SchemaVersion} of '{stored.ReportType}' is not known (current is {CurrentSchemaVersion}).");
        return stored;
    }
}
