using System.Text.Json;
using Notrelix.Application.Common.Models;
using Notrelix.Application.Features.WorkManagement.Abstractions;
using Notrelix.Application.Features.WorkManagement.BoardItems.Services;
using Notrelix.Application.Features.WorkManagement.Boards.Services;

namespace Notrelix.Application.Features.WorkManagement.BoardItems.Commands.UpdateBoardItemFieldValues;

[IdempotencyOperation("work-management.board-items.update-board-item-field-values.v1")]
public record UpdateBoardItemFieldValuesCommand(Guid BoardItemId, Dictionary<Guid, object?> Values, long ExpectedVersion) : ICommand<Result>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest, IExpectedVersionRequest
{
    public PermissionAction Action => PermissionAction.UpdateItem;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), BoardItemId);
}

public class UpdateBoardItemFieldValuesCommandHandler : IRequestHandler<UpdateBoardItemFieldValuesCommand, Result>
{
    private static readonly HashSet<string> SupportedSemanticFields = new(StringComparer.Ordinal)
    {
        "title", "status", "priority", "due_date", "linked_page", "assignees",
        "text", "number", "checkbox", "date", "timeline", "progress", "select", "multi_select",
    };

    private readonly IWorkManagementDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _timeProvider;
    private readonly IResourceLocator _resourceLocator;
    private readonly IBoardRealtimeNotifier? _realtime;
    private readonly IActorLookupService? _actors;
    private readonly IWorkspaceAccessResolver? _workspaceAccess;

    public UpdateBoardItemFieldValuesCommandHandler(
        IWorkManagementDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider timeProvider,
        IResourceLocator resourceLocator,
        IBoardRealtimeNotifier? realtime = null,
        IActorLookupService? actors = null,
        IWorkspaceAccessResolver? workspaceAccess = null)
    {
        _workspaceAccess = workspaceAccess;
        _actors = actors;
        _realtime = realtime;
        _context = context;
        _requestContext = requestContext;
        _timeProvider = timeProvider;
        _resourceLocator = resourceLocator;
    }

    public async Task<Result> Handle(UpdateBoardItemFieldValuesCommand request, CancellationToken ct)
    {
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private async Task<Result> HandleCore(UpdateBoardItemFieldValuesCommand request, CancellationToken ct)
    {
        var card = await _context.BoardItems
            // The value collection and the field options are loaded: an existing value
            // is updated in place (unique per item/field) and option-backed values are
            // validated against the persisted options (SPEC WM-V3-GAP-032).
            .Include(c => c.FieldValues)
            .FirstOrDefaultAsync(c => c.Id == request.BoardItemId && c.DeletedAt == null, ct);
        if (card is null) throw new NotFoundException(nameof(BoardItem), request.BoardItemId);

        var now = _timeProvider.UtcNow;

        var columns = await _context.BoardFields.AsNoTracking()
            .Include(f => f.Options)
            .Where(column => column.BoardId == card.BoardId && request.Values.Keys.Contains(column.Id))
            .ToDictionaryAsync(column => column.Id, ct);

        // All-or-nothing (WMREQ025): every field is validated before any value is
        // applied, because a failed Result still commits the data session.
        var unsupported = request.Values.Keys.FirstOrDefault(id => id != card.BoardId && !columns.ContainsKey(id));
        // A field deleted since the client loaded the board answers the stale-schema precondition naming it, as the
        // single write does (UC-WM-D12); a field the board never had stays the unsupported-field refusal.
        if (unsupported != Guid.Empty
            && await Notrelix.Application.Features.WorkManagement.BoardFields.StaleFieldGuard.MissingAsync(_context, _actors, _workspaceAccess, _requestContext, card.BoardId, unsupported, ct)
                is Notrelix.Application.Common.Exceptions.PreconditionFailedException stale)
            throw stale;
        if (unsupported != Guid.Empty)
            return Result.Failure(new ApplicationError("work.board-item.unsupported-field", $"Unsupported field '{unsupported}'.", ApplicationErrorType.Validation));

        var unsupportedType = columns.Values.FirstOrDefault(column => !SupportedSemanticFields.Contains(ResolveSemanticField(column)));
        if (unsupportedType is not null)
            return Result.Failure(new ApplicationError("work.board-item.unsupported-field", $"Unsupported field '{unsupportedType.Name}'.", ApplicationErrorType.Validation));

        foreach (var (columnId, value) in request.Values)
        {
            if (!columns.TryGetValue(columnId, out var optionField)
                || optionField.Type is not (FieldType.Select or FieldType.MultiSelect or FieldType.Status)) continue;
            Notrelix.Application.Features.WorkManagement.BoardFields.StaleFieldGuard.EnsureOptionsExist(
                optionField, FieldValue.Create(JsonValue.Create(JsonSerializer.Serialize(NormalizeStoredValue(value)))));
        }

        var statusField = await BoardItemFieldWrites.LoadStatusFieldAsync(_context, card.BoardId, ct);

        foreach (var (columnId, value) in request.Values)
        {
            if (columnId == card.BoardId)
            {
                card.Rename(ReadString(value) ?? card.Name, _requestContext.UserId, now);
                continue;
            }

            if (!columns.TryGetValue(columnId, out var column))
                return Result.Failure(new ApplicationError("work.board-item.unsupported-field", $"Unsupported field '{columnId}'.", ApplicationErrorType.Validation));

            var semanticField = ResolveSemanticField(column);
            switch (semanticField)
            {
                case "title":
                    card.Rename(ReadString(value) ?? card.Name, _requestContext.UserId, now);
                    break;
                case "status":
                case "priority":
                    {
                        var fv = FieldValue.Create(JsonValue.Create(JsonSerializer.Serialize(NormalizeStoredValue(value))));
                        BoardItemFieldWrites.EnsureNotClearingRequired(column, fv);
                        BoardItemFieldWrites.Write(card, column, fv, statusField, _requestContext.UserId, now);
                        break;
                    }
                case "due_date":
                    {
                        var dt = ReadDateTime(value);
                        card.SetTimeline(
                            card.StartedAt,
                            dt.HasValue ? new DateTimeOffset(dt.Value, TimeSpan.Zero) : null,
                            _requestContext.UserId,
                            now);
                        break;
                    }
                case "linked_page":
                    {
                        var pageId = ReadGuid(value);
                        if (pageId.HasValue)
                        {
                            await EnsurePageCanBeLinkedAsync(pageId.Value, card.WorkspaceId, ct);
                            var link = BoardItemLink.Create(
                                _requestContext.RequireAccountId(),
                                card.WorkspaceId, card.BoardId, card.Id,
                                ResourceRef.Create(ResourceKind.Create("documents.page"), pageId.Value, card.WorkspaceId),
                                BoardItemLinkType.Reference,
                                _requestContext.UserId, now);
                            _context.BoardItemLinks.Add(link);
                        }
                        else
                        {
                            var existingLinks = await _context.BoardItemLinks
                                .Where(l => l.SourceItemId == card.Id)
                                .ToListAsync(ct);
                            _context.BoardItemLinks.RemoveRange(existingLinks);
                        }
                        break;
                    }
                case "assignees":
                    await ReplaceMembers(card, ReadGuidList(value), ct, now);
                    break;
                case "text":
                case "number":
                case "checkbox":
                case "date":
                case "timeline":
                case "progress":
                case "select":
                case "multi_select":
                    {
                        var fv = FieldValue.Create(JsonValue.Create(JsonSerializer.Serialize(NormalizeStoredValue(value))));
                        BoardItemFieldWrites.EnsureNotClearingRequired(column, fv);
                        BoardItemFieldWrites.Write(card, column, fv, statusField, _requestContext.UserId, now);
                        break;
                    }
                default:
                    return Result.Failure(new ApplicationError("work.board-item.unsupported-field", $"Unsupported field '{column.Name}'.", ApplicationErrorType.Validation));
            }
        }

        return Result.Success();
    }

    private async Task EnsurePageCanBeLinkedAsync(Guid pageId, Guid boardWorkspaceId, CancellationToken ct)
    {
        var page = await _resourceLocator.LocateAsync(
            ResourceRef.Create(ResourceKind.Create("documents.page"), pageId),
            _requestContext.UserId,
            ct);

        if (page is null)
            throw new NotFoundException(nameof(Page), pageId);

        if (page.WorkspaceId != boardWorkspaceId)
            throw new Notrelix.Domain.Common.Exceptions.BusinessRuleException(
                "CardPageSameWorkspace",
                "BoardItem can only be linked to a page in the same workspace.");
    }

    private async Task ReplaceMembers(BoardItem card, IReadOnlyCollection<Guid> userIds, CancellationToken ct, DateTimeOffset now)
    {
        var existingMembers = await _context.BoardItemMembers
            .Where(member => member.ItemId == card.Id)
            .ToListAsync(ct);

        var requested = userIds.ToHashSet();
        foreach (var member in existingMembers.Where(member => !requested.Contains(member.UserId)))
        {
            member.RecordUnassignment(_requestContext.UserId, now);
            _context.BoardItemMembers.Remove(member);
        }

        var existingUserIds = existingMembers.Select(member => member.UserId).ToHashSet();
        foreach (var userId in requested.Where(userId => !existingUserIds.Contains(userId)))
        {
            await BoardAssigneeGuard.EnsureNotViewerAsync(_context, card.BoardId, userId, ct);
            var member = BoardItemMember.Create(
                _requestContext.RequireAccountId(),
                card.WorkspaceId, card.BoardId, card.Id,
                userId, _requestContext.UserId, now);
            _context.BoardItemMembers.Add(member);
        }
    }

    private static string ResolveSemanticField(BoardField column)
    {
        var normalizedName = Normalize(column.Name);
        var normalizedType = Normalize(column.Type.ToString());

        if (normalizedName is "task" or "title" or "name") return "title";
        if (normalizedName.Contains("due") && normalizedName.Contains("date")) return "due_date";
        if (normalizedName.Contains("linked") && (normalizedName.Contains("doc") || normalizedName.Contains("page"))) return "linked_page";
        if (normalizedName.Contains("assignee") || normalizedName.Contains("owner") || normalizedType is "person" or "people") return "assignees";

        return normalizedType switch
        {
            "linked_page" => "linked_page",
            "person" or "people" => "assignees",
            "text" or "number" or "checkbox" or "date" or "timeline" or "progress" or "select" or "multi_select" or "status" or "priority" => normalizedType,
            _ => normalizedName
        };
    }

    private static string Normalize(string value) =>
        value.Trim().ToLowerInvariant().Replace(" ", "_").Replace("-", "_");

    private static string? ReadString(object? value) => value?.ToString();

    private static Guid? ReadGuid(object? value)
    {
        if (value is null) return null;
        if (value is Guid guid) return guid;
        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Null) return null;
            if (element.ValueKind == JsonValueKind.String && Guid.TryParse(element.GetString(), out var parsedElementGuid)) return parsedElementGuid;
        }
        return Guid.TryParse(value.ToString(), out var parsed) ? parsed : null;
    }

    private static IReadOnlyCollection<Guid> ReadGuidList(object? value)
    {
        if (value is null) return [];
        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Array)
            {
                return element.EnumerateArray()
                    .Select(item => ReadGuid(item))
                    .Where(guid => guid.HasValue)
                    .Select(guid => guid!.Value)
                    .ToList();
            }

            var elementGuid = ReadGuid(element);
            return elementGuid.HasValue ? [elementGuid.Value] : [];
        }
        if (value is IEnumerable<Guid> guidValues) return guidValues.ToList();
        if (value is IEnumerable<object> objectValues)
        {
            return objectValues
                .Select(ReadGuid)
                .Where(guid => guid.HasValue)
                .Select(guid => guid!.Value)
                .ToList();
        }

        var single = ReadGuid(value);
        return single.HasValue ? [single.Value] : [];
    }

    private static DateTime? ReadDateTime(object? value)
    {
        if (value is null) return null;
        if (value is DateTime dateTime) return dateTime;
        if (value is JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Null) return null;
            if (element.ValueKind == JsonValueKind.String && DateTime.TryParse(element.GetString(), out var parsedElementDate)) return parsedElementDate;
        }
        return DateTime.TryParse(value.ToString(), out var parsed) ? parsed : null;
    }

    private static object? NormalizeStoredValue(object? value)
    {
        if (value is null) return null;
        if (value is JsonElement element) return NormalizeJsonElement(element);
        return value;
    }

    private static object? NormalizeJsonElement(JsonElement element)
    {
        return element.ValueKind switch
        {
            JsonValueKind.Null => null,
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number when element.TryGetInt64(out var longValue) => longValue,
            JsonValueKind.Number when element.TryGetDouble(out var doubleValue) => doubleValue,
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Array => element.EnumerateArray().Select(NormalizeJsonElement).ToList(),
            JsonValueKind.Object => element.EnumerateObject().ToDictionary(property => property.Name, property => NormalizeJsonElement(property.Value)),
            _ => element.ToString()
        };
    }
}
