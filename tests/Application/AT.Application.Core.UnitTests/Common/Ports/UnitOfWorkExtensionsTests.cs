using AppTemplate.Application.Core.Common.Concurrency;
using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Application.Core.UnitTests.Common.UseCases;
using Microsoft.Extensions.Logging;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.Core.UnitTests.Common.Ports;

public sealed class UnitOfWorkExtensionsTests
{
    private readonly IUnitOfWork _unitOfWork = Substitute.For<IUnitOfWork>();

    [Fact]
    public async Task TrySaveAsync_OnAConflictingSave_AnswersFalseAndWarnsNamingTheRecord()
    {
        using var log = new RecordingLoggerFactory();

        _unitOfWork.SaveChangesAsync(Arg.Any<CancellationToken>())
            .ThrowsAsync(new ConcurrencyConflictException("changed meanwhile"));

        bool saved = await _unitOfWork.TrySaveAsync(
            log.CreateLogger("pass"),
            "Probe",
            42,
            TestContext.Current.CancellationToken);

        saved.ShouldBeFalse("a conflict ends the pass quietly; the next one reads the record afresh");
        log.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
        log.Entries[0].Message.ShouldStartWith("Probe 42 was changed by somebody else");
    }
}
