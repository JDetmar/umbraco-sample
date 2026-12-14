using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Web.Common.ApplicationBuilder;

namespace UmbracoSample.Governance;

/// <summary>Registers content governance (ADR 0018) in every host that references this library.</summary>
public sealed class GovernanceComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.Services.AddGovernanceOptions(builder.Config);
        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<PublishedTreeReader>();
        builder.Services.AddSingleton<OwnerDirectory>();
        builder.Services.AddSingleton<GovernanceEvaluator>();
        builder.AddNotificationHandler<Umbraco.Cms.Core.Notifications.ContentPublishedNotification, MissingOwnerWarning>();

        // The list (ADR 0033): mapped with Umbraco's own endpoints, so every host that takes this library serves it.
        builder.Services.AddSingleton<ExportAuthorization>();
        builder.Services.AddSingleton<GovernanceExportEndpoint>();
        builder.Services.Configure<UmbracoPipelineOptions>(options => options.AddFilter(new UmbracoPipelineFilter("Governance list")
        {
            Endpoints = app => app.UseEndpoints(endpoints => GovernanceExportEndpoint.Map(endpoints)),
        }));
    }
}
