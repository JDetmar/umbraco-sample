using Microsoft.Extensions.Configuration;
using Shouldly;
using Umbraco.Cms.Core.Configuration.Models;
using Umbraco.Extensions;

namespace UmbracoSample.Flagship.Tests.Security;

/// <summary>
/// Media is served from this site's origin, which the content security policy trusts as 'self'.
/// Pins the upload allowlist so an editor cannot upload a file the browser would run as script (DEV-007, ADR 0008).
/// </summary>
public sealed class UploadPolicyTests
{
    private static readonly ContentSettings[] Hosts = [Load("UmbracoSample.Flagship"), Load("UmbracoSample.MultiSite")];

    private static ContentSettings Load(string host)
    {
        var configuration = new ConfigurationBuilder()
            .AddJsonFile(Path.Join(Root(), "src", host, "appsettings.json"), optional: false)
            .Build();
        var settings = new ContentSettings();
        configuration.GetSection("Umbraco:CMS:Content").Bind(settings);
        return settings;
    }

    [Theory]
    [InlineData("jpg")]
    [InlineData("jpeg")]
    [InlineData("png")]
    [InlineData("webp")]
    [InlineData("pdf")]
    [InlineData("mp4")]
    public void Ordinary_media_can_be_uploaded(string extension) =>
        Hosts.ShouldAllBe(host => host.IsFileAllowedForUpload(extension));

    [Theory]
    [InlineData("js")]
    [InlineData("mjs")]
    [InlineData("html")]
    [InlineData("htm")]
    [InlineData("xhtml")]
    [InlineData("svg")]
    [InlineData("svgz")]
    [InlineData("xml")]
    [InlineData("css")]
    [InlineData("cshtml")]
    [InlineData("config")]
    [InlineData("JS")]
    [InlineData("exe")]
    [InlineData("txt")]
    [InlineData("webm")]
    [InlineData("mov")]
    [InlineData("m4v")]
    [InlineData("ogv")]
    public void Files_a_browser_could_run_or_the_site_has_no_check_for_are_refused(string extension) =>
        Hosts.ShouldAllBe(host => !host.IsFileAllowedForUpload(extension));

    [Fact]
    public void Uploads_are_an_allowlist_not_only_a_denylist() =>
        Hosts.ShouldAllBe(host => host.AllowedUploadedFileExtensions.Count > 0, "ES-026: an unknown extension must be refused by default.");

    [Fact]
    public void Both_hosts_have_the_same_policy()
    {
        Hosts[1].AllowedUploadedFileExtensions.ShouldBe(Hosts[0].AllowedUploadedFileExtensions, ignoreOrder: true);
        Hosts[1].DisallowedUploadedFileExtensions.ShouldBe(Hosts[0].DisallowedUploadedFileExtensions, ignoreOrder: true);
    }

    private static string Root()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Join(directory.FullName, "UmbracoSample.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("Could not find UmbracoSample.slnx above the test output.");
    }
}
