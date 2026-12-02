using System.Reflection;
using AppTemplate.Architecture.Tests.Fixtures;
using Microsoft.EntityFrameworkCore;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class VersionedBulkUpdateTests
{
    private const string _versionConfiguration = "IsVersion";

    private static readonly string[] _bulkUpdates =
        [nameof(EntityFrameworkQueryableExtensions.ExecuteUpdate), nameof(EntityFrameworkQueryableExtensions.ExecuteUpdateAsync)];

    [Fact]
    public void NoBulkUpdate_TargetsAVersionedRecord()
    {
        var versioned = VersionedRecords();

        var offenders = ArchitectureAssemblies.AllInfrastructure
            .SelectMany(MethodCalls.In)
            .Select(call => (call.Caller, Target: BulkUpdateTarget(call.Callee)))
            .Where(call => call.Target is not null && versioned.Contains(call.Target.Name))
            .Select(call => $"{call.Caller.DeclaringType?.FullName} updates {call.Target!.Name}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        offenders.ShouldBeEmpty(
            "ExecuteUpdate writes past the change tracker, so it moves no version: where the version is a "
            + "counter the save pipeline stamps, a bulk update of a versioned record is a lost update that no "
            + "conflict reports. Load the aggregate and save it through the unit of work instead; a table "
            + "whose configuration does not call IsVersion keeps its bulk updates.");
    }

    [Fact]
    public void TheBulkUpdateRule_IsSensitive_AndSeesAVersionedRecordAndAnUpdateOfIt()
    {
        SourceSyntax.EntitiesWhoseConfigurationCalls(
            """
            internal sealed class SlotRecordConfiguration : IEntityTypeConfiguration<SlotRecord>
            {
                public void Configure(EntityTypeBuilder<SlotRecord> builder) =>
                    builder.Property(slot => slot.Version).IsVersion();
            }

            internal sealed class GymRecordConfiguration : IEntityTypeConfiguration<Models.GymRecord>
            {
                public void Configure(EntityTypeBuilder<Models.GymRecord> builder) => builder.HasKey(gym => gym.Id);
            }
            """,
            _versionConfiguration).ShouldBe(["SlotRecord"]);

        MethodCalls.In(typeof(VersionedBulkUpdateTests).Assembly)
            .Select(call => BulkUpdateTarget(call.Callee))
            .ShouldContain(typeof(UpdatedRow), "the scan has to see a bulk update compiled into an assembly");
    }

    internal static Task<int> RenameEveryRowAsync(IQueryable<UpdatedRow> rows) =>
        rows.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Name, "renamed"));

    private static Type? BulkUpdateTarget(MethodBase callee) =>
        callee is MethodInfo { IsGenericMethod: true } method
        && method.DeclaringType == typeof(EntityFrameworkQueryableExtensions)
        && _bulkUpdates.Contains(method.Name, StringComparer.Ordinal)
            ? method.GetGenericArguments()[0]
            : null;

    private static HashSet<string> VersionedRecords() =>
        RepositoryTree.SourceFiles(
                Path.Combine(ProjectReferenceGraph.RepositoryRoot, "src", "Infrastructure"),
                "*.cs",
                ["bin", "obj"])
            .SelectMany(file => SourceSyntax.EntitiesWhoseConfigurationCalls(File.ReadAllText(file), _versionConfiguration))
            .ToHashSet(StringComparer.Ordinal);

    internal sealed record UpdatedRow(string Name);
}
