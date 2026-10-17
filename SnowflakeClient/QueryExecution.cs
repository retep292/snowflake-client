namespace SnowflakeClient;

internal sealed class QueryExecution<T>
{
    private readonly object sync = new();
    private readonly CancellationTokenSource cancellation = new();
    private readonly CancellationToken token;
    private Task? cancellationTask;
    private bool finished;

    public QueryExecution(Func<CancellationToken, Task<T>> execute)
    {
        token = cancellation.Token;
        // Always run the cleanup, even if Cancel is clicked before the worker starts.
        Completion = Task.Run(() => ExecuteAsync(execute));
    }

    public Task<T> Completion { get; }

    public bool IsCancellationRequested => token.IsCancellationRequested;

    public Task CancelAsync()
    {
        lock (sync)
        {
            if (finished)
            {
                return Task.CompletedTask;
            }

            // CancelAsync signals the token immediately and runs driver callbacks asynchronously.
            return cancellationTask ??= cancellation.CancelAsync();
        }
    }

    private async Task<T> ExecuteAsync(Func<CancellationToken, Task<T>> execute)
    {
        T result;
        try
        {
            token.ThrowIfCancellationRequested();
            result = await execute(token).ConfigureAwait(false);
        }
        finally
        {
            Task callbacks;
            lock (sync)
            {
                finished = true;
                callbacks = cancellationTask ?? Task.CompletedTask;
            }

            // The CancelAsync caller observes callback failures. Cleanup must still finish,
            // and the source must remain alive until all callbacks have returned.
            await callbacks.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            cancellation.Dispose();
        }

        // A provider may finish successfully after cancellation was requested.
        token.ThrowIfCancellationRequested();
        return result;
    }
}
