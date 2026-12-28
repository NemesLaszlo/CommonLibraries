using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Administration.Database;

public class AdministrationTablesScriptTests
{
    // Applications have these tables. A change here means that each of them has to add a migration.
    private const string Tables = """
        CREATE TABLE [ApiErrors] (
            [Id] uniqueidentifier NOT NULL,
            [At] datetime2 NOT NULL,
            [Status] int NOT NULL,
            [Code] nvarchar(100) NULL,
            [Message] nvarchar(500) NULL,
            [ExceptionType] nvarchar(200) NULL,
            [Method] nvarchar(10) NOT NULL,
            [Path] nvarchar(500) NOT NULL,
            [AccountId] uniqueidentifier NULL,
            [Server] nvarchar(64) NOT NULL,
            [RequestId] nvarchar(64) NOT NULL,
            CONSTRAINT [PK_ApiErrors] PRIMARY KEY ([Id])
        );
        CREATE TABLE [AuditEntries] (
            [Id] uniqueidentifier NOT NULL,
            [At] datetime2 NOT NULL,
            [Kind] nvarchar(100) NOT NULL,
            [ActorId] uniqueidentifier NULL,
            [ActorName] nvarchar(100) NULL,
            [AccountId] uniqueidentifier NULL,
            [Target] nvarchar(200) NULL,
            [Server] nvarchar(64) NOT NULL,
            [RequestId] nvarchar(64) NULL,
            [Changes] nvarchar(max) NULL,
            CONSTRAINT [PK_AuditEntries] PRIMARY KEY ([Id])
        );
        CREATE TABLE [StoredSettings] (
            [Name] nvarchar(200) NOT NULL,
            [Value] nvarchar(2000) NOT NULL,
            [Changed] datetime2 NOT NULL,
            CONSTRAINT [PK_StoredSettings] PRIMARY KEY ([Name])
        );
        CREATE INDEX [IX_ApiErrors_AccountId_At] ON [ApiErrors] ([AccountId], [At]);
        CREATE INDEX [IX_ApiErrors_At] ON [ApiErrors] ([At]);
        CREATE INDEX [IX_ApiErrors_Code_At] ON [ApiErrors] ([Code], [At]);
        CREATE INDEX [IX_ApiErrors_RequestId] ON [ApiErrors] ([RequestId]);
        CREATE INDEX [IX_AuditEntries_AccountId_At] ON [AuditEntries] ([AccountId], [At]);
        CREATE INDEX [IX_AuditEntries_ActorId_At] ON [AuditEntries] ([ActorId], [At]);
        CREATE INDEX [IX_AuditEntries_At] ON [AuditEntries] ([At]);
        CREATE INDEX [IX_AuditEntries_Kind_At] ON [AuditEntries] ([Kind], [At]);
        """;

    [Test]
    public void The_tables_never_change_by_accident()
    {
        // The script of SQL Server, because it shows lengths and types; that of SQLite does not.
        using var db = AdministrationDatabase.ModelOnly(DatabaseEngine.SqlServer);
        var script = db.Database.GenerateCreateScript().ReplaceLineEndings("\n").Split("GO\n").Select(part => part.Trim())
            .Where(part => part.Contains("[ApiErrors]") || part.Contains("[AuditEntries]") || part.Contains("[StoredSettings]"));
        Assert.That(string.Join("\n", script), Is.EqualTo(Tables.ReplaceLineEndings("\n")));
    }
}
