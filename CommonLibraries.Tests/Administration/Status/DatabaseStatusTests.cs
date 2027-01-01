using CommonLibraries.Tests.Infrastructure;

namespace CommonLibraries.Tests.Administration.Status;

/// <summary>The lines about the database on each engine. SQLite needs no server; the others run with the live tests.</summary>
[TestFixture(DatabaseEngine.Sqlite, "SQLite", null)]
[TestFixture(DatabaseEngine.Postgres, "PostgreSQL", "127.0.0.1", Category = "Live")]
[TestFixture(DatabaseEngine.SqlServer, "SQL Server", "127.0.0.1", Category = "Live")]
[TestFixture(DatabaseEngine.MySql, "MySQL", "127.0.0.1", Category = "Live")]
public class DatabaseStatusTests(DatabaseEngine engine, string name, string? server)
{
    [Test]
    public async Task It_names_the_database_and_its_version()
    {
        EngineDatabase.NeedServer(engine);
        await using var database = new AdministrationDatabase(engine, inFile: true);
        await using var app = await AdministrationTestApp.StartAsync(database);
        var page = await app.ReadStatusAsync(database);
        Assert.That(page.Line("Database", "Engine").Value, Is.EqualTo(name));
        Assert.That(page.Line("Database", "Connected"), Is.EqualTo(("true", "YesNo", "Ok")));
        Assert.That(page.Line("Database", "Version").Value, Does.Match("[0-9]+\\.[0-9]+"));
        Assert.That(page.Line("Database", "Name").Value, Is.Not.Empty.And.Not.Contains("/").And.Not.Contains("\\"));
        if (server != null)
            Assert.That(page.Line("Database", "Server").Value, Does.Contain(server));
        TestContext.Out.WriteLine(page["sections"]!.AsArray().Single(s => (string)s!["name"]! == "Database")!.ToJsonString());
        Assert.That(page.ToJsonString(), Does.Not.Contain("assword"));
    }
}
