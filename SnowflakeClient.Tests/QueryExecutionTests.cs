using Xunit;

namespace SnowflakeClient.Tests;

public sealed class QueryExecutionTests
{
    private static readonly TimeSpan TestTimeout = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task SuccessfulExecutionCanBeCancelledAfterCompletionWithoutThrowing()
    {
        var execution = new QueryExecution<int>(_ => Task.FromResult(42));

        Assert.Equal(42, await execution.Completion.WaitAsync(TestTimeout));
        await execution.CancelAsync();
        await execution.CancelAsync();
        Assert.False(execution.IsCancellationRequested);
    }

    [Fact]
    public async Task FailedExecutionPreservesTheOriginalExceptionAndCleansUp()
    {
        var failure = new InvalidOperationException("query failed");
        var execution = new QueryExecution<int>(_ => throw failure);

        var actual = await Assert.ThrowsAsync<InvalidOperationException>(
            () => execution.Completion.WaitAsync(TestTimeout));

        Assert.Same(failure, actual);
        await execution.CancelAsync();
    }

    [Fact]
    public async Task CancelReturnsBeforeBlockingCallbacksAndCompletionWaitsForTheirCleanup()
    {
        var started = NewSignal();
        var finishQuery = NewSignal();
        var providerFinished = NewSignal();
        var callbackEntered = NewSignal();
        using var releaseCallback = new ManualResetEventSlim();
        int callbackCount = 0;
        var execution = new QueryExecution<int>(async token =>
        {
            token.Register(() =>
            {
                Interlocked.Increment(ref callbackCount);
                callbackEntered.TrySetResult();
                releaseCallback.Wait();
            });
            started.TrySetResult();
            await finishQuery.Task;
            providerFinished.TrySetResult();
            return 42;
        });

        try
        {
            await started.Task.WaitAsync(TestTimeout);
            // Keep the caller's return separate from the task representing callback completion.
            Task<Task> invocation = Task.Factory.StartNew(
                () => execution.CancelAsync(), CancellationToken.None,
                TaskCreationOptions.DenyChildAttach, TaskScheduler.Default);
            Task cancellation = await invocation.WaitAsync(TestTimeout);
            await callbackEntered.Task.WaitAsync(TestTimeout);

            Assert.True(execution.IsCancellationRequested);
            Assert.False(cancellation.IsCompleted);
            Assert.Same(cancellation, execution.CancelAsync());
            Assert.Equal(1, Volatile.Read(ref callbackCount));

            finishQuery.TrySetResult();
            await providerFinished.Task.WaitAsync(TestTimeout);
            await Assert.ThrowsAsync<TimeoutException>(
                () => execution.Completion.WaitAsync(TimeSpan.FromMilliseconds(100)));
            releaseCallback.Set();

            await cancellation.WaitAsync(TestTimeout);
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => execution.Completion.WaitAsync(TestTimeout));
            await execution.CancelAsync();
        }
        finally
        {
            finishQuery.TrySetResult();
            releaseCallback.Set();
            await ObserveCompletionAsync(execution.Completion);
        }
    }

    [Fact]
    public async Task CancellationIsObservedEvenWhenTheProviderIgnoresTheToken()
    {
        var started = NewSignal();
        var finishQuery = NewSignal();
        var execution = new QueryExecution<int>(async _ =>
        {
            started.TrySetResult();
            await finishQuery.Task;
            return 42;
        });

        try
        {
            await started.Task.WaitAsync(TestTimeout);
            await execution.CancelAsync().WaitAsync(TestTimeout);
            finishQuery.TrySetResult();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => execution.Completion.WaitAsync(TestTimeout));
        }
        finally
        {
            finishQuery.TrySetResult();
            await ObserveCompletionAsync(execution.Completion);
        }
    }

    [Fact]
    public async Task CallbackFailureIsReportedAndDoesNotPreventCleanup()
    {
        var started = NewSignal();
        var finishQuery = NewSignal();
        var execution = new QueryExecution<int>(async token =>
        {
            token.Register(() => throw new InvalidOperationException("abort failed"));
            started.TrySetResult();
            await finishQuery.Task;
            return 42;
        });

        try
        {
            await started.Task.WaitAsync(TestTimeout);
            var failure = await Assert.ThrowsAsync<AggregateException>(
                () => execution.CancelAsync().WaitAsync(TestTimeout));
            Assert.Contains(failure.InnerExceptions, ex => ex.Message == "abort failed");
            finishQuery.TrySetResult();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => execution.Completion.WaitAsync(TestTimeout));
            await execution.CancelAsync();
        }
        finally
        {
            finishQuery.TrySetResult();
            await ObserveCompletionAsync(execution.Completion);
        }
    }

    [Fact]
    public async Task ProviderTimeoutIsNotClassifiedAsUserCancellation()
    {
        var execution = new QueryExecution<int>(_ => throw new OperationCanceledException("command timed out"));

        var failure = await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => execution.Completion.WaitAsync(TestTimeout));

        Assert.Equal("command timed out", failure.Message);
        Assert.False(execution.IsCancellationRequested);
        await execution.CancelAsync();
    }

    [Fact]
    public async Task NewExecutionHasIndependentCancellationState()
    {
        var started = NewSignal();
        var first = new QueryExecution<int>(async token =>
        {
            started.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            return 1;
        });
        await started.Task.WaitAsync(TestTimeout);
        await first.CancelAsync().WaitAsync(TestTimeout);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => first.Completion.WaitAsync(TestTimeout));

        var second = new QueryExecution<int>(_ => Task.FromResult(2));
        await first.CancelAsync();

        Assert.Equal(2, await second.Completion.WaitAsync(TestTimeout));
        Assert.False(second.IsCancellationRequested);
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private static async Task ObserveCompletionAsync(Task completion)
    {
        try
        {
            await completion.WaitAsync(TestTimeout);
        }
        catch (OperationCanceledException)
        {
            // Cancellation is expected; still ensure background callbacks finish before disposing test gates.
        }
    }
}
