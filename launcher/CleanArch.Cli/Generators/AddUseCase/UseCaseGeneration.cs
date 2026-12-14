using CleanArch.Cli.Generators.Shared;

namespace CleanArch.Cli.Generators.AddUseCase;

internal sealed class UseCaseGeneration(UseCaseSpec spec, GenerationContext context) : Generation(context)
{
    private readonly TextEdits.Editor _editor = new(context.Root);

    private readonly List<(string Path, byte[] Original, byte[] Bytes)> _replaced = [];

    private List<Emission> _plan = [];

    private List<Emission> _contracts = [];

    private string? _skipped;

    private bool _routed;

    protected override string Usage => NewUseCase.Usage;

    protected override bool StopsAtDryRun => true;

    protected override TemplateOverrides Templates { get; } = UseCasePlan.Overrides(context.Root);

    protected override IReadOnlyList<string> EditFailures => _editor.Failures;

    protected override IReadOnlyList<(string Path, byte[] Bytes)> Created() => [.. _plan.Concat(_contracts).Select(emission => (emission.Path, emission.Bytes()))];

    protected override IReadOnlyList<(string Path, byte[] Original, byte[] Bytes)> Replaced() => _replaced;

    protected override bool Draft(List<string> problems)
    {
        _plan = UseCasePlan.Plan(spec, Root, Templates, out _skipped);
        _contracts = UseCasePlan.Contracts(spec, Root, Templates);
        UseCaseHttp.Http(_editor, Root, spec);
        _routed = _editor.Changed.Any();
        AwaitedPorts.Release(_editor, Root, spec.Prefix, _plan);
        problems.AddRange(Templates.Problems);

        if (ExistingFiles(Root, _plan.Concat(_contracts)) is { } existing)
        {
            problems.Add(existing);
        }

        return problems.Count == 0;
    }

    protected override int RefuseEdits(IReadOnlyList<string> failures) =>
        RefuseAfterReport(failures, "Nothing was written: every edit is made or none is. Put back the line the failed edit is placed beside, or make the edit above by hand.");

    protected override bool Record(List<string> problems)
    {
        _replaced.AddRange(TextEdits.Replacements(_editor));

        if (spec.Manifest is not null)
        {
            _replaced.Add(ManifestWith(Root, spec.Features, [.. _plan, .. _contracts], _editor));
        }

        return true;
    }

    protected override void Report(ReportMode mode) => new UseCaseReport(Root, spec, _plan, _contracts).Write(Output, Templates, _skipped, mode);

    protected override int Finish() =>
        _contracts.Count == 0 && !_routed
        || TextEdits.RunAll(TextEdits.ContractSteps(Root, built: false), Context.Executor.Run, Output, Error, "the use case's files, its action, its contracts and its route's row")
            ? Succeeded
            : Failed;
}
