using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Features.OrphanedUserData;

internal sealed class ProbeSaves : SaveChangesInterceptor
{
    private readonly List<int> _written = [];

    private int _saving;

    private (int Save, Func<Task> Edit)? _before;

    public IReadOnlyList<int> Written => _written;

    public void BeforeSave(int save, Func<Task> edit) => _before = (save, edit);

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        if (++_saving == _before?.Save)
        {
            await _before.Value.Edit();
        }

        return result;
    }

    public override ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData,
        int result,
        CancellationToken cancellationToken = default)
    {
        _written.Add(result);

        return ValueTask.FromResult(result);
    }
}
