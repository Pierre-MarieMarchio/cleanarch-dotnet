using AppTemplate.Application.Core.Common.Ports;
using AppTemplate.Infrastructure.Email.Common.Options;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Email.UnitTests.Common.Options;

public sealed class NoTransportEmailSenderTests
{
    [Fact]
    public async Task SendAsync_RefusesTheFirstMail_NamingTheSettingThatChoseIt()
    {
        var refusal = await Should.ThrowAsync<InvalidOperationException>(
            () => new NoTransportEmailSender().SendAsync(
                "someone@example.invalid",
                new EmailMessage("Subject", "<p>Body</p>", "Body"),
                TestContext.Current.CancellationToken));

        refusal.Message.ShouldContain("'Email:Transport' is 'None'");
    }
}
