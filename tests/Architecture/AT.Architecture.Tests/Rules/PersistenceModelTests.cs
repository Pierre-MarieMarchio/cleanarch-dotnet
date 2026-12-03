using System.Reflection;
using AppTemplate.Architecture.Tests.Fixtures;
using AppTemplate.Domain.Core.Common.Abstractions;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class PersistenceModelTests
{
    [Fact]
    public void ARecordThatIsNotAuditable_DeclaresNoAuthorColumn()
    {
        var offenders = ArchitectureAssemblies.AllInfrastructure
            .SelectMany(assembly => assembly.GetTypes())
            .Where(type => type is { IsClass: true, IsAbstract: false } && type.Name.EndsWith("Record", StringComparison.Ordinal))
            .Where(type => !type.IsAssignableTo(typeof(IAuditable)))
            .SelectMany(type => type
                .GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic)
                .Where(property => property.Name.EndsWith("By", StringComparison.Ordinal))
                .Select(property => $"{type.Name}.{property.Name}"))
            .Order(StringComparer.Ordinal)
            .ToList();

        offenders.ShouldBeEmpty(
            "A record that is not IAuditable stores when it changed and never who changed it: for an "
            + "owner feature the author is the owner, already in OwnerId. These declare an author "
            + $"column outside the mechanism that stamps it: {string.Join(", ", offenders)}. Author "
            + "columns belong to IAuditable records, where the audit interceptor stamps them and the "
            + "sweep of deleted accounts can erase them.");
    }

    [Fact]
    public void EveryEntityTypeConfiguration_IsOneTheContextsScanApplies()
    {
        var declared = DeclaredConfigurationNames();
        var scanned = ScannedConfigurationNames();

        var invisible = declared.Except(scanned, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();

        invisible.ShouldBeEmpty(
            "AppDbContext applies the configurations of its assembly through "
            + "ApplyConfigurationsFromAssembly, which skips these: "
            + $"{string.Join(", ", invisible)}. A configuration the scan skips is inert: the build "
            + "stays green, and 'dotnet ef migrations add' produces a migration that omits the entity "
            + "as the model does. The failure arrives at the first query. Give it a "
            + "parameterless constructor and no open type parameter.");
    }

    private static HashSet<string> DeclaredConfigurationNames()
    {
        var names = ArchitectureAssemblies.Persistence
            .GetTypes()
            .Where(type => type is { IsClass: true, IsAbstract: false })
            .Where(IsConfiguration)
            .Select(type => type.Name)
            .ToHashSet(StringComparer.Ordinal);

        int onDisk = ConfigurationFilesOnDisk();

        names.Count.ShouldBe(
            onDisk,
            $"The assembly declares {names.Count} IEntityTypeConfiguration implementations and the "
            + $"persistence project holds {onDisk} files named for one. They disagree, so either "
            + "this discovery has stopped matching the convention or a file is named as a "
            + "configuration without being one, and the rule below would be guarding the wrong set.");

        return names;
    }

    private static int ConfigurationFilesOnDisk()
    {
        string module = ProjectReferenceGraph.RootOf(ProjectReferenceGraph.Project("AppTemplate.Infrastructure.Persistence"));

        Directory.Exists(module).ShouldBeTrue(
            $"'{module}' was not found, so this rule cannot count the files it compares against.");

        var files = Directory
            .EnumerateFiles(module, "*Configuration.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();

        files.ShouldNotBeEmpty(
            $"No file named '*Configuration.cs' was found under '{module}'. This walk is the floor "
            + "for the comparison above; finding nothing would let it pass over an empty set.");

        return files.Count;
    }

    private static HashSet<string> ScannedConfigurationNames()
    {
        var scanned = new HashSet<string>(StringComparer.Ordinal);

        new ModelBuilder().ApplyConfigurationsFromAssembly(
            ArchitectureAssemblies.Persistence,
            type =>
            {
                if (IsConfiguration(type))
                {
                    scanned.Add(type.Name);
                }

                return false;
            });

        return scanned;
    }

    private static bool IsConfiguration(Type type) =>
        type.GetInterfaces().Any(contract =>
            contract.IsGenericType && contract.GetGenericTypeDefinition() == typeof(IEntityTypeConfiguration<>));
}
