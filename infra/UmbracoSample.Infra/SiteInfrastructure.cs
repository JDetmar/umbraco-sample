using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Pulumi;
using Pulumi.AzureNative.App;
using Pulumi.AzureNative.App.Inputs;
using Pulumi.AzureNative.ApplicationInsights;
using Pulumi.AzureNative.ApplicationInsights.Inputs;
using Pulumi.AzureNative.Authorization;
using Pulumi.AzureNative.Consumption;
using Pulumi.AzureNative.Consumption.Inputs;
using Pulumi.AzureNative.KeyVault;
using Pulumi.AzureNative.KeyVault.Inputs;
using Pulumi.AzureNative.ManagedIdentity;
using Pulumi.AzureNative.Monitor;
using Pulumi.AzureNative.Monitor.Inputs;
using Pulumi.AzureNative.Network;
using Pulumi.AzureNative.Network.Inputs;
using Pulumi.AzureNative.OperationalInsights;
using Pulumi.AzureNative.OperationalInsights.Inputs;
using Pulumi.AzureNative.Resources;
using Pulumi.AzureNative.Sql;
using Pulumi.AzureNative.Sql.Inputs;
using Pulumi.AzureNative.Storage;
using Pulumi.AzureNative.Storage.Inputs;
using AppCustomDomainArgs = Pulumi.AzureNative.App.Inputs.CustomDomainArgs;
using AppSkuName = Pulumi.AzureNative.Sql.Inputs.SkuArgs;
using KeyVaultSecret = Pulumi.AzureNative.KeyVault.Secret;
using KeyVaultSecretArgs = Pulumi.AzureNative.KeyVault.SecretArgs;
using LocalCommand = Pulumi.Command.Local.Command;
using LocalCommandArgs = Pulumi.Command.Local.CommandArgs;
using ProbeType = Pulumi.AzureNative.App.Type;
using Run = Pulumi.Command.Local.Run;
using RunInvokeArgs = Pulumi.Command.Local.RunInvokeArgs;
using SqlPrincipalType = Pulumi.AzureNative.Sql.PrincipalType;
using SqlVirtualNetworkRule = Pulumi.AzureNative.Sql.VirtualNetworkRule;
using SqlVirtualNetworkRuleArgs = Pulumi.AzureNative.Sql.VirtualNetworkRuleArgs;
using StorageAccountArgs = Pulumi.AzureNative.Storage.StorageAccountArgs;
using StorageKind = Pulumi.AzureNative.Storage.Kind;
using StorageSkuArgs = Pulumi.AzureNative.Storage.Inputs.SkuArgs;
using StorageSkuName = Pulumi.AzureNative.Storage.SkuName;

namespace UmbracoSample.Infra;

/// <summary>
/// One environment of the site (ADR 0004, ADR 0010): Container Apps, Azure SQL serverless, Blob storage for media,
/// Key Vault, Log Analytics with Application Insights, one user-assigned identity, and a budget alert.
/// No resource uses a stored key or password: the site reaches SQL, storage and Key Vault with its managed identity.
/// </summary>
public sealed class SiteInfrastructure
{
    // Built-in role definition IDs (stable across tenants).
    public const string StorageBlobDataContributor = "ba92f5b4-2d11-453d-a403-e96b0029c9fe"; // gitleaks:allow public Azure built-in role ID
    public const string KeyVaultSecretsUser = "4633458b-17de-408a-b874-0445c86b69e6"; // gitleaks:allow public Azure built-in role ID
    public const string MonitoringMetricsPublisher = "3913510d-42f4-4e42-8a64-420c390055eb"; // gitleaks:allow public Azure built-in role ID
    public const string KeyVaultCryptoServiceEncryptionUser = "e147488a-f6f5-4113-8e2d-b22465e65bf6"; // gitleaks:allow public Azure built-in role ID

    /// <summary>The container and blob that hold the shared Data Protection key ring (ADR 0021).</summary>
    public const string KeyRingContainer = "dataprotection";
    public const string KeyRingBlob = "keys.xml";

    public SiteInfrastructure(SiteSettings settings, SiteSecrets secrets)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(secrets);
        settings.Validate();

        // Fail closed: the edge (Front Door with WAF and HSTS) is not declared yet, so a stack that needs it cannot deploy without it (DEV-010).
        if (settings.EnableEdge)
        {
            throw new NotSupportedException("enableEdge is true but the edge is not declared yet; see ADR 0010 and DEV-010.");
        }

        var name = $"{settings.SiteSlug}-{settings.Environment}";
        var tags = new InputMap<string>
        {
            ["application"] = settings.SiteSlug,
            ["environment"] = settings.Environment,
            ["managed-by"] = "pulumi",
        };

        var client = GetClientConfig.Invoke();
        var group = new ResourceGroup(name, new ResourceGroupArgs { Tags = tags });

        // Globally unique names are set explicitly: Pulumi's random auto-name suffix would push Key Vault and storage past
        // Azure's 24-character limits. A short hash of subscription, site and environment keeps them unique and stable.
        var suffix = client.Apply(c => Suffix(c.SubscriptionId, settings.Environment, settings.SiteSlug));

        var identity = new UserAssignedIdentity($"{name}-id", new UserAssignedIdentityArgs
        {
            ResourceGroupName = group.Name,
            ResourceName = $"{name}-id",
            Tags = tags,
        });

        // Telemetry: Log Analytics with a 30-day retention cap, and workspace-based Application Insights (OPS-01).
        var logs = new Workspace($"{name}-logs", new WorkspaceArgs
        {
            ResourceGroupName = group.Name,
            Sku = new WorkspaceSkuArgs { Name = WorkspaceSkuNameEnum.PerGB2018 },
            RetentionInDays = 30,
            // About 6 GB a month outside prod keeps logs inside the dev budget; prod gets 1 GB a day (ES-047).
            WorkspaceCapping = new WorkspaceCappingArgs { DailyQuotaGb = settings.Environment == "prod" ? 1 : 0.2 },
            Tags = tags,
        });

        var insights = new Component($"{name}-ai", new ComponentArgs
        {
            ResourceGroupName = group.Name,
            Kind = "web",
            ApplicationType = ApplicationType.Web,
            WorkspaceResourceId = logs.Id,
            DisableLocalAuth = true,
            Tags = tags,
        });

        // Media: Blob storage with no shared keys, no anonymous access and TLS 1.2 or later.
        var storage = new StorageAccount($"{name}-media", new StorageAccountArgs
        {
            ResourceGroupName = group.Name,
            AccountName = suffix.Apply(s => StorageAccountName(settings.Environment, s)),
            Kind = StorageKind.StorageV2,
            Sku = new StorageSkuArgs { Name = StorageSkuName.Standard_LRS },
            AllowBlobPublicAccess = false,
            AllowSharedKeyAccess = false,
            EnableHttpsTrafficOnly = true,
            MinimumTlsVersion = MinimumTlsVersion.TLS1_2,
            Tags = tags,
        });

        var media = new BlobContainer("media", new BlobContainerArgs
        {
            ResourceGroupName = group.Name,
            ContainerName = "media",
            AccountName = storage.Name,
            PublicAccess = PublicAccess.None,
        });

        // The shared Data Protection key ring (ADR 0021; threat model 0001, R3): one blob in a private container of the same
        // account, so every replica and revision reads the same keys. The keys inside are wrapped by the Key Vault key below.
        var keyRingContainer = new BlobContainer(KeyRingContainer, new BlobContainerArgs
        {
            ResourceGroupName = group.Name,
            ContainerName = KeyRingContainer,
            AccountName = storage.Name,
            PublicAccess = PublicAccess.None,
        });

        // Recovery (ES-031, OPS-05): soft delete keeps deleted or overwritten media, and deleted containers, for a
        // retention window. Soft delete covers overwrites too, so versioning (which keeps every version until a
        // lifecycle rule removes it) is not needed. Soft-deleted data is billed as storage until it expires. It does not
        // protect against deleting the storage account itself.
        var mediaRetentionDays = MediaRetentionDays(settings.Environment);
        _ = new BlobServiceProperties($"{name}-media-recovery", new BlobServicePropertiesArgs
        {
            ResourceGroupName = group.Name,
            AccountName = storage.Name,
            BlobServicesName = "default",
            DeleteRetentionPolicy = new DeleteRetentionPolicyArgs { Enabled = true, Days = mediaRetentionDays, AllowPermanentDelete = false },
            ContainerDeleteRetentionPolicy = new DeleteRetentionPolicyArgs { Enabled = true, Days = mediaRetentionDays },
        });

        // Secrets: RBAC-authorised Key Vault with purge protection.
        var vault = new Vault($"{name}-kv", new VaultArgs
        {
            ResourceGroupName = group.Name,
            VaultName = suffix.Apply(s => VaultName(settings.Environment, s)),
            Properties = new VaultPropertiesArgs
            {
                TenantId = client.Apply(c => c.TenantId),
                Sku = new Pulumi.AzureNative.KeyVault.Inputs.SkuArgs { Family = SkuFamily.A, Name = Pulumi.AzureNative.KeyVault.SkuName.Standard },
                EnableRbacAuthorization = true,
                EnablePurgeProtection = true,
                SoftDeleteRetentionInDays = 30,
            },
            Tags = tags,
        });

        // The key that wraps the Data Protection key ring. Created through Azure Resource Manager, so its private part never
        // leaves Key Vault and no data-plane right is needed to create it; the site may only wrap and unwrap with it.
        var keyRingKey = new Key("dataprotection", new KeyArgs
        {
            ResourceGroupName = group.Name,
            VaultName = vault.Name,
            KeyName = "dataprotection",
            Properties = new KeyPropertiesArgs { Kty = JsonWebKeyType.RSA, KeySize = 3072 },
            Tags = tags,
        });

        // Database: Entra-only authentication (no SQL logins), serverless with auto-pause outside prod. An owner Entra group
        // administers the server; the site identity is only a contained db_owner user in the Umbraco database, created
        // once after the first deploy (docs/infra-setup.md), so a compromised site cannot administer the server (ES-023).
        var sqlServer = new Server($"{name}-sql", new ServerArgs
        {
            ResourceGroupName = group.Name,
            ServerName = suffix.Apply(s => $"{name}-sql-{s}"),
            MinimalTlsVersion = "1.2",
            // Virtual network rules work through the public endpoint; only the apps subnet is admitted (ADR 0010).
            PublicNetworkAccess = ServerPublicNetworkAccessFlag.Enabled,
            Administrators = new ServerExternalAdministratorArgs
            {
                AdministratorType = AdministratorType.ActiveDirectory,
                AzureADOnlyAuthentication = true,
                Login = secrets.SqlAdminGroupName,
                Sid = secrets.SqlAdminGroupObjectId,
                TenantId = client.Apply(c => c.TenantId),
                PrincipalType = SqlPrincipalType.Group,
            },
            Tags = tags,
        });

        // Network: one VNet whose only subnet hosts the Container Apps environment. The subnet has the Microsoft.Sql
        // service endpoint, and SQL accepts connections from that subnet only: no IP firewall rules, no "allow Azure
        // services" (ADR 0010). Service endpoints cost nothing; private endpoints are the upgrade if needed.
        var network = new VirtualNetwork($"{name}-vnet", new Pulumi.AzureNative.Network.VirtualNetworkArgs
        {
            ResourceGroupName = group.Name,
            AddressSpace = new AddressSpaceArgs { AddressPrefixes = { "10.40.0.0/16" } },
            Tags = tags,
        });

        var appsSubnet = new Pulumi.AzureNative.Network.Subnet("apps", new Pulumi.AzureNative.Network.SubnetArgs
        {
            ResourceGroupName = group.Name,
            VirtualNetworkName = network.Name,
            AddressPrefix = "10.40.0.0/23",
            // Azure fills in the delegation's actions and type when it applies it. Declaring the same values makes code match
            // what a refresh reads; state converges on the next CD deploy (which runs up without refresh), after which the
            // daily drift check (dev-check.yml) sees no change. The delegation's id and etag are server-assigned and ignored.
            Delegations =
            {
                new DelegationArgs
                {
                    Name = "container-apps",
                    ServiceName = "Microsoft.App/environments",
                    Actions = { "Microsoft.Network/virtualNetworks/subnets/join/action" },
                    Type = "Microsoft.Network/virtualNetworks/subnets/delegations",
                },
            },
            ServiceEndpoints = { new ServiceEndpointPropertiesFormatArgs { Service = "Microsoft.Sql" } },
        }, new CustomResourceOptions { IgnoreChanges = { "delegations[*].id", "delegations[*].etag" } });

        var sqlNetworkRule = new SqlVirtualNetworkRule("apps-subnet", new SqlVirtualNetworkRuleArgs
        {
            ResourceGroupName = group.Name,
            ServerName = sqlServer.Name,
            VirtualNetworkSubnetId = appsSubnet.Id,
            IgnoreMissingVnetServiceEndpoint = false,
        });

        var databaseArgs = new DatabaseArgs
        {
            ResourceGroupName = group.Name,
            DatabaseName = "umbraco",
            ServerName = sqlServer.Name,
            Sku = new AppSkuName { Name = "GP_S_Gen5", Tier = "GeneralPurpose", Family = "Gen5", Capacity = 1 },
            MinCapacity = 0.5,
            AutoPauseDelay = settings.Environment == "prod" ? -1 : 60,
            Tags = tags,
        };

        // Outside prod, use Azure SQL's free monthly allowance, and bill compute past it rather than pause: a paused
        // database stops the site until the next month (ADR 0030). The 1 vCore maximum bounds the spend; the budget
        // alert only notifies (ES-047).
        if (settings.Environment != "prod")
        {
            databaseArgs.UseFreeLimit = true;
            databaseArgs.FreeLimitExhaustionBehavior = "BillOverUsage";
        }
        else
        {
            // A free-limit database keeps Azure's default max size, 32 GB, which is the storage the free offer covers
            // (Azure also refused a custom max size while it paused at the limit), so only prod caps it.
            databaseArgs.MaxSizeBytes = 5L * 1024 * 1024 * 1024;
        }

        var database = new Database("umbraco", databaseArgs);

        // The site identity gets exactly the data-plane roles it needs, scoped to the one resource each.
        _ = Grant("media-writer", storage.Id, StorageBlobDataContributor, identity, client);
        var secretsReader = Grant("secrets-reader", vault.Id, KeyVaultSecretsUser, identity, client);

        // Wrap and unwrap with the one key-ring key only: scoped to the key, not the vault.
        var keyRingWrapper = Grant("keyring-wrapper", keyRingKey.Id, KeyVaultCryptoServiceEncryptionUser, identity, client);

        // A new role assignment can take a few minutes to reach Key Vault; without this wait the app's first revision
        // can fail to read its secrets or its key ring. Runs only when an assignment is created or replaced.
        var secretAccessPropagated = new LocalCommand("wait-for-secret-access", new LocalCommandArgs
        {
            Create = "sleep 120",
            Triggers = Output.Tuple(secretsReader.Id, keyRingWrapper.Id).Apply(t => ImmutableArray.Create<object>(t.Item1, t.Item2)),
        }, new CustomResourceOptions { DependsOn = { secretsReader, keyRingWrapper } });
        _ = Grant("telemetry-writer", insights.Id, MonitoringMetricsPublisher, identity, client);

        // Secrets the site needs at first boot. Set by the owner per stack; stored in Key Vault; referenced, never copied,
        // by the container app (ES-024). The admin password lets the first boot install Umbraco unattended, so the public
        // installer is never reachable; the HMAC key signs image-processing URLs (DEV-004).
        var adminPassword = StoreSecret("umbraco-admin-password", vault, group, secrets.AdminPassword);
        var imagingKey = StoreSecret("umbraco-imaging-hmac-key", vault, group, secrets.ImagingHmacKey);

        var environment = new ManagedEnvironment($"{name}-env", new ManagedEnvironmentArgs
        {
            ResourceGroupName = group.Name,
            VnetConfiguration = new VnetConfigurationArgs { InfrastructureSubnetId = appsSubnet.Id, Internal = false },
            // TLS on every hop inside the environment, including ingress proxy to site (ES-025; closes DEV-013).
            PeerTrafficConfiguration = new ManagedEnvironmentPeerTrafficConfigurationArgs
            {
                Encryption = new ManagedEnvironmentEncryptionArgs { Enabled = true },
            },
            WorkloadProfiles = { new WorkloadProfileArgs { Name = "Consumption", WorkloadProfileType = "Consumption" } },
            // Logs go through Azure Monitor diagnostic settings, so no workspace shared key is read or stored (ES-024).
            AppLogsConfiguration = new AppLogsConfigurationArgs { Destination = "azure-monitor" },
            Tags = tags,
        });

        _ = new DiagnosticSetting("environment-logs", new DiagnosticSettingArgs
        {
            ResourceUri = environment.Id,
            WorkspaceId = logs.Id,
            Logs =
            {
                new DiagnosticsLogSettingsArgs { Category = "ContainerAppConsoleLogs", Enabled = true },
                new DiagnosticsLogSettingsArgs { Category = "ContainerAppSystemLogs", Enabled = true },
            },
        });

        // The site's contained database user. Azure has no API for database users, and SQL admits only the apps subnet,
        // so the SQL runs from a manual Container Apps job in this environment, using the tool shipped in the site image
        // (ADR 0017). The job has no identity: `up` starts it with a short-lived SQL token of the deployer, a member of
        // the SQL administrator group, and waits for it. No firewall rule is opened. Preview never runs it.
        var databaseUserJob = new Pulumi.AzureNative.App.Job($"{name}-db-user", new Pulumi.AzureNative.App.JobArgs
        {
            ResourceGroupName = group.Name,
            JobName = $"{name}-db-user",
            EnvironmentId = environment.Id,
            WorkloadProfileName = "Consumption",
            Configuration = new JobConfigurationArgs
            {
                TriggerType = Pulumi.AzureNative.App.TriggerType.Manual,
                ReplicaTimeout = 600,
                ReplicaRetryLimit = 0,
                ManualTriggerConfig = new JobConfigurationManualTriggerConfigArgs { Parallelism = 1, ReplicaCompletionCount = 1 },
            },
            Template = new JobTemplateArgs
            {
                // The definition holds no token; each start passes the full container with its token (the script).
                Containers =
                {
                    new ContainerArgs
                    {
                        Name = DatabaseUserContainer,
                        Image = settings.Image,
                        Command = { "dotnet", DatabaseUserEntryPoint },
                        Resources = new ContainerResourcesArgs { Cpu = 0.25, Memory = "0.5Gi" },
                    },
                },
            },
            Tags = tags,
        });

        var databaseUser = new LocalCommand("site-database-user", new LocalCommandArgs
        {
            Create = "bash scripts/run-database-user-job.sh",
            Environment =
            {
                ["JOB_ID"] = databaseUserJob.Id,
                ["SQL_SERVER_FQDN"] = sqlServer.FullyQualifiedDomainName,
                ["DATABASE"] = database.Name,
                ["SITE_IDENTITY_NAME"] = identity.Name,
                ["SITE_IDENTITY_CLIENT_ID"] = identity.ClientId,
            },
            // Runs again only if the database, the identity or the job is replaced. The script reads the job's current
            // image itself, so a new image digest on every deploy does not re-run it.
            Triggers = Output.Tuple(database.Id, identity.ClientId, databaseUserJob.Id).Apply(t => ImmutableArray.Create<object>(t.Item1, t.Item2, t.Item3)),
        }, new CustomResourceOptions { DependsOn = { database, sqlNetworkRule, databaseUserJob } });

        var siteSecrets = new InputList<Pulumi.AzureNative.App.Inputs.SecretArgs>
        {
            new Pulumi.AzureNative.App.Inputs.SecretArgs { Name = "umbraco-admin-password", KeyVaultUrl = adminPassword.Properties.Apply(p => p.SecretUri), Identity = identity.Id },
            new Pulumi.AzureNative.App.Inputs.SecretArgs { Name = "umbraco-imaging-hmac-key", KeyVaultUrl = imagingKey.Properties.Apply(p => p.SecretUri), Identity = identity.Id },
        };
        var siteEnv = new InputList<EnvironmentVarArgs>
        {
            new EnvironmentVarArgs { Name = "ASPNETCORE_ENVIRONMENT", Value = "Production" },
            new EnvironmentVarArgs { Name = "AZURE_CLIENT_ID", Value = identity.ClientId },
            new EnvironmentVarArgs
            {
                Name = "ConnectionStrings__umbracoDbDSN",
                Value = Output.Tuple(sqlServer.FullyQualifiedDomainName, database.Name, identity.ClientId).Apply(t =>
                    $"Server=tcp:{t.Item1},1433;Database={t.Item2};Authentication=Active Directory Managed Identity;User Id={t.Item3};Encrypt=True;Connect Timeout=60;Command Timeout=60;Connect Retry Count=3;Connect Retry Interval=10"),
            },
            new EnvironmentVarArgs { Name = "ConnectionStrings__umbracoDbDSN_ProviderName", Value = "Microsoft.Data.SqlClient" },
            new EnvironmentVarArgs { Name = "APPLICATIONINSIGHTS_CONNECTION_STRING", Value = insights.ConnectionString },
            // Media in Blob storage via the managed identity: the endpoint only, never a key (MediaStorage in the site).
            new EnvironmentVarArgs { Name = "Umbraco__Storage__AzureBlob__Media__ConnectionString", Value = storage.PrimaryEndpoints.Apply(e => e.Blob) },
            new EnvironmentVarArgs { Name = "Umbraco__Storage__AzureBlob__Media__ContainerName", Value = media.Name },
            // One Data Protection key ring for every replica and revision (ADR 0021): URIs only, never a key.
            new EnvironmentVarArgs
            {
                Name = "DataProtection__KeyRingBlobUri",
                Value = Output.Tuple(storage.PrimaryEndpoints.Apply(e => e.Blob), keyRingContainer.Name).Apply(t => $"{t.Item1.TrimEnd('/')}/{t.Item2}/{KeyRingBlob}"),
            },
            new EnvironmentVarArgs { Name = "DataProtection__KeyVaultKeyUri", Value = keyRingKey.KeyUri },
            // Umbraco's Production runtime mode refuses to boot without its public URL. With no edge, that is the
            // app's own ingress host, built from the environment's domain (the app cannot reference its own output).
            new EnvironmentVarArgs { Name = "Umbraco__CMS__WebRouting__UmbracoApplicationUrl", Value = environment.DefaultDomain.Apply(d => $"https://{AppFqdn($"{name}-web", d)}/") },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Unattended__InstallUnattended", Value = "true" },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Unattended__UpgradeUnattended", Value = "true" },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Unattended__UnattendedUserName", Value = "Site Admin" },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Unattended__UnattendedUserEmail", Value = secrets.AdminEmail },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Unattended__UnattendedUserPassword", SecretRef = "umbraco-admin-password" },
            new EnvironmentVarArgs { Name = "Umbraco__CMS__Imaging__HMACSecretKey", SecretRef = "umbraco-imaging-hmac-key" },
            // Dev imports the synthetic seed content shipped in the image (the home page; fixtures are
            // left out of the publish), at every start so a database created before this setting still
            // gets it. Every other environment imports settings only (CLAUDE.md, ES-027).
            new EnvironmentVarArgs { Name = "uSync__Settings__ImportAtStartup", Value = UsyncImportGroup(settings.Environment) },
        };
        // The site's theme is brand identity, chosen per stack at deploy time, never by editors (docs/themes.md).
        if (settings.Theme is { } theme)
        {
            siteEnv.Add(new EnvironmentVarArgs { Name = "Site__Themes__Default", Value = theme });
        }

        // The day content governance began here (ADR 0018): never-reviewed pages get first due dates spread across the cycle
        // that starts on it. Without it the site reports the missing decision and works out no due dates.
        if (settings.GovernanceStartDate is { } governanceStart)
        {
            siteEnv.Add(new EnvironmentVarArgs { Name = "Governance__StartDate", Value = governanceStart });
        }

        // Without an edge the app sits behind the Container Apps ingress alone, so every visitor arrives from the
        // ingress's address. The per-client rate limits, the lead form's and site search's, then count the client the
        // ingress appends to X-Forwarded-For (threat model 0002, T11). Every stack is without an edge today: the
        // constructor refuses enableEdge (DEV-010). When Front Door is declared, this setting must give way to the
        // Front Door ID for those stacks: behind Front Door that entry is the edge, and the site refuses to start with
        // both settings (EdgeOptions).
        siteEnv.Add(new EnvironmentVarArgs { Name = "Leads__Edge__TrustIngressForwardedFor", Value = "true" });

        if (settings.MapStub)
        {
            DeclareMapStub(name, settings, group, environment, vault, identity, client, secrets, tags, siteSecrets, siteEnv);
        }

        // Custom hostnames (ADR 0024): the app's own address stays, and each configured hostname is added to the app,
        // its host filter and its probes' Host header. Without hostnames, the app is exactly as before.
        var siteAppName = $"{name}-web";
        var appFqdn = environment.DefaultDomain.Apply(d => AppFqdn(siteAppName, d));
        var hostnameBinding = DeclareHostnames(name, settings, environment, appFqdn, siteEnv);
        var probeHost = settings.HostnameList.Count > 0 ? appFqdn : null;

        var site = new ContainerApp(siteAppName, new ContainerAppArgs
        {
            ResourceGroupName = group.Name,
            ContainerAppName = siteAppName,
            ManagedEnvironmentId = environment.Id,
            WorkloadProfileName = "Consumption",
            Identity = new Pulumi.AzureNative.App.Inputs.ManagedServiceIdentityArgs
            {
                Type = Pulumi.AzureNative.App.ManagedServiceIdentityType.UserAssigned,
                UserAssignedIdentities = { identity.Id },
            },
            Configuration = new ConfigurationArgs
            {
                // One active revision: each instance is the single Umbraco server and imports its uSync files at
                // startup, so an older revision left running could wake and roll the shared database back (ADR 0015).
                ActiveRevisionsMode = ActiveRevisionsMode.Single,
                Ingress = new IngressArgs
                {
                    External = true,
                    TargetPort = 8080,
                    AllowInsecure = false,
                    Transport = IngressTransportMethod.Auto,
                    // Left unset (null) without hostnames, so a stack without them sees no change.
                    CustomDomains = hostnameBinding.CustomDomains!,
                },
                Secrets = siteSecrets,
            },
            Template = new TemplateArgs
            {
                Containers =
                {
                    new ContainerArgs
                    {
                        Name = "web",
                        Image = settings.Image,
                        Resources = new ContainerResourcesArgs { Cpu = 1.0, Memory = "2Gi" },
                        Env = siteEnv,
                        Probes =
                        {
                            // A cold start may wait for a paused serverless database to resume: allow five minutes to boot.
                            new ContainerAppProbeArgs { Type = ProbeType.Startup, HttpGet = ProbeGet("/health/live", probeHost), PeriodSeconds = 10, FailureThreshold = 30 },
                            new ContainerAppProbeArgs { Type = ProbeType.Liveness, HttpGet = ProbeGet("/health/live", probeHost) },
                            new ContainerAppProbeArgs { Type = ProbeType.Readiness, HttpGet = ProbeGet("/health/ready", probeHost) },
                        },
                    },
                },
                Scale = new ScaleArgs { MinReplicas = settings.MinReplicas, MaxReplicas = settings.MaxReplicas },
            },
            Tags = tags,
        }, new CustomResourceOptions
        {
            // The first revision boots straight into the unattended install, so the network rule, the database and the
            // Key Vault grant must exist first. RBAC can still take minutes to propagate; see docs/infra-setup.md.
            // With hostnames, Azure checks each one's asuid record when it is added, so the records are checked first.
            DependsOn = hostnameBinding.RecordsChecked is { } recordsChecked
                ? new InputList<Pulumi.Resource> { secretsReader, keyRingWrapper, secretAccessPropagated, sqlNetworkRule, database, databaseUser, recordsChecked }
                : new InputList<Pulumi.Resource> { secretsReader, keyRingWrapper, secretAccessPropagated, sqlNetworkRule, database, databaseUser },
        });

        DeclareCertificates(name, settings, group, environment, site, siteAppName, tags);

        // ES-047: an alert before the money runs out, at 80% actual and 100% forecast spend.
        _ = new Budget($"{name}-budget", new BudgetArgs
        {
            Scope = group.Id,
            Amount = (double)settings.MonthlyBudget,
            Category = CategoryType.Cost,
            TimeGrain = TimeGrainType.Monthly,
            // Azure accepts a past start date only within the current month, so a new budget starts this month;
            // ignoreChanges keeps an existing budget from being rewritten every month.
            TimePeriod = new BudgetTimePeriodArgs { StartDate = BudgetStart(DateTime.UtcNow) },
            Notifications =
            {
                ["actual-80"] = new NotificationArgs { Enabled = true, Operator = OperatorType.GreaterThan, Threshold = 80, ContactEmails = { secrets.BudgetContactEmail } },
                ["forecast-100"] = new NotificationArgs { Enabled = true, Operator = OperatorType.GreaterThan, Threshold = 100, ThresholdType = ThresholdType.Forecasted, ContactEmails = { secrets.BudgetContactEmail } },
            },
        }, new CustomResourceOptions { IgnoreChanges = { "timePeriod" } });

        if (settings.UptimeTest)
        {
            DeclareUptimeAlert(name, settings, group, insights, site, secrets.BudgetContactEmail, tags);
        }

        Outputs = new Dictionary<string, object?>
        {
            ["resourceGroup"] = group.Name,
            // The app's stable hostname, not one revision's: traffic splitting applies to it.
            ["siteUrl"] = site.Configuration.Apply(c => $"https://{c?.Ingress?.Fqdn}"),
            ["siteIdentity"] = identity.Name,
            ["sqlServer"] = sqlServer.FullyQualifiedDomainName,
            ["mediaContainer"] = media.Name,
            ["keyVault"] = vault.Name,
            // For the weekly restore test (ADR 0019): the database it restores and the job that checks the copy.
            ["database"] = database.Name,
            ["databaseUserJob"] = databaseUserJob.Id,
            ["edgeEnabled"] = settings.EnableEdge.ToString(CultureInfo.InvariantCulture),
            // The image the last update deployed, so the daily drift check compares against what dev runs, not what
            // main published since (a pending, failed or skipped deploy is not drift).
            ["siteImage"] = settings.Image,
            // The value of each hostname's asuid TXT record (ADR 0024); make infra-dns-records prints the records with it.
            ["customDomainVerificationId"] = environment.CustomDomainConfiguration.Apply(c => c?.CustomDomainVerificationId ?? string.Empty),
        };
    }

    public IDictionary<string, object?> Outputs { get; }

    /// <summary>The Container Apps address of an app: its name under the environment's default domain.</summary>
    public static string AppFqdn(string appName, string defaultDomain) => $"{appName}.{defaultDomain}";

    /// <summary>The managed certificate for one hostname, named by the hostname's first label, never its domain.</summary>
    public static string CertificateName(string name, string hostname) => $"{name}-{SiteSettings.HostnameLabel(hostname)}";

    /// <summary>What the custom hostnames add to the site's app: its ingress domains, and the DNS check it waits for.</summary>
    private sealed record HostnameBinding(InputList<AppCustomDomainArgs>? CustomDomains, LocalCommand? RecordsChecked);

    private static ContainerAppProbeHttpGetArgs ProbeGet(string path, Output<string>? host)
    {
        var get = new ContainerAppProbeHttpGetArgs { Path = path, Port = 8080 };

        // The platform probes the container on its pod address. With hostnames, the host filter refuses any other Host,
        // so the probes name the app's own address, which the filter admits (ADR 0024).
        if (host is not null)
        {
            get.HttpHeaders.Add(new ContainerAppProbeHttpHeadersArgs { Name = "Host", Value = host });
        }

        return get;
    }

    /// <summary>
    /// ADR 0024, steps 2 to 5 of the order of binding. Step 2: before the app is changed, a check resolves each
    /// hostname's CNAME and asuid TXT record and stops the deploy, naming every record that is missing. Step 3: each
    /// hostname is on the app, with binding disabled until its certificate exists. A program cannot read its last
    /// deployment, so each run asks Azure whether the hostname's managed certificate has been issued: once it has, the
    /// app declares the binding itself (step 5 in every later deploy). Steps 4 and 5 on the first pass are in
    /// <see cref="DeclareCertificates"/>.
    /// </summary>
    private static HostnameBinding DeclareHostnames(string name, SiteSettings settings, ManagedEnvironment environment, Output<string> appFqdn, InputList<EnvironmentVarArgs> siteEnv)
    {
        var hostnames = settings.HostnameList;
        if (hostnames.Count == 0)
        {
            // Nothing is declared, so a stack without hostnames sees no change.
            return new HostnameBinding(null, null);
        }

        var domains = new InputList<AppCustomDomainArgs>();

        // Hostnames are kept out of committed files and resource names. Where cheap they are secret in state, but the
        // app's ingress holds them in clear: making that secret would hide siteUrl from CD. State is private, and the
        // hostnames are public once live (ADR 0024).
        var hostnameList = string.Join(' ', hostnames);
        var verificationId = environment.CustomDomainConfiguration.Apply(c => c?.CustomDomainVerificationId ?? string.Empty);
        var recordsChecked = new LocalCommand("check-dns-records", new LocalCommandArgs
        {
            Create = "bash scripts/check-dns-records.sh",
            Environment =
            {
                ["HOSTNAMES"] = Output.CreateSecret(hostnameList),
                ["CNAME_TARGET"] = appFqdn,
                ["VERIFICATION_ID"] = verificationId,
            },
            // Runs again when a hostname, the app's address or the verification ID changes.
            Triggers = Output.Tuple(Output.CreateSecret(hostnameList), appFqdn, verificationId).Apply(t => ImmutableArray.Create<object>(t.Item1, t.Item2, t.Item3)),
        }, new CustomResourceOptions { DependsOn = { environment } });

        foreach (var hostname in hostnames)
        {
            var certificateId = environment.Id.Apply(id => $"{id}/managedCertificates/{CertificateName(name, hostname)}");
            var issued = Run.Invoke(new RunInvokeArgs
            {
                Command = "bash scripts/certificate-state.sh",
                Environment = { ["CERTIFICATE_ID"] = certificateId },
            }).Apply(r => IsIssuedFor(r.Stdout ?? string.Empty, hostname));

            domains.Add(new AppCustomDomainArgs
            {
                Name = hostname,
                BindingType = issued.Apply(i => i ? "SniEnabled" : "Disabled"),
                CertificateId = Output.Tuple(issued, certificateId).Apply(t => t.Item1 ? t.Item2 : null!),
            });
        }

        // The host filter admits the hostnames and the app's own address, which Umbraco's application URL, the probes
        // and the deploy's smoke test use (ADR 0024; closes DEV-022 for this site). The host reads the hostnames to bind
        // them to its roots as Umbraco domains.
        siteEnv.Add(new EnvironmentVarArgs { Name = "AllowedHosts", Value = Output.CreateSecret(appFqdn.Apply(f => string.Join(';', hostnames.Append(f)))) });
        for (var i = 0; i < hostnames.Count; i++)
        {
            siteEnv.Add(new EnvironmentVarArgs { Name = $"Site__Hostnames__{i}", Value = Output.CreateSecret(hostnames[i]) });
        }

        return new HostnameBinding(domains, recordsChecked);
    }

    /// <summary>
    /// ADR 0024, steps 4 and 5: a free managed certificate per hostname, issued once the hostname is on the app and its
    /// CNAME points at the app, then bound to the hostname (SNI). The bind runs once per certificate, so the first deploy
    /// serves HTTPS on the hostname without a second pass; every later deploy declares the binding on the app itself.
    /// </summary>
    private static void DeclareCertificates(string name, SiteSettings settings, ResourceGroup group, ManagedEnvironment environment, ContainerApp site, string siteAppName, InputMap<string> tags)
    {
        // Each bind reads the app, changes its domains and writes it back, so they run one after another.
        LocalCommand? previousBind = null;
        foreach (var hostname in settings.HostnameList)
        {
            var certificateName = CertificateName(name, hostname);
            var certificate = new ManagedCertificate(certificateName, new ManagedCertificateArgs
            {
                ResourceGroupName = group.Name,
                EnvironmentName = environment.Name,
                ManagedCertificateName = certificateName,
                Properties = new ManagedCertificatePropertiesArgs
                {
                    SubjectName = Output.CreateSecret(hostname),
                    DomainControlValidation = ManagedCertificateDomainControlValidation.CNAME,
                },
                Tags = tags,
            }, new CustomResourceOptions
            {
                DependsOn = { site },
                // A new hostname with the same first label needs a new certificate under the same name: delete the
                // old one first. The app drops the old hostname in the same deploy, before this runs.
                ReplaceOnChanges = { "properties.subjectName" },
                DeleteBeforeReplace = true,
            });

            var bind = new LocalCommand($"bind-{SiteSettings.HostnameLabel(hostname)}", new LocalCommandArgs
            {
                Create = "bash scripts/bind-hostname.sh",
                Environment =
                {
                    ["RESOURCE_GROUP"] = group.Name,
                    ["APP_NAME"] = siteAppName,
                    ["ENVIRONMENT_NAME"] = environment.Name,
                    ["CUSTOM_HOSTNAME"] = Output.CreateSecret(hostname),
                    ["CERTIFICATE_ID"] = certificate.Id,
                },
                // Runs again when the certificate, its hostname or the app is replaced.
                Triggers = Output.Tuple(certificate.Id, Output.CreateSecret(hostname), site.Id).Apply(t => ImmutableArray.Create<object>(t.Item1, t.Item2, t.Item3)),
            }, new CustomResourceOptions { DependsOn = previousBind is null ? new InputList<Pulumi.Resource> { certificate } : new InputList<Pulumi.Resource> { certificate, previousBind } });
            previousBind = bind;
        }
    }

    /// <summary>
    /// Reads scripts/certificate-state.sh: a hostname is bound only to a certificate that is issued for that same
    /// hostname. A certificate left from an earlier hostname with the same label is not, so the app never declares
    /// a binding Azure would refuse.
    /// </summary>
    public static bool IsIssuedFor(string certificateState, string hostname)
    {
        ArgumentNullException.ThrowIfNull(certificateState);
        var fields = certificateState.Trim().Split('\t');
        return fields.Length == 2 && fields[0] == "Succeeded" && fields[1] == hostname;
    }

    /// <summary>Days that deleted or overwritten media can be recovered: 30 in prod, 7 elsewhere.</summary>
    public static int MediaRetentionDays(string environment) => environment == "prod" ? 30 : 7;

    /// <summary>
    /// OPS-03: a standard availability test of the site's health endpoint from three regions every 15 minutes, and an
    /// alert that emails the contact when two regions fail. Azure retries a failed probe before it counts.
    /// </summary>
    private static void DeclareUptimeAlert(string name, SiteSettings settings, ResourceGroup group, Component insights, ContainerApp site, Output<string> contact, InputMap<string> tags)
    {
        // The app's own hostname until the edge exists; when Front Door lands (DEV-010) the probe moves to its endpoint,
        // or it would bypass the WAF, or be refused once ingress admits only Front Door.
        var url = site.Configuration.Apply(c => $"https://{c?.Ingress?.Fqdn}/health/ready");

        // Azure links a test to its Application Insights resource only through this hidden-link tag.
        var testTags = Output.Tuple(insights.Id, tags.ToOutput()).Apply(t =>
            t.Item2.SetItem($"hidden-link:{t.Item1}", "Resource"));

        var test = new WebTest($"{name}-uptime", new WebTestArgs
        {
            ResourceGroupName = group.Name,
            Kind = WebTestKind.Standard,
            WebTestKind = WebTestKind.Standard,
            SyntheticMonitorId = $"{name}-uptime",
            WebTestName = $"{name}-uptime",
            Description = "Health endpoint from three regions (OPS-03).",
            Enabled = true,
            // Every 15 minutes: about $10 a month for three regions at list price, against about $30 at 5 minutes.
            Frequency = 900,
            Timeout = 60,
            RetryEnabled = true,
            Locations =
            {
                new WebTestGeolocationArgs { Location = "emea-gb-db3-azr" }, // UK South
                new WebTestGeolocationArgs { Location = "emea-nl-ams-azr" }, // West Europe
                new WebTestGeolocationArgs { Location = "us-va-ash-azr" }, // East US
            },
            Request = new WebTestPropertiesRequestArgs { RequestUrl = url, HttpVerb = "GET", FollowRedirects = false, ParseDependentRequests = false },
            ValidationRules = new WebTestPropertiesValidationRulesArgs { ExpectedHttpStatusCode = 200, SSLCheck = true, SSLCertRemainingLifetimeCheck = 7 },
            Tags = testTags,
        });

        var contacts = new ActionGroup($"{name}-alerts", new Pulumi.AzureNative.Monitor.ActionGroupArgs
        {
            ResourceGroupName = group.Name,
            Location = "global",
            GroupShortName = settings.Environment.Length <= 6 ? $"us-{settings.Environment}" : "us-alerts",
            Enabled = true,
            EmailReceivers = { new MicrosoftCommonEmailReceiverArgs { Name = "owner", EmailAddress = contact, UseCommonAlertSchema = true } },
            Tags = tags,
        });

        _ = new MetricAlert($"{name}-uptime-alert", new MetricAlertArgs
        {
            ResourceGroupName = group.Name,
            Location = "global",
            Description = "The site's health endpoint failed from two or more regions (OPS-03).",
            Severity = 1,
            Enabled = true,
            Scopes = { test.Id, insights.Id },
            EvaluationFrequency = "PT1M",
            WindowSize = "PT15M",
            AutoMitigate = true,
            Criteria = new WebtestLocationAvailabilityCriteriaArgs
            {
                OdataType = "Microsoft.Azure.Monitor.WebtestLocationAvailabilityCriteria",
                WebTestId = test.Id,
                ComponentId = insights.Id,
                FailedLocationCount = 2,
            },
            Actions = { new MetricAlertActionArgs { ActionGroupId = contacts.Id } },
            Tags = tags,
        });
    }

    /// <summary>
    /// Six hex characters from subscription, site and environment: unique enough for global names, stable across runs.
    /// The default site hashes as it did before slugs existed, so its storage, Key Vault and SQL server keep their names
    /// (ADR 0020); any other site's slug is part of the hash, so two sites in one subscription never collide.
    /// </summary>
    public static string Suffix(string subscriptionId, string environment, string siteSlug = SiteSettings.DefaultSiteSlug) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            siteSlug == SiteSettings.DefaultSiteSlug ? $"{subscriptionId}/{environment}" : $"{subscriptionId}/{siteSlug}/{environment}")))[..6];

    /// <summary>
    /// Storage account names are global: 3-24 lower-case letters and digits. The prefix is fixed for every site, because a
    /// slug would not fit; the suffix, which hashes the slug, keeps two sites apart (ADR 0020).
    /// </summary>
    public static string StorageAccountName(string environment, string suffix) => $"umbsample{environment}{suffix}";

    /// <summary>The database user job's container; the script that starts it sends the same name and command.</summary>
    public const string DatabaseUserContainer = "database-user";

    /// <summary>Where the Dockerfile publishes the database user tool inside the site image.</summary>
    public const string DatabaseUserEntryPoint = "/app/tools/database-user/UmbracoSample.Infra.DatabaseUser.dll";

    /// <summary>What uSync imports at startup: everything (schema and synthetic seed content) in dev only, settings elsewhere.</summary>
    public static string UsyncImportGroup(string environment) => environment == "dev" ? "All" : "Settings";

    /// <summary>The first day of the current month, UTC, in the form the budget API takes.</summary>
    public static string BudgetStart(DateTime utcNow) =>
        new DateTime(utcNow.Year, utcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc).ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    /// <summary>
    /// Key Vault names are global: 3-24 letters, digits and single hyphens, starting with a letter. Like the storage
    /// account, the prefix is the same for every site and the suffix tells sites apart (ADR 0020).
    /// </summary>
    public static string VaultName(string environment, string suffix) => $"umbs-{environment}-{suffix}";

    /// <summary>
    /// Dev only (ADR 0022): the MAP stub from the site image as an internal-only container app, and the lead form
    /// switched on against it. The stub keeps only idempotency keys and consent fields in memory and forwards nothing.
    /// Its rate limit keys on the address the ingress appends to X-Forwarded-For, as every site app without an edge does.
    /// </summary>
    private static void DeclareMapStub(
        string name,
        SiteSettings settings,
        ResourceGroup group,
        ManagedEnvironment environment,
        Vault vault,
        UserAssignedIdentity identity,
        Output<GetClientConfigResult> client,
        SiteSecrets secrets,
        InputMap<string> tags,
        InputList<Pulumi.AzureNative.App.Inputs.SecretArgs> siteSecrets,
        InputList<EnvironmentVarArgs> siteEnv)
    {

        var apiKey = StoreSecret(MapStubKeySecret, vault, group, secrets.ImagingHmacKey.Apply(MapStubApiKey));
        Pulumi.AzureNative.App.Inputs.SecretArgs KeyRef(UserAssignedIdentity reader) =>
            new() { Name = MapStubKeySecret, KeyVaultUrl = apiKey.Properties.Apply(p => p.SecretUri), Identity = reader.Id };
        var appName = $"{name}-map";

        // The stub has its own identity, which can read this one secret and nothing else: not the site's database,
        // media, key ring or other secrets (least privilege, ES-023).
        var stubIdentity = new UserAssignedIdentity($"{appName}-id", new UserAssignedIdentityArgs
        {
            ResourceGroupName = group.Name,
            ResourceName = $"{appName}-id",
            Tags = tags,
        });
        var stubKeyReader = Grant("map-stub-key-reader", apiKey.Id, KeyVaultSecretsUser, stubIdentity, client);
        var stubAccessPropagated = new LocalCommand("wait-for-map-stub-key-access", new LocalCommandArgs
        {
            Create = "sleep 120",
            Triggers = stubKeyReader.Id.Apply(id => ImmutableArray.Create<object>(id)),
        }, new CustomResourceOptions { DependsOn = { stubKeyReader } });

        _ = new ContainerApp(appName, new ContainerAppArgs
        {
            ResourceGroupName = group.Name,
            ContainerAppName = appName,
            ManagedEnvironmentId = environment.Id,
            WorkloadProfileName = "Consumption",
            Identity = new Pulumi.AzureNative.App.Inputs.ManagedServiceIdentityArgs
            {
                Type = Pulumi.AzureNative.App.ManagedServiceIdentityType.UserAssigned,
                UserAssignedIdentities = { stubIdentity.Id },
            },
            Configuration = new ConfigurationArgs
            {
                ActiveRevisionsMode = ActiveRevisionsMode.Single,
                // Reachable only from inside the environment; the deployed stub serves only its authenticated API.
                Ingress = new IngressArgs { External = false, TargetPort = 8080, AllowInsecure = false, Transport = IngressTransportMethod.Auto },
                Secrets = { KeyRef(stubIdentity) },
            },
            Template = new TemplateArgs
            {
                Containers =
                {
                    new ContainerArgs
                    {
                        Name = "map-stub",
                        Image = settings.Image,
                        Command = { "dotnet", "tools/map-stub/UmbracoSample.MapStub.dll" },
                        Resources = new ContainerResourcesArgs { Cpu = 0.25, Memory = "0.5Gi" },
                        Env =
                        {
                            new EnvironmentVarArgs { Name = "ASPNETCORE_HTTP_PORTS", Value = "8080" },
                            new EnvironmentVarArgs { Name = "MapStub__ApiKey", SecretRef = MapStubKeySecret },
                        },
                        Probes =
                        {
                            new ContainerAppProbeArgs { Type = ProbeType.Liveness, HttpGet = new ContainerAppProbeHttpGetArgs { Path = "/stub/health", Port = 8080 } },
                            new ContainerAppProbeArgs { Type = ProbeType.Readiness, HttpGet = new ContainerAppProbeHttpGetArgs { Path = "/stub/health", Port = 8080 } },
                        },
                    },
                },
                // One replica at most: the stub's store is in memory, so a second replica would not see the first's keys.
                // It scales to zero; the owner accepted that the first posts after idle can miss the site's MAP budget
                // while it starts (ADR 0022).
                Scale = new ScaleArgs { MinReplicas = 0, MaxReplicas = 1 },
            },
            Tags = tags,
        }, new CustomResourceOptions { DependsOn = { stubAccessPropagated } });

        siteSecrets.Add(KeyRef(identity));
        siteEnv.Add(new EnvironmentVarArgs { Name = "Leads__Enabled", Value = "true" });
        siteEnv.Add(new EnvironmentVarArgs { Name = "Leads__Map__BaseAddress", Value = environment.DefaultDomain.Apply(d => $"https://{appName}.internal.{d}/") });
        siteEnv.Add(new EnvironmentVarArgs { Name = "Leads__Map__ApiKey", SecretRef = MapStubKeySecret });
    }

    /// <summary>The Key Vault and container app secret that holds the MAP stub's API key.</summary>
    public const string MapStubKeySecret = "map-stub-api-key";

    /// <summary>
    /// The stub's API key, derived from the imaging key so there is no extra secret to set by hand. It only guards a
    /// stand-in that keeps nothing worth taking; see ADR 0022 for why that is enough and what replaces it for a real MAP.
    /// </summary>
    public static string MapStubApiKey(string imagingHmacKey) =>
        Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(imagingHmacKey), Encoding.UTF8.GetBytes(MapStubKeySecret)));

    private static KeyVaultSecret StoreSecret(string secretName, Vault vault, ResourceGroup group, Output<string> value) =>
        new(secretName, new KeyVaultSecretArgs
        {
            ResourceGroupName = group.Name,
            VaultName = vault.Name,
            SecretName = secretName,
            Properties = new SecretPropertiesArgs { Value = value },
        });

    private static RoleAssignment Grant(string name, Output<string> scope, string roleId, UserAssignedIdentity identity, Output<GetClientConfigResult> client) =>
        new(name, new RoleAssignmentArgs
        {
            Scope = scope,
            PrincipalId = identity.PrincipalId,
            PrincipalType = Pulumi.AzureNative.Authorization.PrincipalType.ServicePrincipal,
            RoleDefinitionId = client.Apply(c => $"/subscriptions/{c.SubscriptionId}/providers/Microsoft.Authorization/roleDefinitions/{roleId}"),
        });
}
