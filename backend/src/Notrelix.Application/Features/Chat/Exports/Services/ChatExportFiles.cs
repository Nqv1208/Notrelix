using Notrelix.Domain.Chat.Exports;

namespace Notrelix.Application.Features.Chat.Exports;

/// <summary>The file an export produces: one JSON document, named by the person and the day it was built (UC-CHT-H06).</summary>
public static class ChatExportFiles
{
    public const string ContentType = "application/json; charset=utf-8";
    public const string FormatName = "notrelix.chat-export.v1";

    public static string FileName(ChatExportJob job) =>
        $"chat-export-{job.SubjectUserId:N}-{(job.CompletedAt ?? job.CreatedAt):yyyy-MM-dd}.json";

    /// <summary>Where one build of a job stores its file: under the tenant prefix, apart from attachments. Every call gives a new key, so two builds never share a file.</summary>
    public static string NewStorageKey(ChatExportJob job) => $"{job.AccountId:N}/{job.WorkspaceId:N}/chat-exports/{job.Id:N}-{Guid.NewGuid():N}";
}
