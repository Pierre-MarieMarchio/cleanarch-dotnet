using AppTemplate.Infrastructure.Storage.Common.Budgets;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Storage.UnitTests.Common.Budgets;

public sealed class BucketBudgetTests
{
    [Fact]
    public void WriteTimeoutFor_GivesALargeBodyMoreThanTheAttemptTimeoutOfTheOtherCalls()
    {
        long largest = 30L * 1024 * 1024;

        BucketBudget.WriteTimeoutFor(largest).ShouldBe(
            BucketBudget.AttemptTimeout + TimeSpan.FromSeconds(30),
            "thirty mebibytes at the floor of one per second; ten seconds, the budget of a HEAD or " +
            "a DELETE, cut such a write short on any link slower than three per second.");
    }

    [Fact]
    public void WriteTimeoutFor_GivesASmallBodyAboutTheAttemptTimeout() =>
        BucketBudget.WriteTimeoutFor(1024).ShouldBeLessThan(BucketBudget.AttemptTimeout + TimeSpan.FromSeconds(1));
}
