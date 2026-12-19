using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Interfaces;

public interface ICurrentWorkspace
{
    /// <summary>The main workspace, or the branch the app is showing.</summary>
    Task<int> IdAsync();

    /// <summary>The same, or null when the owner hasn't created a workspace yet.</summary>
    Task<int?> FindIdAsync();

    /// <summary>The workspace that has the plan, also while a branch is shown.</summary>
    Task<int> MainIdAsync();

    /// <summary>Refuses with 402 unless this plan, or a higher one, is running.</summary>
    Task RequirePlanAsync(SubscriptionPlan least);
}
