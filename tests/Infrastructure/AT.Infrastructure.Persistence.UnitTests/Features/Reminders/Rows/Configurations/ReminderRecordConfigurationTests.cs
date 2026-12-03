using AppTemplate.Infrastructure.Core.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Common.Contexts;
using AppTemplate.Infrastructure.Persistence.Features.Reminders.Rows.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.Reminders.Rows.Configurations;

public sealed class ReminderRecordConfigurationTests
{
    [Fact]
    public void AnOwnersReminders_AreReadThroughAnIndexLedByTheOwner_ThenTheDueDate()
    {
        var index = Entity().GetIndexes().Single(index => index.GetDatabaseName() == "IX_Reminders_OwnerId_DueAt");

        index.Properties.Select(property => property.Name)
            .ShouldBe([nameof(ReminderRecord.OwnerId), nameof(ReminderRecord.DueAt)]);
    }

    private static IEntityType Entity()
    {
        using var context = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseDatabase(DatabaseProvider.DesignTimeConnectionString)
            .Options);

        return context.Model.FindEntityType(typeof(ReminderRecord))!;
    }
}
