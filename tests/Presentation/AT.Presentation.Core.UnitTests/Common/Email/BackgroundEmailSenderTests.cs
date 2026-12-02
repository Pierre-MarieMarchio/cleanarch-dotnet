using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Presentation.Core.Common.Email;
using AppTemplate.Presentation.Core.UnitTests.TestDoubles;
using Microsoft.Extensions.Logging;
using Shouldly;
using Xunit;

namespace AppTemplate.Presentation.Core.UnitTests.Common.Email;

public sealed class BackgroundEmailSenderTests
{
    private static readonly TimeSpan _patience = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task AFullQueue_DropsTheNewMail_AndSaysSo_WithoutWaitingForRoom()
    {
        var logger = new RecordingLogger<BackgroundEmailSender>();
        var queue = new BackgroundEmailSender(capacity: 1, logger);

        await Task.Run(() =>
        {
            queue.Enqueue("first@example.test", new EmailMessage("First", "<p>first</p>", "first"));
            queue.Enqueue("second@example.test", new EmailMessage("Second", "<p>second</p>", "second"));
        }, TestContext.Current.CancellationToken).WaitAsync(_patience, TestContext.Current.CancellationToken);

        queue.Reader.TryRead(out var kept).ShouldBeTrue();
        kept!.Recipient.ShouldBe("first@example.test");
        queue.Reader.TryRead(out _).ShouldBeFalse();
        logger.Entries.ShouldHaveSingleItem().Level.ShouldBe(LogLevel.Warning);
    }
}
