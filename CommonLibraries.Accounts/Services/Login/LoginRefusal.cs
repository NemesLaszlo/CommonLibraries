namespace CommonLibraries.Accounts.Services.Login;

/// <summary>
/// Lets every refused login with a password take equally long. An unknown name, a wrong password, somebody who is disabled in the
/// directory and a client that has to wait need different work, and the time would tell a stranger which names exist.
/// </summary>
internal sealed class LoginRefusal(TimeProvider clock)
{
    /// <summary>Longer than a hash, or than the questions to a directory that is near. Work that takes longer is answered at its end.</summary>
    private static readonly TimeSpan shortest = TimeSpan.FromSeconds(1);

    /// <summary>The moment when a login begins, for <see cref="WaitAsync"/>.</summary>
    public long Begin() => clock.GetTimestamp();

    /// <summary>Waits until the refusal may be answered. Goes after all other work, such as the entry about a blocked login.</summary>
    public async Task WaitAsync(long begun)
    {
        var left = shortest - clock.GetElapsedTime(begun);
        if (left > TimeSpan.Zero)
            await Task.Delay(left, clock);
    }
}
