using System.ComponentModel.DataAnnotations;
using Polly;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Common.Outbound;

public sealed class ResilienceOptionsValidationTests
{
    private const int _builders = 8;

    [Fact]
    public void PipelinesBuiltAtOnce_ValidateTheirOptionsOneAtATime()
    {
        Func<StrategyBuilderContext, ResilienceStrategy> neverBuilt =
            _ => throw new InvalidOperationException("Only the validation is under test; the pipeline is never built.");
        using var start = new Barrier(_builders);
        var builders = Enumerable.Range(0, _builders)
            .Select(_ => new Thread(() =>
            {
                start.SignalAndWait();
                new ResiliencePipelineBuilder().AddStrategy(neverBuilt, new ProbedOptions());
            }))
            .ToList();

        builders.ForEach(builder => builder.Start());
        builders.ForEach(builder => builder.Join());

        OverlapProbeAttribute.Overlaps.ShouldBe(
            0,
            "Polly validated strategy options on several threads at once. RangeAttribute sets up its conversion " +
            "on first use without a lock, so two pipelines built at the same moment can throw InvalidCastException " +
            "and leave a named client broken until restart. Polly serialises this validation from 8.5.1, which " +
            "Directory.Packages.props pins.");
    }

    private sealed class ProbedOptions : ResilienceStrategyOptions
    {
        [OverlapProbe]
        public int Probed { get; init; }
    }

    [AttributeUsage(AttributeTargets.Property)]
    private sealed class OverlapProbeAttribute : ValidationAttribute
    {
        private static int _inside;

        private static int _overlaps;

        public static int Overlaps => Volatile.Read(ref _overlaps);

        public override bool IsValid(object? value)
        {
            if (Interlocked.Increment(ref _inside) > 1)
            {
                Interlocked.Increment(ref _overlaps);
            }

            Thread.Sleep(TimeSpan.FromMilliseconds(20));
            Interlocked.Decrement(ref _inside);

            return true;
        }
    }
}
