// Actions (Lab 5): a relationship whose type is TYPE.? asks, one whose type is TYPE.! writes.
using Microsoft.AspNetCore.Mvc;

namespace UKSWeb;

/// <summary>An action in bracket notation, e.g. <c>[Fido->is-a.?->??]</c> or <c>[Fido->is.!->brown]</c>.</summary>
public record ActionInput(string? Action);

/// <summary>What an action did.</summary>
/// <param name="IsQuery">The action asked (TYPE.?); otherwise it wrote (TYPE.!).</param>
/// <param name="Links">A question's matching links, or the link written; empty if nothing matched.</param>
public record ActionResult(bool IsQuery, string[] Links);

public static class ActionEndpoints
{
    /// <summary>
    /// Carries out an action (<see cref="UKS.UKS.ApplyTestOrSetAction"/>) without storing it: TYPE.?
    /// returns the links that match (<c>??</c> matches anything), TYPE.! writes the ordinary link.
    /// An <c>@</c> path is not followed here; an instruction of a program follows it when the runner
    /// executes it (<c>POST /api/runner/execute</c>).
    /// </summary>
    [ProducesResponseType<ActionResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult Apply(ActionInput input, Sandbox sandbox, SandboxSettings settings)
    {
        var text = input.Action?.Trim();
        if (string.IsNullOrEmpty(text) || !text.StartsWith('[') || !text.EndsWith(']'))
            return Results.BadRequest(new ApiError("Enter an action in brackets, such as [Fido->is-a.?->??]."));
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            if (uks.ProcessSingleLineWithNesting(text, asActionPrototype: true) is not Link action || action.LinkType is null)
                return Results.BadRequest(new ApiError($"Could not read the action {text}."));
            bool isQuery = action.LinkType.HasProperty("isPossible");
            if (!isQuery && !action.LinkType.HasProperty("setRelationship"))
                return Results.BadRequest(new ApiError("An action's type ends in .? (ask) or .! (write), such as is-a.? or is.!."));
            var links = uks.ApplyTestOrSetAction(action).Select(Readable).ToArray();
            if (!isQuery) sandbox.MarkChanged();
            return Results.Ok(new ActionResult(isQuery, links));
        }
    }

    /// <summary>A Thought in readable form: a link in bracket notation, a path (<c>@.^a1 REF</c>) by its label.</summary>
    internal static string Readable(Thought thought) => thought switch
    {
        Link link => $"[{Operand(link.From)}→{link.LinkType?.Label}→{Operand(link.To)}]",
        _ => Operand(thought),
    };

    private static string Operand(Thought? thought) => thought switch
    {
        null => "",
        Link link => Readable(link),
        _ when thought.HasProperty("followPath") => thought.Label,
        _ => thought.ToString(),
    };
}
