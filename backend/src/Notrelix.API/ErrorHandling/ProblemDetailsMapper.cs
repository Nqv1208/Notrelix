using AppForbiddenException = Notrelix.Application.Common.Exceptions.ForbiddenException;
using AppBusinessRuleException = Notrelix.Application.Common.Exceptions.BusinessRuleException;
using AppConflictException = Notrelix.Application.Common.Exceptions.ConflictException;
using AppNotFoundException = Notrelix.Application.Common.Exceptions.NotFoundException;
using AppValidationException = Notrelix.Application.Common.Exceptions.ValidationException;

using Notrelix.API.Middleware;
using Notrelix.Application.Features.Billing.Public;

namespace Notrelix.API.ErrorHandling;

public static class ProblemDetailsMapper
{
    public static ProblemDetails Map(HttpContext context, Exception exception)
    {
        (int StatusCode, string ErrorCode, string Title, string Detail, IReadOnlyDictionary<string, string[]>? Errors) mapped = exception switch
        {
            FluentValidation.ValidationException ex => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.ValidationFailed,
                "Validation failed",
                "One or more validation errors occurred.",
                (IReadOnlyDictionary<string, string[]>)ex.Errors
            ),
            AppValidationException ex => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.ValidationFailed,
                "Validation failed",
                "One or more validation errors occurred.",
                (IReadOnlyDictionary<string, string[]>)ex.Errors
            ),
            Notrelix.Application.Common.Exceptions.PayloadTooLargeException tooLarge => (
                StatusCodes.Status413PayloadTooLarge,
                tooLarge.ErrorCode ?? ErrorCodes.AttachmentPayloadTooLarge,
                "Payload too large",
                exception.Message,
                null
            ),
            Microsoft.AspNetCore.Http.BadHttpRequestException { StatusCode: StatusCodes.Status413PayloadTooLarge } => (
                StatusCodes.Status413PayloadTooLarge,
                ErrorCodes.AttachmentPayloadTooLarge,
                "Payload too large",
                "The request body exceeds the maximum allowed size.",
                null
            ),
            Microsoft.AspNetCore.Http.BadHttpRequestException or System.IO.InvalidDataException => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.ValidationFailed,
                "Validation failed",
                "The request body is malformed or was interrupted.",
                null
            ),
            Notrelix.Application.Common.Exceptions.UnsupportedMediaTypeException unsupported => (
                StatusCodes.Status415UnsupportedMediaType,
                unsupported.ErrorCode ?? ErrorCodes.AttachmentUnsupportedMediaType,
                "Unsupported media type",
                exception.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Collaboration.CollaborationRuleCodes.Collaboration_Attachment_MaxAttachmentsExceeded } ex => (
                StatusCodes.Status409Conflict,
                ErrorCodes.AttachmentLimitExceeded,
                "Attachment limit reached",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Collaboration.CollaborationRuleCodes.Collaboration_Attachment_FileSizeExceeded } ex => (
                StatusCodes.Status413PayloadTooLarge,
                ErrorCodes.AttachmentPayloadTooLarge,
                "Payload too large",
                ex.Message,
                null
            ),
            AppBusinessRuleException ex => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.BusinessRuleViolation,
                "Business rule violation",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.VoiceTooLong } ex => (
                StatusCodes.Status413PayloadTooLarge,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.VoiceTooLong,
                "Voice message too long",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.VoiceInvalid } ex => (
                StatusCodes.Status400BadRequest,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.VoiceInvalid,
                "Voice message invalid",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.ChannelArchived } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.ChannelArchived,
                "Channel archived",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Dashboard_InvalidWidgetConfig } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Dashboard_InvalidWidgetConfig,
                "Invalid widget config",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Widget_ExceedsGridWidth } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Widget_ExceedsGridWidth,
                "Widget outside the grid",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Snapshot_UnknownSchema } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Analytics.AnalyticsRuleCodes.Analytics_Snapshot_UnknownSchema,
                "Snapshot cannot be read",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageDeleted } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageDeleted,
                "Message deleted",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotPinnable } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotPinnable,
                "Message not pinnable",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotReactable } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotReactable,
                "Message not reactable",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotAttachable } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.MessageNotAttachable,
                "Message not attachable",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallEnded } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallEnded,
                "Call ended",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallStateInvalid } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallStateInvalid,
                "Call state invalid",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallFull } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallFull,
                "Call full",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallScreenShareTaken } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallScreenShareTaken,
                "Screen share taken",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallNotParticipant } ex => (
                StatusCodes.Status403Forbidden,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallNotParticipant,
                "Not in the call",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallsUnavailable } ex => (
                StatusCodes.Status503ServiceUnavailable,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.CallsUnavailable,
                "Calls unavailable",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.LimitReached } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.LimitReached,
                "Limit reached",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.SystemMessageImmutable } ex => (
                StatusCodes.Status409Conflict,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.SystemMessageImmutable,
                "System message",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.PermissionLockout } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.PermissionLockout,
                "Permission lockout",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.PermissionExceedsRole } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.PermissionExceedsRole,
                "Permission exceeds role",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: Notrelix.Domain.Chat.Rules.ChatRuleCodes.LastManager } ex => (
                StatusCodes.Status422UnprocessableEntity,
                Notrelix.Domain.Chat.Rules.ChatRuleCodes.LastManager,
                "Last manager",
                ex.Message,
                null
            ),
            // A share link's expiry refused at creation: required, in the past, or beyond the 90-day maximum (L5).
            Notrelix.Domain.Common.Exceptions.BusinessRuleException
            {
                RuleCode: Notrelix.Domain.Governance.GovernanceRuleCodes.Governance_ShareLink_ExpiryRequired
                    or Notrelix.Domain.Governance.GovernanceRuleCodes.Governance_ShareLink_ExpiryInPast
                    or Notrelix.Domain.Governance.GovernanceRuleCodes.Governance_ShareLink_ExpiryTooFar
            } ex => (
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.BusinessRuleViolation,
                "Business rule violation",
                ex.Message,
                null
            ),
            Notrelix.Domain.Common.Exceptions.BusinessRuleException ex => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.BusinessRuleViolation,
                "Business rule violation",
                ex.Message,
                null
            ),
            UnauthorizedException => (
                StatusCodes.Status401Unauthorized,
                ErrorCodes.Unauthorized,
                "Unauthorized",
                exception.Message,
                null
            ),
            AppForbiddenException forbidden => (
                StatusCodes.Status403Forbidden,
                forbidden.Code ?? ErrorCodes.Forbidden,
                "Forbidden",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Exceptions.RevocationStoreUnavailableException => (
                StatusCodes.Status503ServiceUnavailable,
                ErrorCodes.RevocationUnavailable,
                "Service unavailable",
                "Your session could not be verified right now. Retry shortly.",
                null
            ),
            Notrelix.Application.Common.Exceptions.BillingUnavailableException => (
                StatusCodes.Status503ServiceUnavailable,
                ErrorCodes.BillingUnavailable,
                "Service unavailable",
                "The plan limit could not be checked right now. Retry shortly.",
                null
            ),
            // Request-contract security violations (scoped request without an
            // authorization declaration, tenant context gaps) get their own
            // diagnosable category instead of a generic 500.
            SecurityMisconfigurationException => (
                StatusCodes.Status500InternalServerError,
                ErrorCodes.AuthorizationMisconfiguration,
                "Authorization misconfiguration",
                "The request could not be authorized due to a server-side contract violation.",
                null
            ),
            AppNotFoundException notFound => (
                StatusCodes.Status404NotFound,
                notFound.ErrorCode ?? ErrorCodes.ResourceNotFound,
                "Resource not found",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Idempotency.IdempotencyPayloadMismatchException => (
                StatusCodes.Status409Conflict,
                ErrorCodes.IdempotencyPayloadMismatch,
                "Idempotency conflict",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Exceptions.UnprocessableException unprocessable => (
                StatusCodes.Status422UnprocessableEntity,
                unprocessable.ErrorCode,
                "Unprocessable",
                exception.Message,
                null
            ),
            AppConflictException conflict => (
                StatusCodes.Status409Conflict,
                conflict.ErrorCode ?? ErrorCodes.Conflict,
                "Conflict",
                exception.Message,
                null
            ),
            Notrelix.Application.Features.Billing.Public.Capacity.CapacityOperationConflictException => (
                StatusCodes.Status409Conflict,
                ErrorCodes.Conflict,
                "Conflict",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Exceptions.TooManyRequestsException => (
                StatusCodes.Status429TooManyRequests,
                ErrorCodes.TooManyRequests,
                "Too Many Requests",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Exceptions.PreconditionFailedException precondition => (
                StatusCodes.Status412PreconditionFailed,
                precondition.ErrorCode,
                "Precondition failed",
                precondition.Message,
                null
            ),
            Notrelix.Application.Common.Exceptions.AccountSelectionRequiredException => (
                StatusCodes.Status400BadRequest,
                ErrorCodes.AccountSelectionRequired,
                "Account selection required",
                exception.Message,
                null
            ),
            Notrelix.Application.Common.Idempotency.IdempotencyIncompleteStateException => (
                StatusCodes.Status503ServiceUnavailable,
                ErrorCodes.IdempotencyStateIncomplete,
                "Service unavailable",
                "The operation is being processed. Retry shortly with the same Idempotency-Key.",
                null
            ),
            _ => (
                StatusCodes.Status500InternalServerError,
                ErrorCodes.InternalServerError,
                "Internal server error",
                "An unexpected error occurred.",
                null
            )
        };

        var problemDetails = new ProblemDetails
        {
            Type = $"https://docs.notrelix.com/problems/{mapped.ErrorCode.Replace('.', '-')}",
            Title = mapped.Title,
            Status = mapped.StatusCode,
            Detail = mapped.Detail,
            Instance = context.Request.Path,
        };

        problemDetails.Extensions["errorCode"] = mapped.ErrorCode;
        problemDetails.Extensions["traceId"] = context.TraceIdentifier;
        if (CorrelationIdMiddleware.Read(context) is { } correlationId)
        {
            problemDetails.Extensions["correlationId"] = correlationId.ToString();
        }

        // The stable rule that refused the request, additive to the category in errorCode, so a client
        // branches on it instead of reading the detail text.
        if (exception is Notrelix.Domain.Common.Exceptions.BusinessRuleException { RuleCode: var ruleCode } rule)
        {
            problemDetails.Extensions["ruleCode"] = ruleCode;
            foreach (var (key, value) in rule.Details)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        if (exception is AppConflictException { Extensions.Count: > 0 } lost)
        {
            foreach (var (key, value) in lost.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        // A limit of a feature (a Chat rate limit, a slow mode): the stable rule and the wait, so a client shows a countdown.
        if (exception is Notrelix.Application.Common.Exceptions.TooManyRequestsException tooMany)
        {
            problemDetails.Extensions["ruleCode"] = tooMany.RuleCode;
            problemDetails.Extensions["retryAfter"] = RetryAfterSeconds(tooMany);
            foreach (var (key, value) in tooMany.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        if (exception is Notrelix.Application.Common.Exceptions.PreconditionFailedException { Extensions.Count: > 0 } stale)
        {
            foreach (var (key, value) in stale.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        if (exception is Notrelix.Application.Common.Exceptions.UnprocessableException { Extensions.Count: > 0 } refused)
        {
            foreach (var (key, value) in refused.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        // Why the account's plan refused, in one word that is the same on every route. "Your plan does not include this" is never
        // answered like "you are not allowed": a plain permission denial carries no planReason.
        if (exception is AppForbiddenException { Code: Notrelix.Application.Common.Security.AccessDenialCodes.FeatureNotEnabled })
        {
            problemDetails.Extensions[BillingRefusalReasons.Member] = BillingRefusalReasons.NotIncluded;
        }
        else if (exception is Notrelix.Application.Common.Exceptions.BillingUnavailableException)
        {
            problemDetails.Extensions[BillingRefusalReasons.Member] = BillingRefusalReasons.Unavailable;
        }

        if (exception is AppNotFoundException { Extensions.Count: > 0 } known)
        {
            foreach (var (key, value) in known.Extensions)
            {
                problemDetails.Extensions[key] = value;
            }
        }

        if (mapped.Errors is { Count: > 0 })
        {
            problemDetails.Extensions["errors"] = mapped.Errors;
        }

        return problemDetails;
    }

    /// <summary>The whole seconds a client waits, at least one (the Retry-After header and the problem member).</summary>
    public static int RetryAfterSeconds(Notrelix.Application.Common.Exceptions.TooManyRequestsException exception) =>
        Math.Max(1, (int)Math.Ceiling(exception.RetryAfter.TotalSeconds));
}
