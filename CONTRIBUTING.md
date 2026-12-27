# Contributing

Bug reports and pull requests are welcome. For anything larger than a small fix, open an issue first, so that we agree
on the change before you spend time on it.

## Building and testing

You need the .NET 10 SDK, and Docker for the tests against real servers.

```bash
dotnet build
dotnet test
dotnet format --verify-no-changes
```

To run the tests against PostgreSQL, SQL Server, MySQL and Redis as well:

```bash
docker compose -f CommonLibraries.Tests/compose.yaml up -d --wait
COMMONLIBRARIES_LIVE_TESTS=1 dotnet test --filter TestCategory=Live
```

In PowerShell, set the variable first: `$env:COMMONLIBRARIES_LIVE_TESTS = '1'`.

## Pull requests

- Add a test that fails without your change.
- Update the docs, and add a line under *Unreleased* in `CHANGELOG.md` when users will notice the change.
- A new setting needs a line with a comment in the `appsettings.sample.json` of its library. A test compares the two.
- Never commit a key, a password or a real connection string.
- `AGENTS.md` lists the things that must not change, such as names of settings. It also describes the Claude Code
  setup the maintainer works with; you do not need it.

## License of contributions

The project is under the [PolyForm Noncommercial License 1.0.0](LICENSE), and the maintainer also grants commercial
licenses. By opening a pull request you confirm that the contribution is yours to give, and you allow the maintainer,
László Nemes, to use and license it under any terms, commercial ones included. You keep the copyright to your work.
