using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Administration.LogFiles;

// The memory is that of the whole process, so no other test may run at the same time.
[NonParallelizable]
public class LogFileMemoryTests
{
    private LogTestFolder _folder = null!;
    private AdministrationDatabase _database = null!;

    [SetUp]
    public void Start()
    {
        _folder = new LogTestFolder();
        _database = new AdministrationDatabase();
    }

    [TearDown]
    public async Task Stop()
    {
        await _database.DisposeAsync();
        _folder.Dispose();
    }

    [Test]
    public async Task A_large_file_arrives_and_is_never_in_memory()
    {
        var size = 0L;
        await using (var file = new StreamWriter(Path.Combine(_folder.Path, "TestShop-web-1-20260501.log")))
        {
            // Text that no ZIP makes small.
            var random = new Random(1);
            var bytes = new byte[90];
            for (; size < 60_000_000; size += 121)
            {
                random.NextBytes(bytes);
                await file.WriteAsync($"{Convert.ToBase64String(bytes)}\n");
            }
        }
        await using var app = await _folder.StartAppAsync(_database, new() { ["Administration:LogFiles:Enabled"] = "false" });
        var cookie = await app.SignInWithAsync(_database, "LogFilesReader");
        var memoryBefore = GC.GetTotalMemory(forceFullCollection: true);
        using var response = await app.OpenAsync($"api/administration/log-files/download?names=TestShop-web-1-20260501.log", cookie);
        await using var body = await response.Content.ReadAsStreamAsync();
        var buffer = new byte[64 * 1024];
        long received = 0, most = 0, nextLook = 0;
        while (await body.ReadAsync(buffer) is > 0 and var count)
        {
            received += count;
            if (received < nextLook)
                continue;
            nextLook = received + 5_000_000;
            most = Math.Max(most, GC.GetTotalMemory(forceFullCollection: true) - memoryBefore);
        }
        Assert.That(received, Is.GreaterThan(size / 2));
        Assert.That(most, Is.LessThan(5_000_000), "bytes more than before");
    }
}
