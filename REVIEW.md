# Review

What every review of a change checks, whoever does it. Each point is a yes-or-no question. A "no" blocks the change,
unless the owner accepts it with the reason recorded.

## Always

1. **Checks.** Do the build (no warnings), the tests and the format check pass, with the counts recorded? Did the live
   tests run when the change reaches a database or a cache server?
2. **The plan.** Does the change do what its plan or issue says, all of it and only that?
3. **Invariants.** Does it leave the hard invariants in `AGENTS.md` alone, or name the owner's decision?
4. **Tests.** Is new behaviour covered by a test that fails without it, and a bug fix by one that reproduced the bug?
5. **Secrets.** No keys, tokens or connection strings with credentials anywhere, exception messages included?
6. **Docs.** Did the XML comments, `README.md`, `docs/`, the sample and `CHANGELOG.md` move with it?
7. **Dependencies.** Is each new or bumped package needed, free of known advisories, and under a licence that allows
   distribution with a PolyForm Noncommercial library?
8. **Evidence.** Does every claim in the report point at a test, a capture or a measured number?

## Sensitive areas

On top of those in `.claude/skills/review-code/lenses.md`:

- **Credentials:** `EncryptExtensions`, the redactors in `Filters/`, and anything that logs a request or a setting.
- **Stored data:** `Database/`, `DatabaseCli/`, `AppSettingsPatchService`. Lost data is worse than a failed start.
- **Browser rules:** `Cors/`, `SecurityHeaders/`, `Frontend/`.
- **Release:** `.github/workflows/`, `Directory.Build.props`, `LICENSE`.

A finding here is never fixed without the owner's yes, and a blocker here is never waived.

## Project lenses

`(correctness)` runs on fable, `(design)` on opus.

### several-servers (correctness)

Applies when: migrations, jobs, caches or start-up code are in the scope. Applies to plans: yes.

Two servers run this at the same moment, and one of them is killed halfway. Is a table created twice, a job run or stored
twice, a lock left behind, a cached state older than the database? Does a wait end when the other server is gone?

### every-engine (correctness)

Applies when: SQL, a migration operation, a model or a stored value is in the scope. Applies to plans: yes.

Does it hold on SQLite, PostgreSQL, SQL Server and MySQL: quoted names, a schema that is not the default one, times
without a time zone, case-sensitive keys, an account that may not create tables? Which of them did a test run on?

### request-pipeline (correctness)

Applies when: a filter, a middleware or `CommonInitBuilder` is in the scope. Applies to plans: yes.

What happens when the response has already started, the caller has left, or the request matches no endpoint? Do error
responses still get their headers? Does the order that the docs give still work?
