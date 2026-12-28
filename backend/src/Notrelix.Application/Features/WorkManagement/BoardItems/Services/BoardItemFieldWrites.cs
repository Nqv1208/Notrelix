using System.Globalization;
using System.Text.Json;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.Common;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Services;

/// <summary>
/// The one way every write path (status, single value, bulk values, clear) writes
/// an Item's field value:
/// <list type="bullet">
/// <item>the system Due Date field writes the Item's <c>DueAt</c> (the authoritative
/// due date) and stores no field value;</item>
/// <item>any other field goes through <see cref="BoardItem.UpdateFieldValue"/>, which
/// rejects raw values of the other system fields;</item>
/// <item>a write to the Board's Status field (resolved like the read path, see
/// <see cref="WorkItemSemanticFields.ResolveStatusField"/>) keeps the Item's
/// completion in step with the chosen option's category.</item>
/// </list>
/// Changing the category of a Status option keeps completion in step the same
/// way for every active Item holding that option
/// (<see cref="SyncCompletionForOptionAsync"/>).
/// </summary>
public static class BoardItemFieldWrites
{
    /// <summary>The Board's Status field, with its options, resolved like the read path.</summary>
    public static async Task<BoardField?> LoadStatusFieldAsync(IWorkManagementDbContext context, Guid boardId, CancellationToken cancellationToken)
    {
        var statusFields = await context.BoardFields
            .Include(field => field.Options)
            .Where(field => field.BoardId == boardId && field.Type == FieldType.Status && field.DeletedAt == null)
            .ToListAsync(cancellationToken);
        return WorkItemSemanticFields.ResolveStatusField(statusFields);
    }

    /// <summary>A required field keeps a value: a user write that clears it is refused and nothing is stored.</summary>
    public static void EnsureNotClearingRequired(BoardField field, FieldValue value)
    {
        if (value.IsEmpty && field.IsRequired)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(WorkManagementRuleCodes.WorkManagement_FieldValue_Required, $"The field '{field.Name}' is required and needs a value.");
    }

    /// <summary>
    /// A new Item gets each field's default value; a required field with no default makes the create fail, since the
    /// create carries no values yet. System and calculated fields are skipped.
    /// </summary>
    public static async Task ApplyCreateRulesAsync(IWorkManagementDbContext context, BoardItem item, Guid actorUserId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var fields = await context.BoardFields
            .Include(field => field.Options)
            .Where(field => field.BoardId == item.BoardId && field.DeletedAt == null && !field.IsSystem
                && field.Type != FieldType.Formula && field.Type != FieldType.Rollup)
            .ToListAsync(cancellationToken);
        foreach (var field in fields)
        {
            if (field.DefaultValue is { IsEmpty: false } fallback) item.UpdateFieldValue(field, fallback, actorUserId, now);
            else EnsureNotClearingRequired(field, FieldValue.Empty());
        }
    }

    /// <summary>
    /// What a caller of the API gave for the system Due Date field, as the moment to store: a value with <c>Z</c> or an offset
    /// keeps its instant, a time without one is the Workspace's, and a day alone ends at 17:00 there, as in an import. Text
    /// that is no date is left as it is, for the field's own rule to refuse.
    /// </summary>
    public static FieldValue ReadDue(FieldValue value, WorkspaceClock clock)
    {
        using var document = JsonDocument.Parse(value.Data.Value);
        return document.RootElement.ValueKind == JsonValueKind.String && clock.TryReadDue(document.RootElement.GetString()!, DateForms.Iso, out var due)
            ? FieldValue.Create(JsonValue.Create(JsonSerializer.Serialize(due.ToString("O", CultureInfo.InvariantCulture))))
            : value;
    }

    public static void Write(BoardItem item, BoardField field, FieldValue value, BoardField? statusField, Guid actorUserId, DateTimeOffset now)
    {
        if (field.IsSystem && field.Type == FieldType.Date)
        {
            FieldValueValidator.Validate(value, FieldType.Date, field.Settings);
            item.SetTimeline(item.StartedAt, ReadDate(value), actorUserId, now);
            return;
        }

        var isStatusWrite = statusField is not null && field.Id == statusField.Id;
        var previousOptionId = isStatusWrite
            ? WorkItemSemanticFields.ReadOptionId(item.FieldValues.FirstOrDefault(v => v.FieldId == field.Id)?.Value)
            : null;

        var newOptionId = isStatusWrite ? WorkItemSemanticFields.ReadOptionId(value) : null;
        var newCategory = isStatusWrite ? statusField!.Options.FirstOrDefault(option => option.Id == newOptionId)?.Category : null;
        // Remembered for reopening, only when it was a status that is not done itself.
        var previousIsOpen = isStatusWrite && previousOptionId is not null
            && statusField!.Options.FirstOrDefault(option => option.Id == previousOptionId)?.Category is not (null or WorkStatusCategory.Done);

        // A repeating Item moved to a done status completes its occurrence, exactly as CompleteBoardItem does: it
        // stays open at its current status and its dates move to the next occurrence, in this one change.
        if (newCategory == WorkStatusCategory.Done && previousIsOpen && item.RepeatsOnCompletion)
        {
            item.CompleteOccurrence(now, actorUserId, now);
            return;
        }

        item.UpdateFieldValue(field, value, actorUserId, now);

        if (isStatusWrite)
        {
            var optionId = newOptionId;
            var category = newCategory;
            item.SyncCompletionWithStatus(category, actorUserId, now, previousIsOpen ? previousOptionId : null);
        }
    }

    /// <summary>
    /// After the category of <paramref name="optionId"/> on <paramref name="field"/>
    /// changed: when <paramref name="field"/> is the Board's Status field, every
    /// active (not deleted, not archived) Item whose status is that option is
    /// completed or reopened by the option's new category, exactly as writing that
    /// status would. Runs in the caller's transaction.
    /// </summary>
    public static async Task SyncCompletionForOptionAsync(
        IWorkManagementDbContext context, BoardField field, Guid optionId, Guid actorUserId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var statusField = await LoadStatusFieldAsync(context, field.BoardId, cancellationToken);
        if (statusField is null || statusField.Id != field.Id)
        {
            return;
        }

        var category = field.Options.FirstOrDefault(option => option.Id == optionId)?.Category;
        var values = await context.BoardItemValues
            .AsNoTracking()
            .Where(value => value.FieldId == field.Id)
            .Select(value => new { value.ItemId, value.Value })
            .ToListAsync(cancellationToken);
        var itemIds = values
            .Where(value => WorkItemSemanticFields.ReadOptionId(value.Value) == optionId)
            .Select(value => value.ItemId)
            .Distinct()
            .ToList();
        if (itemIds.Count == 0)
        {
            return;
        }

        var items = await context.BoardItems
            .Where(item => itemIds.Contains(item.Id) && item.BoardId == field.BoardId && item.DeletedAt == null && !item.IsArchived)
            .ToListAsync(cancellationToken);
        foreach (var item in items)
        {
            item.SyncCompletionWithStatus(category, actorUserId, now);
        }
    }

    private static DateTimeOffset? ReadDate(FieldValue value)
    {
        if (value.IsEmpty) return null;
        using var document = JsonDocument.Parse(value.Data.Value);
        // Stored as an instant: PostgreSQL timestamptz accepts UTC offsets only.
        return DateTimeOffset.Parse(document.RootElement.GetString()!, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal)
            .ToUniversalTime();
    }
}
