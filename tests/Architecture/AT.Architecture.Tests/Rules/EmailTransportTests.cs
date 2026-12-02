using System.Reflection;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Architecture.Tests.Fixtures;
using Microsoft.Extensions.Configuration;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class EmailTransportTests
{
    private const string _sendsNothing = "None";

    private static readonly Type[] _mailSenders =
    [
        typeof(IEmailSender),
        //#if (localAuth)
        typeof(IBackgroundEmailSender),
        //#endif
    ];

    [Fact]
    public void NoHostSetsTheTransportThatSendsNothing_WhileATypeTakesAMailSender()
    {
        string[] senders = TypesTakingAMailSender();
        string[] silenced = HostsOnTheTransportThatSendsNothing();

        (senders.Length == 0 || silenced.Length == 0).ShouldBeTrue(
            $"{string.Join(", ", silenced)} set Email:Transport to '{_sendsNothing}', whose sender fails every mail, " +
            $"while {string.Join(", ", senders)} take an {string.Join(" or an ", _mailSenders.Select(sender => sender.Name))}. " +
            "Set Email:Transport to a transport that sends, with its settings, as docs/features/email.md says.");
    }

    private static string[] TypesTakingAMailSender() =>
        [.. ArchitectureAssemblies.ApplicationLayer
            .Concat(ArchitectureAssemblies.AllInfrastructure)
            .Append(ArchitectureAssemblies.PresentationCore)
            .SelectMany(assembly => assembly.GetTypes())
            .Where(TakesAMailSender)
            .Select(type => type.FullName ?? type.Name)
            .Order(StringComparer.Ordinal)];

    private static bool TakesAMailSender(Type type) =>
        type.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
            .Any(constructor => constructor.GetParameters().Any(parameter => _mailSenders.Contains(parameter.ParameterType)));

    private static string[] HostsOnTheTransportThatSendsNothing() =>
        [.. ProjectReferenceGraph.Hosts
            .Select(host => Path.Combine(ProjectReferenceGraph.RepositoryRoot, Path.GetDirectoryName(host.RelativePath)!, "appsettings.json"))
            .Where(File.Exists)
            .Where(settings => string.Equals(TransportIn(settings), _sendsNothing, StringComparison.OrdinalIgnoreCase))
            .Select(RepositoryTree.Relative)
            .Order(StringComparer.Ordinal)];

    private static string? TransportIn(string settings) =>
        new ConfigurationBuilder()
            .AddJsonFile(settings, optional: false, reloadOnChange: false)
            .Build()["Email:Transport"]?.Trim();
}
