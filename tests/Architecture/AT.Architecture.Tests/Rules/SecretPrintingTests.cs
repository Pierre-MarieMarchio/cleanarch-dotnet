using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.RegularExpressions;
using AppTemplate.Application.Core.Common.Redaction;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Architecture.Tests.Fixtures;
using Shouldly;
using Xunit;

namespace AppTemplate.Architecture.Tests.Rules;

public sealed class SecretPrintingTests
{
    private const BindingFlags _printed = BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private const BindingFlags _declared = _printed | BindingFlags.NonPublic;

    private static readonly Regex _secretName = new(
        "^(.*Password|PasswordHash|.*Token|.+Codes?|Key|SharedKey|IdToken|.*Nonce|RegistrationId)$",
        RegexOptions.None,
        TimeSpan.FromSeconds(5));

    private const string _bareCode = "Code";

    private const string _secondFactor = "TwoFactor";

    private const string _bareValue = "Value";

    private const string _sentinel = "sentinel-secret-value";

    [Fact]
    public void ARecordThatCarriesASecret_PrintsItsMembersItself()
    {
        var records = RecordsOfTheApplicationAndPresentationLayers();

        records.ShouldNotBeEmpty("No record was found in the application or presentation layers, so this rule reads nothing.");

        records
            .Where(record => SecretMembersOf(record).Any() && !DeclaresItsOwnToString(record))
            .Select(record => $"{record.FullName}: {string.Join(", ", SecretMembersOf(record))}")
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "A record's generated ToString prints every member, so the first log line that " +
                "interpolates one of these writes its secret out. Override ToString in each type " +
                "named here, printing each secret member as its name and the redaction mark of " +
                "AppTemplate.Application.Core.Common.Redaction.RedactedMembers.");
    }

    [Fact]
    public void ARecordThatCarriesASecret_PrintsTheRedactionMarkInsteadOfIt()
    {
        var records = RecordsOfTheApplicationAndPresentationLayers()
            .Where(record => SecretMembersOf(record).Any())
            .ToList();

        records.ShouldNotBeEmpty("No record carries a secret, so this rule prints nothing.");

        records
            .Select(record => (record.FullName, Printed: PrintedWithSentinels(record)))
            .Where(record => record.Printed.Contains(_sentinel, StringComparison.Ordinal)
                || !record.Printed.Contains(RedactedMembers.Mark, StringComparison.Ordinal))
            .Select(record => $"{record.FullName}: {record.Printed}")
            .Order(StringComparer.Ordinal)
            .ShouldBeEmpty(
                "Each secret member of these records held a sentinel, and ToString printed it or printed " +
                "no redaction mark. Print each secret member as RedactedMembers.Mark in ToString.");
    }

    [Fact]
    public void TheSecretRule_IsSensitive_AndTellsAGeneratedToStringFromAWrittenOne()
    {
        SecretMembersOf(typeof(GeneratedPrinting)).ShouldBe(
            ["Password", "PasswordHash", "RefreshToken", "TwoFactorCode", "RecoveryCodes", "Key", "Nonce", "RegistrationId"]);
        SecretMembersOf(typeof(Error)).ShouldBeEmpty();
        SecretMembersOf(typeof(VerifyTwoFactorProbe)).ShouldBe(["ChallengeToken", "Code"]);
        SecretMembersOf(typeof(InvoiceProbe)).ShouldBeEmpty();
        SecretMembersOf(typeof(IssuedProbeToken)).ShouldBe(["Value"]);
        DeclaresItsOwnToString(typeof(GeneratedPrinting)).ShouldBeFalse();
        DeclaresItsOwnToString(typeof(WrittenPrinting)).ShouldBeTrue();
        DeclaresItsOwnToString(typeof(WrittenOverride)).ShouldBeTrue();
        PrintedWithSentinels(typeof(GeneratedPrinting)).ShouldContain(_sentinel);
        PrintedWithSentinels(typeof(WrittenPrinting)).ShouldNotContain(_sentinel);
    }

    private static List<Type> RecordsOfTheApplicationAndPresentationLayers() =>
        [.. ArchitectureAssemblies.ApplicationLayer
            .Concat(ArchitectureAssemblies.PresentationLayer)
            .SelectMany(assembly => assembly.GetTypes().Where(type => IsInItsProjectsNamespace(type, assembly)))
            .Where(type => PrintMembersOf(type) is not null)];

    private static bool IsInItsProjectsNamespace(Type type, Assembly assembly) =>
        type.Namespace?.StartsWith(ArchitectureAssemblies.NamespaceOf(assembly), StringComparison.Ordinal) == true;

    private static IEnumerable<string> SecretMembersOf(Type record) =>
        record.GetProperties(_printed)
            .Select(property => (property.Name, Type: property.PropertyType))
            .Concat(record.GetFields(_printed).Select(field => (field.Name, Type: field.FieldType)))
            .Where(member => !member.Type.IsValueType && IsSecret(record, member.Name))
            .Select(member => member.Name);

    private static bool IsSecret(Type record, string member) =>
        _secretName.IsMatch(member)
        || (member == _bareCode && record.Name.Contains(_secondFactor, StringComparison.Ordinal))
        || (member == _bareValue && _secretName.IsMatch(record.Name));

    private static string PrintedWithSentinels(Type record)
    {
        object instance = RuntimeHelpers.GetUninitializedObject(record);

        foreach (string member in SecretMembersOf(record))
        {
            FieldInfo storage = StorageOf(record, member);
            storage.SetValue(instance, SentinelOf(storage.FieldType));
        }

        return instance.ToString() ?? "";
    }

    private static FieldInfo StorageOf(Type record, string member) =>
        record.GetField(member, _printed)
        ?? record.GetField($"<{member}>k__BackingField", _declared)
        ?? throw new InvalidOperationException(
            $"{record.FullName}.{member} computes its value, so no field can hold a sentinel for it.");

    private static object SentinelOf(Type type) =>
        TextSentinelOf(type)
        ?? (type.IsClass && !type.IsAbstract
            ? WithEveryTextAsSentinel(RuntimeHelpers.GetUninitializedObject(type))
            : throw new InvalidOperationException($"A {type} can hold no sentinel."));

    private static object WithEveryTextAsSentinel(object holder)
    {
        foreach (FieldInfo field in holder.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (TextSentinelOf(field.FieldType) is { } sentinel)
            {
                field.SetValue(holder, sentinel);
            }
        }

        return holder;
    }

    private static object? TextSentinelOf(Type type)
    {
        if (type.IsAssignableFrom(typeof(string)))
        {
            return _sentinel;
        }

        return type.IsAssignableFrom(typeof(string[])) ? new[] { _sentinel } : null;
    }

    private static bool DeclaresItsOwnToString(Type record) =>
        record.GetMethod(nameof(ToString), _declared, Type.EmptyTypes)?.IsDefined(typeof(CompilerGeneratedAttribute), inherit: false) == false;

    private static MethodInfo? PrintMembersOf(Type type) =>
        type.GetMethod("PrintMembers", _declared, [typeof(StringBuilder)]);

    private sealed record GeneratedPrinting(
        string Email,
        bool HasPassword,
        string Password,
        string PasswordHash,
        string RefreshToken,
        string? TwoFactorCode,
        IReadOnlyList<string> RecoveryCodes,
        string Key,
        string KeyPrefix,
        string Nonce,
        string RegistrationId,
        Guid UserId);

    private sealed record VerifyTwoFactorProbe(string ChallengeToken, string Code);

    private sealed record InvoiceProbe(string Code, string Value);

    private sealed record IssuedProbeToken(string Value, string Label);

    private sealed record WrittenPrinting(string Password)
    {
        public override string ToString() => nameof(Password);
    }

    private abstract record GeneratedBase;

    private sealed record WrittenOverride(string ChallengeToken) : GeneratedBase
    {
        public override string ToString() => nameof(ChallengeToken);
    }
}
