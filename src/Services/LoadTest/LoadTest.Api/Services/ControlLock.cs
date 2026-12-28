namespace LoadTest.Api.Services;

/// <summary>Held while deciding whether a load test or a mode change may start, so two requests can't both be let through.</summary>
public sealed class ControlLock
{
    private readonly SemaphoreSlim _semaphore = new(1, 1);

    public async Task<T> RunAsync<T>(Func<Task<T>> action)
    {
        await _semaphore.WaitAsync();
        try
        {
            return await action();
        }
        finally
        {
            _semaphore.Release();
        }
    }
}
