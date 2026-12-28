using System.Data.Common;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Counts commands, and does something else once, right before the first one with all the words that a test looks for.</summary>
internal sealed class BeforeCommand : DbCommandInterceptor
{
    private string[] _words = [];
    private Func<Task>? _action;
    private int _count;

    public int Count => _count;

    public void Do(Func<Task> action, params string[] words) => (_words, _action) = (words, action);

    public override async ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
    {
        await beforeAsync(command);
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(DbCommand command, CommandEventData eventData,
        InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        await beforeAsync(command);
        return result;
    }

    private async Task beforeAsync(DbCommand command)
    {
        Interlocked.Increment(ref _count);
        if (_action is not { } once || !_words.All(w => command.CommandText.Contains(w, StringComparison.Ordinal)))
            return;
        _action = null;
        await once();
    }
}
