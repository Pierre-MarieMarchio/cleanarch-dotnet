//#if (files && api)
using System.Globalization;
using System.Reflection;
//#endif
using System.Text.RegularExpressions;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class WebNginxTests
{
    private const string _fingerprint = @"-(?=[A-Za-z0-9_-]{0,7}[A-Z0-9])[A-Za-z0-9_-]{8}\.[a-z0-9]+$";

    private static readonly Regex _fingerprintPattern = new(
        "\"~?(?<pattern>[^\"]*\\{8\\}[^\"]*)\"",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    //#if (files && api)
    private static readonly Regex _apiLocation = new(
        @"location /api/ \{(?<body>[^}]*)\}",
        RegexOptions.CultureInvariant,
        TimeSpan.FromSeconds(1));

    private static readonly Regex _bodySize = new(
        @"^\s*client_max_body_size\s+(?<mebibytes>\d+)m;",
        RegexOptions.CultureInvariant | RegexOptions.Multiline,
        TimeSpan.FromSeconds(1));
    //#endif

    [Theory]
    [InlineData("assets/index-BWx3k_9a.js", true)]
    [InlineData("assets/index-a1-b2_c3.css", true)]
    [InlineData("main-3QJ7XKAB.js", true)]
    [InlineData("apple-touch-icon-180x180.png", false)]
    [InlineData("android-chrome-512x512.png", false)]
    [InlineData("site-logo-wordmark.svg", false)]
    [InlineData("index.html", false)]
    public void TheFingerprint_MatchesTheHashesViteAndAngularWrite_AndNoOtherName(string path, bool fingerprinted) =>
        Regex.IsMatch(path, _fingerprint, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1)).ShouldBe(
            fingerprinted,
            "Vite writes eight base64url characters and Angular eight capitals and digits; a file named by hand is never cached as immutable.");

    private static IEnumerable<string> Configurations()
    {
        string apps = Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Web", "apps");

        return Directory.Exists(apps) ? Directory.EnumerateFiles(apps, "nginx.conf", SearchOption.AllDirectories) : [];
    }

    [Fact]
    public void EveryConfiguration_NamesAFingerprintedFileWithTheSamePattern()
    {
        foreach (string file in Configurations())
        {
            var patterns = _fingerprintPattern.Matches(File.ReadAllText(file)).Select(match => match.Groups["pattern"].Value).ToList();

            patterns.Count.ShouldBe(2, $"{RepositoryTree.Relative(file)} writes the fingerprint pattern in its cache map and in the location that serves the file.");
            patterns.ShouldAllBe(
                pattern => pattern == _fingerprint,
                $"{RepositoryTree.Relative(file)} must write the fingerprint as {_fingerprint}: Vite's and the frameworks' hashes are base64url, which includes '-', and every app caches the same names as immutable.");
        }
    }
    //#if (files)
    //#if (api)

    [Fact]
    public void EveryApiLocation_AcceptsTheLargestBodyTheApiAccepts()
    {
        const long mebibyte = 1024 * 1024;

        long largestFile = ConstantOf(
            typeof(AppTemplate.Application.Features.Files.Configuration.Options.FilesOptions).Assembly.GetType("AppTemplate.Application.Features.Files.Configuration.Options.FilesOptionsValidator")!,
            "MaxApiUploadMaxBytes");
        long framing = ConstantOf(
            typeof(AppTemplate.Api.Features.Files.Controllers.FilesController).GetNestedType("ApiUploadBodyLimitAttribute", BindingFlags.NonPublic)!,
            "_framingBytes");
        long expected = (largestFile + framing + mebibyte - 1) / mebibyte;

        foreach (string file in Configurations())
        {
            var locations = _apiLocation.Matches(File.ReadAllText(file));

            locations.Count.ShouldBe(1, $"{RepositoryTree.Relative(file)} relays /api/ in one location.");

            var size = _bodySize.Match(locations[0].Groups["body"].Value);

            size.Success.ShouldBeTrue($"{RepositoryTree.Relative(file)} keeps nginx's 1 MiB body limit on /api/, so nginx answers an upload the API accepts with an HTML 413.");
            long.Parse(size.Groups["mebibytes"].Value, CultureInfo.InvariantCulture).ShouldBe(
                expected,
                $"{RepositoryTree.Relative(file)} must set client_max_body_size to the smallest whole number of MiB that covers FilesOptionsValidator.MaxApiUploadMaxBytes plus FilesController's _framingBytes: the API, not nginx, answers a refusal.");
        }
    }

    private static long ConstantOf(Type type, string name) =>
        (long)type.GetField(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static)!.GetRawConstantValue()!;
    //#endif
    /*#else
    [Fact]
    public void WithoutFiles_NoApiLocationSetsABodySize()
    {
        Configurations()
            .Where(file => File.ReadAllText(file).Contains("client_max_body_size", StringComparison.Ordinal))
            .Select(RepositoryTree.Relative)
            .ShouldBeEmpty("Only the Files module uploads through /api/: without it nginx keeps its default body limit.");
    }
    #endif*/
}
