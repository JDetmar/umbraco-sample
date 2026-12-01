using System.Collections.Concurrent;
using System.Collections.Immutable;
using Pulumi.Testing;

namespace UmbracoSample.Infra.Tests;

/// <summary>Pulumi mocks that record every declared resource's inputs, so tests assert on what would be sent to Azure without calling it.</summary>
internal sealed class RecordingMocks : IMocks
{
    public const string SubscriptionId = "00000000-0000-0000-0000-000000000001";
    public const string TenantId = "00000000-0000-0000-0000-000000000002";

    public const string VerificationId = "mock-verification-id";

    public ConcurrentBag<(string Type, string Name, ImmutableDictionary<string, object> Inputs)> Resources { get; } = [];

    /// <summary>The state scripts/certificate-state.sh reports for every managed certificate: absent until one exists.</summary>
    public string CertificateState { get; init; } = "absent";

    /// <summary>The subject each existing certificate was issued for, from its resource ID.</summary>
    public Func<string, string> CertificateSubject { get; init; } = _ => string.Empty;

    /// <summary>The commands the program ran through the command provider's run invoke, with their environment.</summary>
    public ConcurrentBag<(string Command, ImmutableDictionary<string, object> Environment)> Runs { get; } = [];

    public Task<(string? id, object state)> NewResourceAsync(MockResourceArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        Resources.Add((args.Type!, args.Name!, args.Inputs));

        var state = args.Inputs.ToBuilder();
        state.TryAdd("name", args.Name!);
        state.TryAdd("principalId", $"{args.Name}-principal");
        state.TryAdd("clientId", $"{args.Name}-client");
        state.TryAdd("customerId", $"{args.Name}-customer");
        state.TryAdd("fullyQualifiedDomainName", $"{args.Name}.database.example");
        state.TryAdd("latestRevisionFqdn", $"{args.Name}.example");
        state.TryAdd("connectionString", "InstrumentationKey=mock");
        if (args.Type == "azure-native:storage:StorageAccount")
        {
            state["primaryEndpoints"] = ImmutableDictionary<string, object>.Empty.Add("blob", $"https://{(args.Inputs.TryGetValue("accountName", out var account) ? account : args.Name)}.blob.core.windows.net/");
        }

        if (args.Type == "azure-native:app:ContainerApp")
        {
            // Azure returns the app's stable ingress hostname, distinct from each revision's.
            var configuration = (ImmutableDictionary<string, object>)args.Inputs["configuration"];
            var ingress = ((ImmutableDictionary<string, object>)configuration["ingress"]).SetItem("fqdn", $"{args.Name}.app.example");
            state["configuration"] = configuration.SetItem("ingress", ingress);
        }

        if (args.Type == "azure-native:app:ManagedEnvironment")
        {
            state["defaultDomain"] = "env.region.example";
            state["customDomainConfiguration"] = ImmutableDictionary<string, object>.Empty.Add("customDomainVerificationId", VerificationId);
        }

        if (args.Type == "azure-native:keyvault:Key")
        {
            // Key Vault returns the key's identifier; the private part never leaves the vault.
            state["keyUri"] = $"https://vault.example/keys/{args.Name}";
        }

        if (args.Type == "azure-native:keyvault:Secret")
        {
            // Key Vault returns the secret's URI, never its value, as resource state.
            state["properties"] = ImmutableDictionary<string, object>.Empty.Add("secretUri", $"https://vault.example/secrets/{args.Name}");
        }

        return Task.FromResult<(string?, object)>(($"/mock/{args.Type}/{args.Name}", state.ToImmutable()));
    }

    public Task<object> CallAsync(MockCallArgs args)
    {
        ArgumentNullException.ThrowIfNull(args);
        object result = args.Token switch
        {
            "azure-native:authorization:getClientConfig" => ImmutableDictionary<string, object>.Empty
                .Add("clientId", "mock-client")
                .Add("objectId", "mock-object")
                .Add("subscriptionId", SubscriptionId)
                .Add("tenantId", TenantId),
            "azure-native:operationalinsights:getSharedKeys" => ImmutableDictionary<string, object>.Empty
                .Add("primarySharedKey", "mock-shared-key"),
            "command:local:run" => RecordRun(args),
            _ => throw new InvalidOperationException($"Unexpected invoke {args.Token}."),
        };
        return Task.FromResult(result);
    }

    private ImmutableDictionary<string, object> RecordRun(MockCallArgs args)
    {
        var environment = args.Args.TryGetValue("environment", out var value) ? (ImmutableDictionary<string, object>)value : ImmutableDictionary<string, object>.Empty;
        Runs.Add(((string)args.Args["command"], environment));
        var stdout = CertificateState == "absent" ? "absent\n" : $"{CertificateState}\t{CertificateSubject((string)environment["CERTIFICATE_ID"])}\n";
        return args.Args.ToImmutableDictionary().SetItem("stdout", stdout).SetItem("stderr", string.Empty);
    }
}
