using System.Security.Cryptography;
using CleanArch.Cli.Generators.RemoveFeature;
using Xunit;

namespace CleanArch.Cli.Tests.Generators;

public sealed class RemovedConsumerTests
{
    [Fact]
    public void RemovingTheLastConsumerOfAnEvent_NamesTheEvent_AndTheTwoWaysOut() => Expectations.Hold(RemovedLastConsumerCases);

    private const string _service = "src/Application/A.Application/Features/Reminders/Services/ReminderService.cs";

    private const string _accountConsumer = "src/Application/A.Application/Features/Reminders/Services/Consumers/AccountDeleted/DeleteRemindersOnAccountDeletedConsumer.cs";

    private static void RemovedLastConsumerCases(string scratch, Action<bool, string> expect)
    {
        string root = NewEventTests.NewTree(scratch);

        File.WriteAllText(Path.Combine(root, _service), "namespace Acme;\npublic sealed class ReminderService;\n");
        Directory.CreateDirectory(Path.Combine(root, Path.GetDirectoryName(_accountConsumer)!));
        File.WriteAllText(Path.Combine(root, _accountConsumer), "namespace Acme;\ninternal sealed class DeleteRemindersOnAccountDeletedConsumer : IDomainEventConsumer<UserAccountDeleted>;\n");
        Directory.CreateDirectory(Path.Combine(root, "src/Application/A.Application.Core/Common/Events"));
        File.WriteAllText(Path.Combine(root, "src/Application/A.Application.Core/Common/Events/UserAccountDeleted.cs"), "namespace Acme;\npublic sealed record UserAccountDeleted(Guid UserId);\n");

        foreach (string[] args in new[]
        {
            new[] { "Invoices", "InvoiceVoidedDomainEvent", "--consumer", "Reminders:CancelReminders" },
            ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders"],
        })
        {
            var added = NewEventTests.Invoke(root, args);

            expect(added.Code == 0, $"add event {string.Join(' ', args)} failed: {added.Error}");
        }

        string archive = Path.Combine(root, "src/Application/A.Application/Features/Files/Services/ArchiveOnInvoicePaidConsumer.cs");

        File.WriteAllText(archive, "namespace Acme;\ninternal sealed class ArchiveOnInvoicePaidConsumer : IDomainEventConsumer<Acme.Domain.Features.Invoices.Model.Events.InvoicePaidDomainEvent>;\n");
        Directory.CreateDirectory(Path.Combine(root, "src/Infrastructure/A.Infrastructure.Persistence"));
        File.WriteAllText(
            Path.Combine(root, "src/Infrastructure/A.Infrastructure.Persistence/AuditOnInvoiceVoidedConsumer.cs"),
            "namespace Acme;\ninternal sealed class AuditOnInvoiceVoidedConsumer : IDomainEventConsumer<InvoiceVoidedDomainEvent>;\n");

        string tests = Path.Combine(root, "tests/Application/A.Application.UnitTests/Features/Reminders");
        string[] owned = [_service, _accountConsumer, .. Directory.EnumerateFiles(tests, "*.cs", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(root, file).Replace('\\', '/'))];

        Directory.CreateDirectory(Path.Combine(root, ".feature-manifest"));
        File.WriteAllText(
            Path.Combine(root, ".feature-manifest/Reminders.json"),
            $"{{\n  \"schemaVersion\": 1,\n  \"generator\": \"Tools/NewFeature.cs\",\n  \"feature\": \"Reminders\",\n  \"type\": \"Reminder\",\n  \"files\": [\n    {string.Join(",\n    ", owned.Select(path => Entry(root, path)))}\n  ]\n}}\n");
        FakeGit.Commit(root);

        string report = Remove(root, "Reminders").Output;

        ExpectTheWaysOut(report, "The report", expect);

        var applied = Remove(root, "Reminders", "--apply");

        expect(applied.Code == 0, $"--apply refused the feature: {applied.Error}{applied.Output}");
        ExpectTheWaysOut(applied.Output, "--apply", expect);
    }

    private static void ExpectTheWaysOut(string report, string who, Action<bool, string> expect)
    {
        expect(report.Contains("lose their last consumer", StringComparison.Ordinal), $"{who} does not say an event loses its last consumer: {report}");
        expect(report.Contains("  InvoiceVoidedDomainEvent\n", StringComparison.Ordinal) || report.Contains("  InvoiceVoidedDomainEvent\r\n", StringComparison.Ordinal), $"{who} does not name the event left unconsumed: {report}");
        expect(!report.Contains("  InvoicePaidDomainEvent", StringComparison.Ordinal), $"{who} names an event another feature still consumes: {report}");
        expect(report.Contains("IDomainEventConsumer<TheEvent>", StringComparison.Ordinal), $"{who} does not offer a new consumer: {report}");
        expect(report.Contains("_deliberatelyUnconsumed", StringComparison.Ordinal), $"{who} does not offer the unconsumed list: {report}");
        expect(report.Contains("      [\"InvoiceVoidedDomainEvent\"] = \"<the reason nothing listens>\",", StringComparison.Ordinal), $"{who} does not give the entry to add to the unconsumed list: {report}");
        expect(!report.Contains("  UserAccountDeleted", StringComparison.Ordinal), $"{who} names an application event, which DomainEventTests does not check: {report}");
    }

    private static (int Code, string Output, string Error) Remove(string root, params string[] args) =>
        GeneratorRun.Invoke(RemoveFeatureCommand.Build(GeneratorRun.Project(root), _ => new FakeExecutor(_ => 0)), args);

    private static string Entry(string root, string path) =>
        $"{{ \"path\": \"{path}\", \"sha256\": \"{Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(Path.Combine(root, path))))}\" }}";
}
