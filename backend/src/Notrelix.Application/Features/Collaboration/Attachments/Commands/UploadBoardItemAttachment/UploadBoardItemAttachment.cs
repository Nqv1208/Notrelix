using System.Text.Json.Serialization;
using global::Notrelix.Application.Common.Models;
using global::Notrelix.Application.Common.Storage;
using global::Notrelix.Application.Features.Billing.Public.Storage;
using global::Notrelix.Application.Features.Collaboration.Attachments.DTOs;
using global::Notrelix.Application.Features.Collaboration.Attachments.Services;
using Microsoft.Extensions.Options;
using Notrelix.Application.Features.Collaboration.Abstractions;
using Notrelix.Application.Features.Collaboration.RateLimits;

using Notrelix.Application.Features.Collaboration.Comments.Services;

namespace Notrelix.Application.Features.Collaboration.Attachments.Commands.UploadBoardItemAttachment;

/// <summary>
/// Uploads a file as a board item attachment. Authorization is identical to registering a link
/// attachment (UpdateItem on the board item). The request carries the body as a forward-only
/// stream so Application stays free of transport types; the client-declared content type is not
/// part of the request on purpose: the stored content type is derived from the bytes.
/// </summary>
[IdempotencyOperation("collaboration.attachments.upload-board-item-attachment.v1")]
public record UploadBoardItemAttachmentCommand(
    Guid BoardItemId,
    string FileName,
    [property: JsonIgnore, IdempotencyFingerprintIgnore] Stream Content)
    : ICommand<Result<AttachmentDto>>, IWriteRequest, IAuthenticatedRequest, IResourceScopedRequest, IRequirePermission, IIdempotentRequest
{
    public PermissionAction Action => PermissionAction.UpdateItem;
    public ResourceRef Resource => ResourceRef.Create(ResourceKind.Create("work-management.board-item"), BoardItemId);
}

public class UploadBoardItemAttachmentCommandValidator : AbstractValidator<UploadBoardItemAttachmentCommand>
{
    public UploadBoardItemAttachmentCommandValidator()
    {
        RuleFor(x => x.BoardItemId).NotEmpty();
        RuleFor(x => x.FileName).NotEmpty().MaximumLength(1024);
        RuleFor(x => x.Content).NotNull();
    }
}

public class UploadBoardItemAttachmentCommandHandler : IRequestHandler<UploadBoardItemAttachmentCommand, Result<AttachmentDto>>
{
    private readonly ICollaborationDbContext _context;
    private readonly ICurrentRequestContext _requestContext;
    private readonly IDateTimeProvider _dateTimeProvider;
    private readonly IStorageService _storage;
    private readonly IRequestRollbackCompensations _compensations;
    private readonly IAttachmentTargetLock _targetLock;
    private readonly IBillingStorageGate _storageGate;
    private readonly AttachmentUploadOptions _options;
    private readonly IBoardRealtimeNotifier? _realtime;
    private readonly ICollaborationRateLimiter? _rateLimits;

    private readonly ICollaborationTargetAvailability? _availability;

    public UploadBoardItemAttachmentCommandHandler(
        ICollaborationDbContext context,
        ICurrentRequestContext requestContext,
        IDateTimeProvider dateTimeProvider,
        IStorageService storage,
        IRequestRollbackCompensations compensations,
        IAttachmentTargetLock targetLock,
        IBillingStorageGate storageGate,
        IOptions<AttachmentUploadOptions> options,
        IBoardRealtimeNotifier? realtime = null,
        ICollaborationRateLimiter? rateLimits = null,
        ICollaborationTargetAvailability? availability = null)
    {
        _availability = availability;
        _realtime = realtime;
        _rateLimits = rateLimits;
        _context = context;
        _requestContext = requestContext;
        _dateTimeProvider = dateTimeProvider;
        _storage = storage;
        _compensations = compensations;
        _targetLock = targetLock;
        _storageGate = storageGate;
        _options = options.Value;
    }

    public async Task<Result<AttachmentDto>> Handle(UploadBoardItemAttachmentCommand request, CancellationToken ct)
    {
        if (_availability is not null)
            await _availability.RequireAsync(ResourceRef.Create(ResourceKind.Create("work-management.board-item"), request.BoardItemId), true, ct);
        // 20 uploads a minute for one person in one Workspace (UC-COL-H05), counted before the file is stored.
        if (_rateLimits is not null)
            await _rateLimits.RequireAsync(CollaborationRateLimitPolicy.Upload, _requestContext.RequireWorkspaceId(), _requestContext.UserId, ct);
        var response = await HandleCore(request, ct);
        if (_realtime is not null) await _realtime.NotifyAsync(request, response, ct);
        return response;
    }

    private Task<Result<AttachmentDto>> HandleCore(UploadBoardItemAttachmentCommand request, CancellationToken ct) =>
        // Resource existence, tenant ownership and UpdateItem permission were established by
        // the pipeline before this handler runs; nothing below is reached by an unauthorized caller.
        AttachmentTargetOperations.UploadFileAsync(
            _context, _requestContext, _dateTimeProvider, _storage, _compensations, _targetLock, _storageGate, _options,
            AttachmentTargets.BoardItem, request.BoardItemId, request.FileName, request.Content, ct);
}
