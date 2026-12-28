using CommonLibraries.Accounts.Models.Login;
using CommonLibraries.Tests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CommonLibraries.Tests.Accounts.Database;

public class AccountTablesScriptTests
{
    // Applications have these tables. A change here means that each of them has to add a migration.
    private const string Tables = """
        CREATE TABLE [AccountAttempts] (
            [Id] uniqueidentifier NOT NULL,
            [Kind] int NOT NULL,
            [NameKey] nvarchar(64) NULL,
            [ClientHash] nvarchar(64) NULL,
            [At] datetime2 NOT NULL,
            CONSTRAINT [PK_AccountAttempts] PRIMARY KEY ([Id])
        );
        CREATE TABLE [AccountProtectionKeys] (
            [Id] nvarchar(100) NOT NULL,
            [Xml] nvarchar(max) NOT NULL,
            CONSTRAINT [PK_AccountProtectionKeys] PRIMARY KEY ([Id])
        );
        CREATE TABLE [Accounts] (
            [Id] uniqueidentifier NOT NULL,
            [Source] int NOT NULL,
            [UserName] nvarchar(256) NOT NULL,
            [UserNameKey] nvarchar(64) NOT NULL,
            [Email] nvarchar(254) NULL,
            [EmailKey] nvarchar(64) NULL,
            [ReservedEmailKey] nvarchar(64) NULL,
            [DisplayName] nvarchar(256) NOT NULL,
            [PasswordHash] nvarchar(500) NULL,
            [Disabled] bit NOT NULL,
            [Created] datetime2 NOT NULL,
            [LastDirectoryCheck] datetime2 NULL,
            CONSTRAINT [PK_Accounts] PRIMARY KEY ([Id])
        );
        CREATE TABLE [AccountStates] (
            [Name] nvarchar(50) NOT NULL,
            [Changed] datetime2 NOT NULL,
            CONSTRAINT [PK_AccountStates] PRIMARY KEY ([Name])
        );
        CREATE TABLE [AccountLogins] (
            [Id] uniqueidentifier NOT NULL,
            [AccountId] uniqueidentifier NOT NULL,
            [Provider] nvarchar(50) NOT NULL,
            [Issuer] nvarchar(500) NOT NULL,
            [Subject] nvarchar(500) NOT NULL,
            [IdentityKey] nvarchar(64) NOT NULL,
            CONSTRAINT [PK_AccountLogins] PRIMARY KEY ([Id]),
            CONSTRAINT [FK_AccountLogins_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]) ON DELETE CASCADE
        );
        CREATE TABLE [AccountPermissions] (
            [AccountId] uniqueidentifier NOT NULL,
            [Permission] nvarchar(100) NOT NULL,
            [Source] int NOT NULL,
            CONSTRAINT [PK_AccountPermissions] PRIMARY KEY ([AccountId], [Permission], [Source]),
            CONSTRAINT [FK_AccountPermissions_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]) ON DELETE CASCADE
        );
        CREATE TABLE [AccountSessions] (
            [Id] uniqueidentifier NOT NULL,
            [SecretHash] nvarchar(64) NOT NULL,
            [AccountId] uniqueidentifier NOT NULL,
            [Device] nvarchar(64) NULL,
            [Created] datetime2 NOT NULL,
            [LastSeen] datetime2 NOT NULL,
            [Ends] datetime2 NOT NULL,
            [Slides] bit NOT NULL,
            [Revoked] datetime2 NULL,
            CONSTRAINT [PK_AccountSessions] PRIMARY KEY ([Id]),
            CONSTRAINT [FK_AccountSessions_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]) ON DELETE CASCADE
        );
        CREATE TABLE [AccountTokens] (
            [Hash] nvarchar(64) NOT NULL,
            [Purpose] int NOT NULL,
            [AccountId] uniqueidentifier NOT NULL,
            [EmailKey] nvarchar(64) NULL,
            [Ends] datetime2 NOT NULL,
            [Used] datetime2 NULL,
            CONSTRAINT [PK_AccountTokens] PRIMARY KEY ([Hash]),
            CONSTRAINT [FK_AccountTokens_Accounts_AccountId] FOREIGN KEY ([AccountId]) REFERENCES [Accounts] ([Id]) ON DELETE CASCADE
        );
        CREATE INDEX [IX_AccountAttempts_At] ON [AccountAttempts] ([At]);
        CREATE INDEX [IX_AccountAttempts_Kind_ClientHash_At] ON [AccountAttempts] ([Kind], [ClientHash], [At]);
        CREATE INDEX [IX_AccountAttempts_Kind_NameKey_At] ON [AccountAttempts] ([Kind], [NameKey], [At]);
        CREATE UNIQUE INDEX [IX_AccountLogins_AccountId_Provider] ON [AccountLogins] ([AccountId], [Provider]);
        CREATE UNIQUE INDEX [IX_AccountLogins_IdentityKey] ON [AccountLogins] ([IdentityKey]);
        CREATE INDEX [IX_AccountPermissions_Permission] ON [AccountPermissions] ([Permission]);
        CREATE INDEX [IX_Accounts_EmailKey] ON [Accounts] ([EmailKey]);
        CREATE UNIQUE INDEX [IX_Accounts_ReservedEmailKey] ON [Accounts] ([ReservedEmailKey]) WHERE [ReservedEmailKey] IS NOT NULL;
        CREATE UNIQUE INDEX [IX_Accounts_UserNameKey] ON [Accounts] ([UserNameKey]);
        CREATE INDEX [IX_AccountSessions_AccountId] ON [AccountSessions] ([AccountId]) INCLUDE ([Revoked], [Ends]);
        CREATE INDEX [IX_AccountSessions_Ends] ON [AccountSessions] ([Ends]);
        CREATE UNIQUE INDEX [IX_AccountSessions_SecretHash] ON [AccountSessions] ([SecretHash]);
        CREATE INDEX [IX_AccountTokens_AccountId] ON [AccountTokens] ([AccountId]) INCLUDE ([Purpose], [EmailKey], [Used]);
        CREATE INDEX [IX_AccountTokens_Ends] ON [AccountTokens] ([Ends]);
        """;

    private static readonly string[] applicationTables = ["[Member", "[Post", "[ShopOrder", "[AuditLine", "_Post"];

    [Test]
    public void The_tables_never_change_by_accident()
    {
        // The script of SQL Server, because it shows lengths and types; that of SQLite does not.
        using var db = AccountsDatabase.ModelOnly(DatabaseEngine.SqlServer);
        var script = db.Database.GenerateCreateScript().ReplaceLineEndings("\n").Split("GO\n")
            .Select(part => part.Trim()).Where(part => part.Length > 0 && !applicationTables.Any(part.Contains));
        Assert.That(string.Join("\n", script), Is.EqualTo(Tables.ReplaceLineEndings("\n")));
    }

    [Test]
    public void The_key_of_an_external_user_never_changes() =>
        Assert.That(AccountLogin.IdentityKeyOf("google", "https://accounts.google.com", "123"), Is.EqualTo("19f9aef9a37655a6560ee53ca6d48bb4c6a42580546bc8da76e4485b6fa9ab57"));

    [Test]
    public void Parts_of_the_key_do_not_flow_into_each_other() =>
        Assert.That(AccountLogin.IdentityKeyOf("a", "b", "cd"), Is.Not.EqualTo(AccountLogin.IdentityKeyOf("a", "bc", "d")));
}
