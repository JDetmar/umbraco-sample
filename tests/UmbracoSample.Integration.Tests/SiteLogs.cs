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
                        _lines.Append(line.Content).Append('\n');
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
    public Task<string> UntilAsync(string expected) =>
        WaitAsync(text => text.Contains(expected, StringComparison.Ordinal) ? text : null, $"\"{expected}\"");

    /// <summary>
    /// Waits until a single logged line satisfies <paramref name="match"/> and returns that line. Waiting on one line
    /// keeps a replayed log line from an earlier test from satisfying a wait meant for the current test's request.
    /// </summary>
    public Task<string> UntilLineAsync(Func<string, bool> match, string description) =>
        WaitAsync(text => text.Split('\n').FirstOrDefault(match), description);

    private async Task<string> WaitAsync(Func<string, string?> probe, string description)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        while (true)
        {
            var text = Text;
            if (probe(text) is { } matched)
            {
                return matched;
            }

            if (deadline.IsCancellationRequested)
            {
                var tail = string.Join('\n', text.Split('\n').TakeLast(8));
                throw new ShouldAssertException($"The site never logged {description} ({text.Length} characters captured). Last lines:\n{tail}");
            }

            await Task.Delay(250, CancellationToken.None);
        }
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
