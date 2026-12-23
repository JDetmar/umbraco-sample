using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Services;

namespace UmbracoSample.Hosting.Media;

/// <summary>Puts the video check in front of uploads on every host that references this library.</summary>
public sealed class VideoMediaComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        // Fails at startup if Umbraco stops registering the service this way, rather than running without the check.
        var umbraco = builder.Services.Last(service => service.ServiceType == typeof(ITemporaryFileService));
        var implementation = umbraco.ImplementationType
            ?? throw new InvalidOperationException("Umbraco no longer registers ITemporaryFileService by type, so video uploads cannot be checked (ADR 0039).");

        builder.Services.TryAddSingleton(TimeProvider.System);
        builder.Services.AddSingleton<VideoUploadCheck>();
        builder.Services.Replace(ServiceDescriptor.Describe(
            typeof(ITemporaryFileService),
            provider => ActivatorUtilities.CreateInstance<CheckedTemporaryFileService>(provider, (ITemporaryFileService)ActivatorUtilities.CreateInstance(provider, implementation)),
            umbraco.Lifetime));
        builder.Services.Configure<MvcOptions>(options => options.Filters.Add<VideoRefusalFilter>());
    }
}
