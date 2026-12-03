using AppTemplate.Application.Features.TodoLists.Services.Consumers.TodoItemCompleted;
using AppTemplate.Application.UnitTests.TestDoubles;
using AppTemplate.Domain.Core.Common.Primitives;
using AppTemplate.Domain.Features.TodoLists.Model.Events;
using Shouldly;
using Xunit;

namespace AppTemplate.Application.UnitTests.Features.TodoLists.Services.Consumers.TodoItemCompleted;

public sealed class LogTodoItemCompletedConsumerTests
{
    [Fact]
    public async Task TheLogLine_NamesTheItemAndItsList_ButNotItsTitle()
    {
        var logger = new RecordingLogger<LogTodoItemCompletedConsumer>();
        var completed = new TodoItemCompletedDomainEvent(
            Guid.CreateVersion7(),
            Guid.CreateVersion7(),
            UserId.Create(Guid.CreateVersion7()),
            "Call the notary",
            DateTimeOffset.UnixEpoch);

        await new LogTodoItemCompletedConsumer(logger).ConsumeAsync(completed, TestContext.Current.CancellationToken);

        string message = logger.Entries.ShouldHaveSingleItem().Message;
        message.ShouldContain(completed.TodoItemId.ToString());
        message.ShouldContain(completed.TodoListId.ToString());
        message.ShouldNotContain(completed.Title);
    }
}
