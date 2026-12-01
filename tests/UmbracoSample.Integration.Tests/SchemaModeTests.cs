using Aspire.Hosting.ApplicationModel;
using Shouldly;

namespace UmbracoSample.Integration.Tests;

/// <summary>
/// `make schema` (ADR 0025) only works if the AppHost gives the site uSync's Root folder mode with the lock lifted and
/// settings-only exports. A typo in a variable name would quietly make saves land as host overrides or nowhere, so the
/// app model is checked here without starting it.
/// </summary>
[Trait("Category", "Integration")]
public sealed class SchemaModeTests
{
    [Fact]
    public async Task Schema_mode_writes_saves_to_the_shared_folder()
    {
        var environment = await WebEnvironmentAsync(["UMBRACO_SAMPLE_SCHEMA_MODE=edit"]);

        environment.ShouldContainKeyAndValue("uSync__Settings__FolderMode", "Root");
        environment.ShouldContainKeyAndValue("uSync__Settings__LockRoot", "false");
        environment.ShouldContainKeyAndValue("uSync__Settings__ExportOnSave", "Settings");
    }

    [Fact]
    public async Task A_normal_run_keeps_the_shared_schema_locked()
    {
        var environment = await WebEnvironmentAsync([]);

        environment.Keys.Where(key => key.StartsWith("uSync__", StringComparison.Ordinal)).ShouldBeEmpty(
            "`make run` uses the site's own uSync settings, which lock the shared schema (ADR 0025).");
    }

    private static async Task<Dictionary<string, string>> WebEnvironmentAsync(string[] arguments)
    {
        using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.UmbracoSample_AppHost>(
            [.. arguments, "Parameters:umbraco-admin-password=unused-model-only"],
            deadline.Token);

        var web = builder.Resources.OfType<IResourceWithEnvironment>().Single(resource => resource.Name == "web");
        // Obsolete in favour of ExecutionConfigurationBuilder, which needs a built application; this reads the model alone.
#pragma warning disable CS0618
        return await web.GetEnvironmentVariableValuesAsync(DistributedApplicationOperation.Publish);
#pragma warning restore CS0618
    }
}
