using System.Text.Json;
using Notrelix.Application.Features.Automation.DTOs;
using Notrelix.Application.Features.Automation.Rules.Services;

namespace Notrelix.Application.Features.Automation.Executions.Services;

/// <summary>
/// What an execution has done so far, one entry per action in the order they run. Kept on the
/// execution so a redelivery resumes after the actions that already succeeded and the history
/// can say what each action did.
/// </summary>
public static class AutomationExecutionProgress
{
    public const string Succeeded = "Succeeded";
    public const string Failed = "Failed";
    public const string NotRun = "NotRun";

    private sealed record Entry(int Index, string Type, string Status, string? Error);

    public static string Write(IEnumerable<AutomationExecutionStepDto> steps) =>
        JsonSerializer.Serialize(steps.Select(s => new Entry(s.Index, s.Type, s.Status, s.Error)));

    /// <summary>
    /// UC-AUT-D06: the steps of an execution that ended before running every action. A failed or cancelled execution
    /// shows each action it never reached as <see cref="NotRun"/> (the earlier ones keep their own state), so a reader sees
    /// the whole rule as it was when the run started. The actions come from the version the run froze.
    /// </summary>
    public static IReadOnlyList<AutomationExecutionStepDto>? WithNotRun(
        IReadOnlyList<AutomationExecutionStepDto>? steps, string? snapshotJson, AutomationExecutionStatus status)
    {
        if (status is not (AutomationExecutionStatus.Failed or AutomationExecutionStatus.Cancelled)) return steps;
        var actions = AutomationRuleSnapshot.TryDeserialize(snapshotJson)?.Actions;
        if (actions is null) return steps;

        var reached = steps?.ToList() ?? [];
        for (var index = 0; index < actions.Count; index++)
        {
            if (reached.All(step => step.Index != index))
                reached.Add(new AutomationExecutionStepDto(index, actions[index].Type, NotRun, null));
        }

        return reached.OrderBy(step => step.Index).ToList();
    }

    public static IReadOnlyList<AutomationExecutionStepDto>? Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try
        {
            return JsonSerializer.Deserialize<List<Entry>>(json)?
                .Select(e => new AutomationExecutionStepDto(e.Index, e.Type, e.Status, e.Error))
                .ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
