using System.Collections.Concurrent;

namespace CoWorkingSpace.Api.Features.Services;

/// <summary>
/// Lets one request at a time through per workspace, so that what it looked
/// at can't change before it has saved. Kept in memory: the API runs as one
/// process.
/// </summary>
public sealed class SavesInTurn
{
    readonly ConcurrentDictionary<int, SemaphoreSlim> _turns = new();

    /// <summary>Waits for the workspace's turn. Dispose the result to pass it on.</summary>
    public async Task<IDisposable> EnterAsync(int workspaceId, CancellationToken ct)
    {
        var turn = _turns.GetOrAdd(workspaceId, _ => new SemaphoreSlim(1, 1));
        await turn.WaitAsync(ct);
        return new Turn(turn);
    }

    sealed class Turn(SemaphoreSlim turn) : IDisposable
    {
        public void Dispose() => turn.Release();
    }
}
