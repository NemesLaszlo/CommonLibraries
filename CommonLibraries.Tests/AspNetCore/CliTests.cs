using CommandLine;
using CommonLibraries.AspNetCore.Cli;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace CommonLibraries.Tests.AspNetCore;

[NonParallelizable]
public class CliTests
{
    private enum DbType
    {
        Sqlite
    }

    [Verb("greet")]
    private sealed class GreetVerb
    {
        [Option('n', "name", Required = true)]
        public string Name { get; set; } = "";
    }

    private sealed class GreetHandler : CliActionHandler<GreetVerb>
    {
        protected override Task Run(IServiceProvider services, GreetVerb args)
        {
            Console.WriteLine($"Hello {args.Name}");
            return Task.CompletedTask;
        }
    }

    private SqliteLibrary _own = null!;
    private SqliteLibrary _other = null!;
    private TestLog _log = null!;
    private StringWriter _output = null!;
    private TextWriter _console = null!;

    [SetUp]
    public void SetUp()
    {
        _own = new SqliteLibrary(migrate: false);
        _other = new SqliteLibrary(migrate: false);
        _log = new TestLog();
        _console = Console.Out;
        _output = new StringWriter();
        Console.SetOut(_output);
    }

    [TearDown]
    public void TearDown()
    {
        Console.SetOut(_console);
        _output.Dispose();
        _log.Dispose();
        _own.Dispose();
        _other.Dispose();
    }

    [TestCase(CliParseResultType.Run)]
    [TestCase(CliParseResultType.Run, "run")]
    [TestCase(CliParseResultType.Run, "--urls", "http://localhost:5000")]
    [TestCase(CliParseResultType.Run, "--environment=Development")]
    [TestCase(CliParseResultType.Tool, "--applicationName=App")]
    [TestCase(CliParseResultType.Run, "urls=http://localhost:5000")]
    [TestCase(CliParseResultType.Run, "--Name=")]
    [TestCase(CliParseResultType.Run, "--Name= value")]
    [TestCase(CliParseResultType.Run, "--Name=two\nlines")]
    [TestCase(CliParseResultType.Run, "--Section:Name=a=b;c=d")]
    [TestCase(CliParseResultType.Run, "--A=1", "--B=2")]
    [TestCase(CliParseResultType.Run, "run", "--Name=")]
    [TestCase(CliParseResultType.CliAction, "database", "migrations", "list", "--Name=")]
    [TestCase(CliParseResultType.CliAction, "greet", "--NAME=Ada", "--Other=")]
    [TestCase(CliParseResultType.Run, "--Other=value", "database", "clear", "--accept-data-loss")]
    [TestCase(CliParseResultType.Run, "--Other=", "database", "clear", "--accept-data-loss")]
    [TestCase(CliParseResultType.CliError, "greet", "--name=")]
    [TestCase(CliParseResultType.CliError, "database", "--db-connection-string=", "clear", "--accept-data-loss")]
    [TestCase(CliParseResultType.CliError, "database", "clear", "--accept-data-loss", "--db-connection-string=")]
    [TestCase(CliParseResultType.CliError, "database", "clear", "--accept-data-loss=")]
    [TestCase(CliParseResultType.CliError, "unknown")]
    [TestCase(CliParseResultType.CliError, "help")]
    [TestCase(CliParseResultType.CliError, "greet")]
    [TestCase(CliParseResultType.CliAction, "GREET", "--name", "Ada")]
    [TestCase(CliParseResultType.CliAction, "database", "migrations", "list")]
    [TestCase(CliParseResultType.CliError, "database", "migrations", "unknown")]
    public void The_command_line_is_understood(CliParseResultType expected, params string[] args) =>
        Assert.That(parse(args).Result, Is.EqualTo(expected));

    [Test]
    public void A_stricter_parser_still_sees_every_argument()
    {
        using var strict = new Parser(settings => settings.IgnoreUnknownArguments = false);
        var result = CliHelper.Parse(["greet", "--name=Ada", "--Other=value"], o => o.UseParser(strict).RegisterRootHandler(new GreetHandler()));
        Assert.That(result.Result, Is.EqualTo(CliParseResultType.CliError));
    }

    [Test]
    public async Task A_command_of_the_application_runs()
    {
        Assert.That(await run("greet", "-n", "Ada"), Is.Zero);
        Assert.That(_output.ToString(), Does.Contain("Hello Ada"));
    }

    [Test]
    public async Task Migrations_can_be_listed_applied_and_taken_back()
    {
        Assert.That(await run("database", "migrations", "migrate", "--name", "20260101000000_Books"), Is.Zero, _log.Text);
        await run("database", "migrations", "list");
        Assert.That(_output.ToString(), Does.Contain("'20260101000000_Books', applied: yes").And.Contain("'20260201000000_LoansAndJobs', applied: no"));
        await run("database", "migrations", "migrate");
        Assert.That(applied(_own), Has.Length.EqualTo(2));
        await run("database", "migrations", "migrate", "-n", "20260101000000_Books");
        Assert.That(applied(_own), Has.Length.EqualTo(1));
    }

    [Test]
    public async Task The_script_starts_after_the_given_migration()
    {
        Assert.That(await run("database", "migrations", "script", "--last-applied-migration", "20260101000000_Books"), Is.Zero, _log.Text);
        Assert.That(_output.ToString(), Does.Contain("CREATE TABLE \"Loans\"").And.Not.Contain("CREATE TABLE \"Books\""));
    }

    [Test]
    public async Task Clear_needs_consent()
    {
        await fill(_own);
        Assert.That(await run("database", "clear"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("--accept-data-loss"));
        Assert.That(count(_own), Is.EqualTo(30));
        Assert.That(await run("database", "clear", "--accept-data-loss"), Is.Zero, _log.Text);
        Assert.That(count(_own), Is.Zero);
    }

    [Test]
    public async Task Copy_replaces_the_target()
    {
        await fill(_own);
        await fill(_other);
        Assert.That(await run("database", "copy", "--to-db-connection-string", _other.ConnectionString, "--accept-data-loss"), Is.Zero, _log.Text);
        await using var from = _own.CreateContext();
        await using var to = _other.CreateContext();
        Assert.That(to.Books.OrderBy(b => b.Id).AsNoTracking().ToArray().ToJson(), Is.EqualTo(from.Books.OrderBy(b => b.Id).AsNoTracking().ToArray().ToJson()));
        Assert.That(to.Loans.Count(), Is.EqualTo(30));
    }

    [Test]
    public async Task Copy_brings_the_source_back_to_its_version()
    {
        await using (var db = _own.CreateContext())
        {
            await db.Database.MigrateAsync("20260101000000_Books");
            db.Authors.Add(new Author { Name = "Ada" });
            await db.SaveChangesAsync();
        }
        Assert.That(await run("database", "copy", "--to-db-connection-string", _other.ConnectionString, "--accept-data-loss"), Is.EqualTo(2));
        Assert.That(_log.Text, Does.Contain("--perform-migration"));
        Assert.That(await run("database", "copy", "--to-db-connection-string", _other.ConnectionString, "--accept-data-loss", "-m"), Is.Zero, _log.Text);
        Assert.Multiple(() =>
        {
            Assert.That(applied(_own), Has.Length.EqualTo(1));
            Assert.That(applied(_other), Has.Length.EqualTo(2));
            Assert.That(_other.CreateContext().Authors.Single().Name, Is.EqualTo("Ada"));
        });
    }

    [Test]
    public async Task Copy_to_itself_is_refused()
    {
        await fill(_own);
        Assert.That(await run("database", "copy", "--accept-data-loss"), Is.EqualTo(2));
        Assert.That(count(_own), Is.EqualTo(30));
    }

    [Test]
    public async Task Populate_creates_rows()
    {
        await run("database", "migrations", "migrate");
        Assert.That(await run("database", "populate", "-c", "25"), Is.Zero, _log.Text);
        Assert.That(count(_own), Is.EqualTo(25));
    }

    private static string[] applied(SqliteLibrary library)
    {
        using var db = library.CreateContext();
        return [.. db.Database.GetAppliedMigrations()];
    }

    private static int count(SqliteLibrary library)
    {
        using var db = library.CreateContext();
        return db.Books.Count();
    }

    private async Task fill(SqliteLibrary library)
    {
        await using var db = library.CreateContext();
        await db.Database.MigrateAsync();
        await db.Populate(30, 5, _log);
    }

    private CliParseResult parse(string[] args) => CliHelper.Parse(args, o => o
        .UseToolHook()
        .RegisterRootHandler(new GreetHandler())
        .AddDatabaseCliOptions<DbType>((info, _) => new LibraryDbContext(SqliteLibrary.Options(info.ConnectionString ?? _own.ConnectionString))));

    private async Task<int> run(params string[] args)
    {
        await using var services = new ServiceCollection().AddLogging(b => b.SetMinimumLevel(LogLevel.Debug).AddProvider(_log)).BuildServiceProvider();
        return await parse(args).CliAction!(services);
    }
}
