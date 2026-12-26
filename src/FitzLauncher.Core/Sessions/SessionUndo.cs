namespace FitzLauncher.Core.Sessions;

/// <summary>
/// What a game session has to put back. A step is added before (or as) the change is made; <see cref="RunAsync"/> runs them
/// newest first, exactly once, however the session ends. One failing step never stops the others: each has its own
/// restore record that the next start retries.
/// </summary>
public sealed class SessionUndo(Action<string>? log = null)
{
    private readonly Lock _lock = new();
    private readonly Stack<(string Name, Func<Task> Undo)> _steps = [];
    private Task? _run;

    public void Add(string name, Action undo) => Add(name, () => { undo(); return Task.CompletedTask; });

    public void Add(string name, Func<Task> undo)
    {
        lock (_lock)
        {
            if (_run is not null) throw new InvalidOperationException("The session is already being put back.");
            _steps.Push((name, undo));
        }
    }

    /// <summary>Puts everything back. Later calls get the same run, so waiting on any of them waits for the undo to finish.</summary>
    public Task RunAsync()
    {
        lock (_lock) return _run ??= Task.Run(RunStepsAsync);
    }

    private async Task RunStepsAsync()
    {
        while (_steps.TryPop(out var step))
        {
            try { await step.Undo().ConfigureAwait(false); }
            catch (Exception e) when (e is not OutOfMemoryException) { log?.Invoke($"Couldn't put back {step.Name}: {e.Message}"); }
        }
    }
}
