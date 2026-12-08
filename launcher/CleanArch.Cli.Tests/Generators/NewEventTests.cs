using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CleanArch.Cli.Generators.AddEvent;
using CleanArch.Cli.Generators.Shared;
using Xunit;
using static CleanArch.Cli.Generators.Shared.SourceText;

namespace CleanArch.Cli.Tests.Generators;

public sealed partial class NewEventTests
{
    [Fact]
    public void Parser() => Expectations.Hold(ParserCases);

    [Fact]
    public void Field() => Expectations.Hold(FieldCases);

    [Fact]
    public void Consumed() => Expectations.Hold(ConsumedCases);

    [Fact]
    public void Unconsumed() => Expectations.Hold(UnconsumedCases);

    [Fact]
    public void AConsumer_ReleasesThePortsItTakes() => Expectations.Hold(AwaitedPortCases);

    private static void AwaitedPortCases(string scratch, Action<bool, string> expect)
    {
        string unconsumed = NewTree(scratch);

        AwaitedPortList.Put(unconsumed, "IUnitOfWork", "IEmailSender");
        expect(Invoke(unconsumed, "Invoices", "InvoiceVoidedDomainEvent", "--unconsumed", "Nothing reacts yet").Code == 0, "The unconsumed event was refused.");
        expect(AwaitedPortList.In(unconsumed).SequenceEqual(["IUnitOfWork", "IEmailSender"]), "An event nobody consumes released a port.");

        string consumed = NewTree(scratch);

        AwaitedPortList.Put(consumed, "IUnitOfWork", "IEmailSender");
        expect(Invoke(consumed, "Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders").Code == 0, "The consumed event was refused.");
        expect(
            AwaitedPortList.In(consumed).SequenceEqual(["IEmailSender"]),
            $"A consumer that takes the unit of work left the awaited list as {string.Join(", ", AwaitedPortList.In(consumed))}.");
        expect(
            File.ReadAllText(Path.Combine(consumed, ".feature-manifest/Invoices.json")).Contains(AwaitedPortList.Rules, StringComparison.Ordinal),
            "The manifest of Invoices does not record the edit of the awaited list, so remove feature could not undo it.");
    }

    [Fact]
    public void Anchor() => Expectations.Hold(AnchorCases);

    [Fact]
    public void Tree() => Expectations.Hold(TreeCases);

    [Fact]
    public void Rollback() => Expectations.Hold(RollbackCases);

    [Fact]
    public void Output() => Expectations.Hold(OutputCases);

    [Fact]
    public void EveryTemplateIsWritten() => Expectations.Hold(EveryTemplateIsWrittenCases);

    private const string _module = "src/Application/A.Application/ApplicationModule.cs";

    private const string _list = "tests/Architecture/A.Architecture.Tests/Rules/DomainEventTests.cs";

    internal static string NewTree(string scratch)
    {
        string root = Path.Combine(scratch, Guid.CreateVersion7().ToString("N"));

        void Put(string relative, string content, bool bom = true)
        {
            string full = Path.Combine(root, relative);

            Directory.CreateDirectory(Path.GetDirectoryName(full)!);
            File.WriteAllBytes(full, [.. bom ? Encoding.UTF8.GetPreamble() : [], .. Encoding.UTF8.GetBytes(content)]);
        }

        Put("cleanarch.json", "{\n  \"name\": \"Acme\"\n}\n", bom: false);
        Put("src/Domain/A.Domain/Features/Invoices/Repositories/IInvoiceRepository.cs", "public interface IInvoiceRepository;\n");
        Put("src/Domain/A.Domain/Features/Parcels/Repositories/IParcelRepository.cs", "public interface IParcelRepository;\n");
        Put("src/Domain/A.Domain/Features/Parcels/Repositories/ICourierRepository.cs", "public interface ICourierRepository;\n");
        Put("src/Domain/A.Domain/Features/Invoices/Model/Events/InvoiceIssuedDomainEvent.cs", "public sealed record InvoiceIssuedDomainEvent(Guid InvoiceId, DateTimeOffset OccurredOn) : IDomainEvent;\n");
        Directory.CreateDirectory(Path.Combine(root, "src/Domain/A.Domain/Features/Notes/Model"));
        Directory.CreateDirectory(Path.Combine(root, "src/Application/A.Application/Features/Reminders/Services"));
        Directory.CreateDirectory(Path.Combine(root, "src/Application/A.Application/Features/Files/Services"));
        Directory.CreateDirectory(Path.Combine(root, "tests/Domain/A.Domain.UnitTests"));
        Directory.CreateDirectory(Path.Combine(root, "tests/Application/A.Application.UnitTests"));

        Put(
            _module,
            """
            using Acme.Application.Core;
            using Microsoft.Extensions.Configuration;
            using Microsoft.Extensions.DependencyInjection;

            namespace Acme.Application;

            public static class ApplicationModule
            {
                public static IServiceCollection AddApplicationModule(this IServiceCollection services, IConfiguration configuration)
                {
                    ArgumentNullException.ThrowIfNull(services);
                    ArgumentNullException.ThrowIfNull(configuration);

                    return services.AddFeatureServices(typeof(ApplicationModule).Assembly);
                }
            }

            """);
        Put(_list, "public sealed class DomainEventTests\n{\n    private static readonly Dictionary<string, string> _deliberatelyUnconsumed = new(StringComparer.Ordinal)\n    {\n        [\"InvoiceIssuedDomainEvent\"] = \"Issuing has no reaction\",\n    };\n\n    [Fact]\n    public void Something()\n    {\n    }\n}\n");
        Put(".feature-manifest/Invoices.json", "{\n  \"feature\": \"Invoices\",\n  \"files\": []\n}\n", bom: false);

        return root;
    }

    internal static (int Code, string Output, string Error) Invoke(string root, params string[] args) =>
        GeneratorRun.Invoke(AddEventCommand.Build(GeneratorRun.Project(root), _ => new FakeExecutor(_ => 0)), args);

    private static void RecordedEditsUndo(string root, Dictionary<string, string> before, Action<bool, string> expect)
    {
        var after = Snapshot(root);
        string[] edited = [.. before.Keys.Where(path => after.TryGetValue(path, out string? hash) && hash != before[path] && path != ".feature-manifest/Invoices.json").Order(StringComparer.Ordinal)];

        using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, ".feature-manifest/Invoices.json")));
        var edits = document.RootElement.TryGetProperty("edits", out var recorded) ? recorded.EnumerateArray().ToList() : [];

        expect(
            edited.Length > 0 && edited.SequenceEqual(edits.Select(edit => edit.GetProperty("path").GetString()!).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)),
            $"The manifest does not record an edit in each file the run edited, and in those alone, so remove-feature could not undo them: {string.Join(", ", edited)}");

        foreach (string path in edited)
        {
            UndoEditsOf(root, path, edits, before[path], expect);
        }
    }

    private static int IndexOfEdit(List<string> lines, string anchor, bool preceding, string[] added) =>
        Enumerable.Range(0, lines.Count).FirstOrDefault(
            index => lines[index] == anchor
                && (preceding
                    ? index >= added.Length && lines.Skip(index - added.Length).Take(added.Length).SequenceEqual(added)
                    : lines.Skip(index + 1).Take(added.Length).SequenceEqual(added)),
            -1);

    private static void UndoEditsOf(string root, string path, List<JsonElement> edits, string original, Action<bool, string> expect)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(root, path));
        bool bom = bytes is [0xEF, 0xBB, 0xBF, ..];
        List<string> lines = [.. Encoding.UTF8.GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0)).Split('\n')];

        foreach (var edit in edits.Where(edit => edit.GetProperty("path").GetString() == path).Reverse())
        {
            string anchor = edit.GetProperty("anchor").GetString()!;
            bool preceding = edit.GetProperty("position").GetString() == "before";
            string[] added = [.. edit.GetProperty("lines").EnumerateArray().Select(line => line.GetString()!)];
            string[] replaced = edit.TryGetProperty("replaced", out var was) ? [.. was.EnumerateArray().Select(line => line.GetString()!)] : [];
            int at = IndexOfEdit(lines, anchor, preceding, added);

            expect(at >= 0, $"The manifest records lines {(preceding ? "before" : "after")} '{anchor}' in {path} that are not there.");

            if (at >= 0)
            {
                int start = preceding ? at - added.Length : at + 1;

                lines.RemoveRange(start, added.Length);
                lines.InsertRange(start, replaced);
            }
        }

        byte[] undone = [.. bom ? Encoding.UTF8.Preamble : [], .. Encoding.UTF8.GetBytes(string.Join('\n', lines))];

        expect(
            Convert.ToHexStringLower(SHA256.HashData(undone)) == original,
            $"Undoing the edits the manifest records in {path} does not give back the file as it was.");
    }

    private static Dictionary<string, string> Snapshot(string root) =>
        Directory.EnumerateFileSystemEntries(root, "*", SearchOption.AllDirectories)
            .ToDictionary(
                path => Path.GetRelativePath(root, path).Replace('\\', '/'),
                path => File.Exists(path) ? Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path))) : "<directory>",
                StringComparer.Ordinal);

    private static bool Same(Dictionary<string, string> before, Dictionary<string, string> after) =>
        before.Count == after.Count && before.All(pair => after.TryGetValue(pair.Key, out string? hash) && hash == pair.Value);

    private static void ExpectRefusal(string root, string[] args, string fragment, Action<bool, string> expect)
    {
        var before = Snapshot(root);
        var result = Invoke(root, args);
        string label = string.Join(' ', args);

        expect(result.Code == 1, $"[{label}] exited {result.Code}, not 1.");
        expect(result.Error.Contains(fragment, StringComparison.Ordinal), $"[{label}] did not say '{fragment}': {result.Error.Split('\n')[0]}");
        expect(result.Error.Contains("Nothing was written.", StringComparison.Ordinal), $"[{label}] did not say nothing was written.");
        expect(Same(before, Snapshot(root)), $"[{label}] changed the tree.");
    }

    private static string Read(string root, string relative) =>
        File.Exists(Path.Combine(root, relative)) ? Decode(File.ReadAllBytes(Path.Combine(root, relative))) : string.Empty;

    private static void ParserCases(string scratch, Action<bool, string> expect)
    {
        string root = NewTree(scratch);
        string[] consumed = ["--consumer", "Reminders:CancelReminders"];

        (string[] Args, string Fragment)[] refusals =
        [
            (["Invoices", "InvoicePaidDomainEvent"], "Say who listens"),
            (["Invoices", "InvoicePaidDomainEvent", .. consumed, "--unconsumed", "Nobody reacts for now"], "exclude each other"),
            (["invoices", "InvoicePaidDomainEvent", .. consumed], "is not a feature folder"),
            (["Invoices", "invoicePaid", .. consumed], "is not an event name"),
            (["Invoices", "InvoicePaid", .. consumed], "does not end in DomainEvent"),
            (["Invoices", "DomainEvent", .. consumed], "does not end in DomainEvent after a name of its own"),
            (["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders"], "is not written <Features>:<Reaction>"),
            (["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:cancel"], "is not written <Features>:<Reaction>"),
            (["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelConsumer"], "without 'Consumer'"),
            (["Invoices", "InvoicePaidDomainEvent", "--consumer", "Gadgets:Cancel"], "No feature called Gadgets"),
            (["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "no"], "one line of 8 to 120"),
            (["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "no one \"reacts\" yet"], "nor '\\' in it"),
            (["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "no one reacts \\ yet"], "nor '\\' in it"),
            (["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "no one reacts\nyet"], "one line of 8 to 120"),
            (["Invoices", "InvoiceIssuedDomainEvent", .. consumed], "already exists"),
            (["Memos", "MemoPinnedDomainEvent", .. consumed, "--fields", "MemoId:Guid"], "service over a store"),
            (["Parcels", "ParcelSentDomainEvent", .. consumed], "--fields is needed"),
            (["Invoices", new string('A', 61) + "DomainEvent", .. consumed], "longer than 60"),
        ];

        foreach (var (args, fragment) in refusals)
        {
            ExpectRefusal(root, args, fragment, expect);
        }

        var several = Invoke(root, "invoices", "paid", "--fields", "x:nope, ,Y");

        expect(several.Error.Split('\n').Count(line => line.StartsWith("error:", StringComparison.Ordinal)) >= 3, "Several mistakes in one command were not all reported.");
    }

    private static void FieldCases(string scratch, Action<bool, string> expect)
    {
        string root = NewTree(scratch);
        string[] unconsumed = ["--unconsumed", "Nothing reacts to it yet"];

        (string Fields, string Fragment)[] refused =
        [
            ("InvoiceId", "expected ':' after the field name 'InvoiceId'"),
            ("InvoiceId:Guid:x", "expected a comma before the next field"),
            ("invoiceId:Guid", "is not a field name"),
            ("OccurredOn:DateTimeOffset", "a member the event declares itself"),
            ("ToString:string", "a member the event declares itself"),
            ("InvoicePaidDomainEvent:Guid", "the event's own name"),
            ("Class:string", "becomes 'class' once its first letter is lowered"),
            ("InvoiceId:Guid, invoiceid:int", "is not a field name"),
            ("InvoiceId:Guid, InvoiceID:int", "the same name but for its case"),
            ("Items:List<string>", "expected a type, one of Guid, string, int, long, bool, decimal, DateOnly, DateTimeOffset"),
            ("Amount:double", "double is not a field type: it is not exact, and the providers store it differently. Use decimal."),
            ("Rate:float", "Use decimal."),
            ("Initial:char", "char is not a field type. Use string."),
            ("Total:ulong", "Use long or decimal."),
            ("Kind:enum", "Carry a string, whose values the aggregate checks."),
            ("At:DateTime", "Use DateTimeOffset"),
            ("Notes:text", "text is not a type of an event"),
            ("Reason:string(40)", "takes no length or precision"),
            ("Amount:decimal(9,2)", "takes no length or precision"),
            ("Reason:string?", "takes no missing value"),
            ("Amount:decimal>=0", "takes no bound"),
            ("InvoiceId:Guid,", "expected a field name"),
            ("", "--fields is empty"),
        ];

        foreach (var (fields, fragment) in refused)
        {
            ExpectRefusal(root, ["Invoices", "InvoicePaidDomainEvent", .. unconsumed, "--fields", fields], fragment, expect);
        }

        string many = string.Join(", ", Enumerable.Range(0, 13).Select(index => $"Field{(char)('A' + index)}:int"));

        ExpectRefusal(root, ["Invoices", "InvoicePaidDomainEvent", .. unconsumed, "--fields", many], "at most 12 fields", expect);
    }

    private static void ConsumedCases(string scratch, Action<bool, string> expect)
    {
        string root = NewTree(scratch);
        var before = Snapshot(root);
        var dry = Invoke(root, "Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders", "--dry-run");

        expect(dry.Code == 0 && dry.Output.Contains("Dry run: nothing was written.", StringComparison.Ordinal), $"The dry run failed: {dry.Error}");
        expect(Same(before, Snapshot(root)), "The dry run changed the tree.");

        var result = Invoke(root, "Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders", "--fields", "InvoiceId:Guid, Reason:string, Amount:decimal, PaidOn:DateOnly, Late:bool, Lines:int, Cents:long, At:DateTimeOffset");

        expect(result.Code == 0, $"A valid event was refused: {result.Error}");

        string record = "src/Domain/A.Domain/Features/Invoices/Model/Events/InvoicePaidDomainEvent.cs";
        string eventTests = "tests/Domain/A.Domain.UnitTests/Features/Invoices/Model/Events/InvoicePaidDomainEventTests.cs";
        string consumer = "src/Application/A.Application/Features/Reminders/Services/Consumers/InvoicePaid/CancelRemindersOnInvoicePaidConsumer.cs";
        string consumerTests = "tests/Application/A.Application.UnitTests/Features/Reminders/Services/Consumers/InvoicePaid/CancelRemindersOnInvoicePaidConsumerTests.cs";

        void Holds(string text, string fragment, string what) =>
            expect(text.ReplaceLineEndings("\n").Contains(fragment, StringComparison.Ordinal), $"{what} does not hold '{fragment}'.");

        Holds(
            Read(root, record),
            "public sealed record InvoicePaidDomainEvent(\n    Guid InvoiceId,\n    string Reason,\n    decimal Amount,\n    DateOnly PaidOn,\n    bool Late,\n    int Lines,\n    long Cents,\n    DateTimeOffset At,\n    DateTimeOffset OccurredOn) : IDomainEvent;",
            "The event");
        Holds(Read(root, record), "namespace Acme.Domain.Features.Invoices.Model.Events;", "The event");
        Holds(Read(root, eventTests), "var guid0 = Guid.CreateVersion7();", "The event's tests");
        Holds(Read(root, eventTests), "new InvoicePaidDomainEvent(guid0, \"reason\", 1m, new DateOnly(2026, 1, 1), true, 1, 1L, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero), _occurredOn);", "The event's tests");
        Holds(Read(root, eventTests), "domainEvent.InvoiceId.ShouldBe(guid0);", "The event's tests");
        Holds(Read(root, eventTests), "typeof(IDomainEvent).IsAssignableFrom(typeof(InvoicePaidDomainEvent)).ShouldBeTrue();", "The event's tests");
        Holds(Read(root, consumer), "internal sealed class CancelRemindersOnInvoicePaidConsumer : IDomainEventConsumer<InvoicePaidDomainEvent>", "The consumer");
        Holds(Read(root, consumer), "namespace Acme.Application.Features.Reminders.Services.Consumers.InvoicePaid;", "The consumer");
        Holds(Read(root, consumer), "ArgumentNullException.ThrowIfNull(domainEvent);", "The consumer");
        Holds(Read(root, consumerTests), "services.AddApplicationModule(new ConfigurationBuilder().Build());", "The consumer's tests");
        Holds(Read(root, consumerTests), "public void TheReaction_IsWritten() =>\n        Assert.Fail(", "The consumer's tests");
        Holds(Read(root, consumerTests), "CancelReminders is not written:", "The consumer's tests");
        expect(!Read(root, consumerTests).Contains("ThrowAsync<NotImplementedException>", StringComparison.Ordinal), "The consumer's tests assert that the unwritten reaction throws, which keeps the gate green.");
        Holds(Read(root, consumerTests), "descriptor.ImplementationType == typeof(CancelRemindersOnInvoicePaidConsumer)", "The consumer's tests");

        var after = Snapshot(root);

        expect(
            before.Where(pair => pair.Key != ".feature-manifest/Invoices.json").All(pair => after[pair.Key] == pair.Value),
            "A consumed event edited a file, though the convention registers its consumer from its folder and the unconsumed list does not name it.");

        foreach (string file in new[] { record, eventTests, consumer, consumerTests })
        {
            foreach (string finding in FileProblems(root, file))
            {
                expect(false, finding);
            }
        }

        foreach (string finding in DeclaredTypeProblems(root, before))
        {
            expect(false, finding);
        }

        string manifest = Read(root, ".feature-manifest/Invoices.json");

        Holds(manifest, record, "The feature's manifest");
        Holds(manifest, consumer, "The feature's manifest");

        var again = Snapshot(root);

        ExpectRefusal(root, ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders"], "already exists", expect);
        expect(Same(again, Snapshot(root)), "A second run changed the tree.");

        var beforeVoided = Snapshot(root);
        var voided = Invoke(root, "Invoices", "InvoiceVoidedDomainEvent", "--consumer", "Files:ReclaimFiles");

        expect(voided.Code == 0, $"An event with its default field was refused: {voided.Error}");

        foreach (string finding in DeclaredTypeProblems(root, beforeVoided))
        {
            expect(false, finding);
        }

        Holds(Read(root, record.Replace("InvoicePaid", "InvoiceVoided", StringComparison.Ordinal)), "(\n    Guid InvoiceId,\n    DateTimeOffset OccurredOn)", "The event with its default field");
    }

    private static void UnconsumedCases(string scratch, Action<bool, string> expect)
    {
        string root = NewTree(scratch);
        var dry = Snapshot(root);
        var result = Invoke(root, "Invoices", "InvoiceNotedDomainEvent", "--unconsumed", "Nothing reacts to a note", "--fields", "InvoiceId:Guid");

        expect(result.Code == 0, $"An event with no consumer was refused: {result.Error}");
        expect(!Same(dry, Snapshot(root)), "An unconsumed event wrote nothing.");

        foreach (string finding in DeclaredTypeProblems(root, dry))
        {
            expect(false, finding);
        }

        string list = Read(root, _list);

        expect(
            list.Contains("        [\"InvoiceIssuedDomainEvent\"] = \"Issuing has no reaction\",\n        [\"InvoiceNotedDomainEvent\"] = \"Nothing reacts to a note\",\n    };", StringComparison.Ordinal),
            "The event and its reason did not join the closed list.");
        expect(!Directory.Exists(Path.Combine(root, "src/Application/A.Application/Features/Reminders/Services/Consumers")), "An unconsumed event wrote a consumer.");
        expect(!Read(root, _module).Contains("InvoiceNoted", StringComparison.Ordinal), "An unconsumed event was registered.");
        expect(result.Output.Contains("delete that entry", StringComparison.Ordinal), "The report did not say what to do once a consumer is written.");
        RecordedEditsUndo(root, dry, expect);

        ExpectRefusal(root, ["Invoices", "InvoiceNotedDomainEvent", "--unconsumed", "Nothing reacts to a note", "--fields", "InvoiceId:Guid"], "already exists", expect);
    }

    private static IEnumerable<string> FileProblems(string root, string relative)
    {
        byte[] bytes = File.ReadAllBytes(Path.Combine(root, relative));

        if (bytes is not [0xEF, 0xBB, 0xBF, ..])
        {
            yield return $"{relative}: no UTF-8 BOM, which the formatting gate refuses.";
        }

        string text = Decode(bytes);

        if (text.Contains('\r', StringComparison.Ordinal) || text.EndsWith("\n\n", StringComparison.Ordinal) || !text.EndsWith('\n'))
        {
            yield return $"{relative}: not LF endings closed by exactly one newline.";
        }

        if (text.Contains("//", StringComparison.Ordinal) || text.Contains("/*", StringComparison.Ordinal))
        {
            yield return $"{relative}: a comment, where generated code carries none.";
        }

        string[] usings = [.. text.Split('\n').TakeWhile(line => line.StartsWith("using ", StringComparison.Ordinal))];

        if (!usings.SequenceEqual(usings.Order(UsingOrder.Directives)))
        {
            yield return $"{relative}: its usings are not in order.";
        }

        if (!Regex.IsMatch(text, @"^namespace Acme\.(?:Domain|Application)(?:\.UnitTests)?\.Features\.\w+\.", RegexOptions.Multiline, TimeSpan.FromSeconds(1)))
        {
            yield return $"{relative}: its namespace is not its project plus its folders.";
        }
    }

    private static IEnumerable<string> DeclaredTypeProblems(string root, Dictionary<string, string> before)
    {
        string[] created = [.. Snapshot(root).Keys.Where(path => path.EndsWith(".cs", StringComparison.Ordinal) && !before.ContainsKey(path)).Order(StringComparer.Ordinal)];

        if (created.Length == 0)
        {
            yield return "The run created no .cs file to check.";
        }

        foreach (string relative in created)
        {
            string stem = Path.GetFileNameWithoutExtension(relative);
            string[] declared = [.. Regex.Matches(
                    Read(root, relative),
                    @"^(?:public |internal )(?:sealed |static |abstract )*(?:class|interface|record|enum)\s+([A-Za-z0-9_]+)",
                    RegexOptions.Multiline,
                    TimeSpan.FromSeconds(2))
                .Select(match => match.Groups[1].Value)];

            if (!declared.SequenceEqual([stem], StringComparer.Ordinal))
            {
                yield return $"{relative}: declares {(declared.Length == 0 ? "nothing" : string.Join(", ", declared))} where the file is named for {stem}.";
            }
        }
    }

    private static void AnchorCases(string scratch, Action<bool, string> expect)
    {
        string[] consumed = ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders"];
        string[] unconsumed = ["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "Nothing reacts to it yet"];

        (string Name, string[] Args, string File, Func<string, string> Damage, string Fragment)[] cases =
        [
            ("no convention", consumed, _module, text => text.Replace("AddFeatureServices", "AddReminders", StringComparison.Ordinal), "does not call AddFeatureServices, so the consumer would never be registered"),
            ("no list", unconsumed, _list, text => text.Replace("_deliberatelyUnconsumed", "_excused", StringComparison.Ordinal), "the _deliberatelyUnconsumed list of"),
            ("no list end", unconsumed, _list, text => text.Replace("\n    };\n", "\n    } ;\n", StringComparison.Ordinal), "the _deliberatelyUnconsumed list of"),
            ("already listed", unconsumed, _list, text => text.Replace("InvoiceIssuedDomainEvent", "InvoicePaidDomainEvent", StringComparison.Ordinal), "the _deliberatelyUnconsumed list of"),
            ("crlf", consumed, _module, text => text.ReplaceLineEndings("\r\n"), "CRLF line endings"),
        ];

        foreach (var (_, args, file, damage, fragment) in cases)
        {
            string root = NewTree(scratch);
            string full = Path.Combine(root, file);
            byte[] bytes = File.ReadAllBytes(full);

            File.WriteAllBytes(full, [.. bytes is [0xEF, 0xBB, 0xBF, ..] ? Encoding.UTF8.GetPreamble() : [], .. Encoding.UTF8.GetBytes(damage(Decode(bytes)))]);
            ExpectRefusal(root, args, fragment, expect);
        }
    }

    private static void TreeCases(string scratch, Action<bool, string> expect)
    {
        string template = NewTree(scratch);
        string module = Path.Combine(template, _module);

        File.WriteAllText(module, "//" + ProjectDocuments.ConditionOpen + "files)\n" + File.ReadAllText(module).Replace("\uFEFF", string.Empty, StringComparison.Ordinal) + "//" + ProjectDocuments.ConditionClose + "\n");
        ExpectRefusal(template, ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders"], "template's own tree", expect);

        string noList = NewTree(scratch);

        File.Delete(Path.Combine(noList, _list));
        ExpectRefusal(noList, ["Invoices", "InvoicePaidDomainEvent", "--unconsumed", "Nothing reacts to it yet"], "closed list of events", expect);

        string untested = NewTree(scratch);

        Directory.Delete(Path.Combine(untested, "tests/Domain"), recursive: true);
        Directory.Delete(Path.Combine(untested, "tests/Application"), recursive: true);

        var result = Invoke(untested, "Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders");

        expect(result.Code == 0, $"A tree without unit test projects was refused: {result.Error}");
        expect(!Directory.Exists(Path.Combine(untested, "tests/Domain")) && !Directory.Exists(Path.Combine(untested, "tests/Application")), "Tests were written where no test project exists.");
    }

    private static void RollbackCases(string scratch, Action<bool, string> expect)
    {
        string root = NewTree(scratch);

        File.WriteAllText(Path.Combine(root, "tests/Domain/A.Domain.UnitTests/Features"), "not a folder\n");

        var before = Snapshot(root);
        var result = Invoke(root, "Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders");

        expect(result.Code == 1 && result.Error.Contains("nothing was left behind", StringComparison.Ordinal), $"A write that failed midway did not say so: {result.Error}");
        expect(Same(before, Snapshot(root)), "A write that failed midway left files or edits behind.");

        string edited = NewTree(scratch);
        var untouched = Snapshot(edited);
        bool restored = false;

        try
        {
            TextEdits.Commit(edited, [("src/written.cs", [1])], [(_module, File.ReadAllBytes(Path.Combine(edited, _module)), [2]), ("src", [], [3])]);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            restored = Same(untouched, Snapshot(edited));
        }

        expect(restored, "An edit that could not be written did not put back the files edited before it and remove the files written.");
    }

    private static readonly (string Group, string[][] Runs)[] _outputRuns =
    [
        (
            "consumed",
            [
                ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders", "--dry-run"],
                ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders", "--fields", "InvoiceId:Guid, Reason:string, Amount:decimal, PaidOn:DateOnly, Late:bool, Lines:int, Cents:long, At:DateTimeOffset"],
                ["Invoices", "InvoicePaidDomainEvent", "--consumer", "Reminders:CancelReminders"],
            ]),
        (
            "consumers of a second feature",
            [
                ["Invoices", "InvoiceVoidedDomainEvent", "--consumer", "Files:ReclaimFiles"],
                ["Invoices", "InvoiceSplitDomainEvent", "--consumer", "Files:SplitFiles", "--fields", "FirstId:Guid, SecondId:Guid, Memo:string"],
            ]),
        (
            "unconsumed",
            [
                ["Invoices", "InvoiceNotedDomainEvent", "--unconsumed", "Nothing reacts to a note", "--fields", "InvoiceId:Guid", "--dry-run"],
                ["Invoices", "InvoiceNotedDomainEvent", "--unconsumed", "Nothing reacts to a note", "--fields", "InvoiceId:Guid"],
                ["Invoices", "InvoiceRefundedDomainEvent", "--unconsumed", "Refunds are only reported", "--fields", "Amount:decimal, Cents:long, Lines:int, Late:bool, PaidOn:DateOnly, At:DateTimeOffset, Reason:string"],
                ["Invoices", "InvoiceArchivedDomainEvent", "--unconsumed", "Archiving has no reaction"],
            ]),
        (
            "refused",
            [
                ["Invoices", "InvoiceLostDomainEvent", "--unconsumed", "Nothing reacts to a loss", "--fields", "Reason:string?"],
                ["Invoices", "InvoiceLostDomainEvent"],
            ]),
    ];

    private static readonly (string Group, string Digest)[] _outputDigests =
    [
        ("consumed", "3f8c577a62fff2dbe6a85a56a7c7a273d4eac15a21b0ac0b25286df2574a4c13"),
        ("consumers of a second feature", "86a028f36f6e9cfa11159344ea079c8dc4be522dbe1eb00f0f18f25eb69ba6a6"),
        ("unconsumed", "7f9bf209295916933a8d43af8f077a62a2c0bbdae97228b79da9e9196a1870c2"),
        ("refused", "155ac565692fc0913fbc2a1e784891558aaf6582783862aa07358303cef4a3a3"),
    ];

    private static void OutputCases(string scratch, Action<bool, string> expect)
    {
        foreach (var (group, runs) in _outputRuns)
        {
            string digest = OutputDigest(scratch, runs);
            string recorded = _outputDigests.Single(entry => entry.Group == group).Digest;

            expect(
                digest == recorded,
                $"[{group}] The files, the edits and the report of add event are no longer those it wrote when this digest was recorded: digest {digest}, "
                + $"recorded {recorded}. A change to that output is a change for every project that runs add event: make it on purpose, then record the new digest.");
        }
    }

    private static void EveryTemplateIsWrittenCases(string scratch, Action<bool, string> expect)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);

        foreach (var (_, runs) in _outputRuns)
        {
            OutputDigest(scratch, runs, path => written.Add(path));
        }

        var tokens = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["P"] = "Acme",
            ["F"] = "Invoices",
            ["E"] = "InvoicePaid",
            ["C"] = "Reminders",
            ["V"] = "CancelReminders",
        };
        string[] unwritten =
        [
            .. ToolTemplates.Of(EventPlan.TemplateFolder).Keys
                .Where(reference => reference != ToolTemplates.Report && !written.Contains(ProjectFolders.PathOf("Acme", reference, tokens)))
                .Select(reference => ToolTemplates.PathOf(EventPlan.TemplateFolder, reference))
                .Order(StringComparer.Ordinal),
        ];

        expect(
            unwritten.Length == 0,
            $"add event wrote none of these templates in the runs its digests cover, so each is text no generation reads: write it from the plan, or delete it. {string.Join(", ", unwritten)}");
    }

    private static string OutputDigest(string scratch, string[][] runs, Action<string>? written = null)
    {
        string root = NewTree(scratch);
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        void Feed(string text) => digest.AppendData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n").Replace(root, "<root>", StringComparison.Ordinal) + "\u0000"));

        foreach (string[] run in runs)
        {
            var before = Snapshot(root);
            var result = Invoke(root, run);

            Feed(string.Join(' ', run));
            Feed($"{result.Code}");
            Feed(result.Output);
            Feed(result.Error);

            foreach (var (path, hash) in Snapshot(root).Where(entry => !before.TryGetValue(entry.Key, out string? earlier) || earlier != entry.Value).OrderBy(entry => entry.Key, StringComparer.Ordinal))
            {
                written?.Invoke(path);
                Feed(path);
                Feed(hash == "<directory>" ? hash : File.ReadAllText(Path.Combine(root, path)));
            }
        }

        return Convert.ToHexStringLower(digest.GetHashAndReset());
    }
}
