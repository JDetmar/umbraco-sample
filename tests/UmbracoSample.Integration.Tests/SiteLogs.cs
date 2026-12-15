using Aspire.Hosting;
using Aspire.Hosting.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// Collects the site's console logs from now on. The log stream only starts once someone watches, so the collector
/// must start before the requests it is meant to see.
/// </summary>
internal sealed class SiteLogs : IAsyncDisposable
{
    private readonly System.Text.StringBuilder _lines = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly Task _watching;

    public SiteLogs(SiteFixture site)
    {
        var watcher = site.App.Services.GetRequiredService<ResourceLoggerService>();
        var web = site.App.Services.GetRequiredService<DistributedApplicationModel>().Resources.Single(resource => resource.Name == "web");
        _watching = Task.Run(async () =>
        {
            // By resource, not by name: the stream is kept per running instance.
            await foreach (var batch in watcher.WatchAsync(web).WithCancellation(_stop.Token))
            {
                lock (_lines)
                {
                    foreach (var line in batch)
                    {
                        _lines.AppendLine(line.Content);
                    }
                }
            }
        });
    }

    public string Text
    {
        get
        {
            lock (_lines)
            {
                return _lines.ToString();
            }
        }
    }

    /// <summary>Waits until <paramref name="expected"/> appears, so an absent value is really absent.</summary>
    public async Task<string> UntilAsync(string expected)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (!Text.Contains(expected, StringComparison.Ordinal))
        {
            if (deadline.IsCancellationRequested)
            {
                var tail = string.Join('\n', Text.Split('\n').TakeLast(8));
                throw new ShouldAssertException($"The site never logged \"{expected}\" ({Text.Length} characters captured). Last lines:\n{tail}");
            }

            await Task.Delay(250, CancellationToken.None);
        }

        return Text;
    }

    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync();

        // Stopping cancels the watch, which is how it is meant to end; any other failure still surfaces.
        await _watching.ContinueWith(
            watching => watching.Exception is { } failure ? throw failure : Task.CompletedTask,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        _stop.Dispose();
    }
}
