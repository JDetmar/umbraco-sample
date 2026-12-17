using System.Text.RegularExpressions;
using Shouldly;

namespace UmbracoSample.Repository.Tests;

/// <summary>Rules over the integration tests' sources that a single run cannot show.</summary>
public sealed partial class IntegrationTestPolicyTests
{
    private const string Folder = "tests/UmbracoSample.Integration.Tests/";

    /// <summary>Where the admin's password and the governance sign-in are defined, not used.</summary>
    private static readonly string[] Definitions =
    [
        Folder + "SiteFixture.cs",
        Folder + "Governance/GovernanceSession.cs",
    ];

    /// <summary>
    /// The sites refuse concurrent logins, so an admin sign-in ends the admin's other sessions on that host. A test class
    /// that signs in as the admin outside the governance collection runs beside the ones inside it, and one of them fails
    /// now and then, in CI more than on a fast machine. So every class that reads the admin's password, or signs in through
    /// the governance session, joins that collection.
    /// </summary>
    [Fact]
    public void Every_test_that_signs_in_as_the_admin_runs_in_the_governance_collection()
    {
        var root = RepositoryRoot.Find().FullName;
        var signsIn = RepositoryRoot.TrackedFiles()
            .Where(path => path.StartsWith(Folder, StringComparison.Ordinal) && path.EndsWith(".cs", StringComparison.Ordinal))
            .Where(path => !Definitions.Contains(path, StringComparer.Ordinal))
            .Where(path => AdminSignIn().IsMatch(File.ReadAllText(Path.Join(root, path))))
            .ToList();

        signsIn.ShouldContain(Folder + "BackOfficeLinkTests.cs", "the check finds a direct admin sign-in");
        signsIn.ShouldContain(Folder + "Governance/SummaryTests.cs", "the check finds a sign-in through the governance session");
        signsIn
            .Where(path => !File.ReadAllText(Path.Join(root, path)).Contains("[Collection(GovernanceSequence.Name)]", StringComparison.Ordinal))
            .ShouldBeEmpty("these sign in as the admin outside the governance collection (GovernanceSequence)");
    }

    /// <summary>The admin's password, or the governance session's sign-in, which takes the fixture for it.</summary>
    [GeneratedRegex(@"\bAdminPassword\b|\bSignInAsync\(\s*site\.\w+\s*,\s*site\s*,")]
    private static partial Regex AdminSignIn();
}
