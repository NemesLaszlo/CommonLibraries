# Agent workflow

How work happens in this repository, for any person or coding agent. Claude Code imports this file from `CLAUDE.md`.
The setup is [claude-code-harness](https://github.com/NemesLaszlo/claude-code-harness), cut down to what a few .NET
libraries need. Contributors do not have to use it; `CONTRIBUTING.md` is enough for a pull request.

## The loop

| Step | Skill | What happens |
|---|---|---|
| Start | `start-work` | Reads the repo's state and sizes the change. Small: build it. Otherwise `plan-feature` drafts `_Plans/<topic>-YYYY-MM/PLAN.md`, `review-plan` reviews it, the owner approves. No code before that. |
| Build | `implement`, or directly for a small change | One builder agent per task, each with its test. |
| Review | `review-code` | Scope resolved with git, depth by size and risk, every finding refuted with quoted evidence, fixes re-reviewed until clean. |
| Finish | `finish-work` | Docs moved, checks with their numbers, a report with proposed commit messages. |

Also: `investigate` (root cause before fixing a bug you do not understand), `security-scan` (before a release),
`unslop` (every text a person will read).

A change is **small** when it touches a few files and none of the public API, stored data, credentials or the
workflows. Anything else gets a plan.

## How a change lands

- Nothing is committed or pushed unless the owner asks. Never stash, reset, clean or check out over uncommitted work.
- Contributors open a pull request against `main`; the checks in `ci.yml` and `codeql.yml` must pass.
- A commit holds one coherent change with its tests and docs, staged by name. The subject says what changed, in the
  imperative; the body says why. No plan or finding ids, no AI co-author trailers or "Generated with" lines.
- Never force-push `main`.

## Plans and evidence

Plans (`_Plans/`) and review packs (`.local/`) are git-ignored: they stay on the machine. A claim that something works
points at its proof: a test that fails without the change, a request and response pair, or a measured number. Say
plainly what was not verified, above all which database engines a change was not run on.

## Models

Agents that plan, investigate or review correctness run on **fable**; agents that build, and the design side of
reviews, run on **opus**. A review's serious findings are refuted by the model that did not find them. When fable is
not available, name opus for the run and record that the second opinion was lost.

## Working together

- Uncommitted changes that are not yours belong to someone: never overwrite, stage or revert them; ask.
- One build or test run at a time: parallel `dotnet` runs collide on `bin` and `obj`. Review agents read, never build.

## Never

- Write code for a plan-size change before the plan is approved, or call work done before `review-code` is clean.
- Read or print secrets. Never put a key or a real connection string in code, a test, a sample, a doc or a commit.
- Weaken a test, an analyzer, a warning setting or a review step to make a change pass.
- Change an invariant below without the owner's decision recorded.

## This repository

### Layout

| Path | What |
|---|---|
| `CommonLibraries.Core/` | What a service needs without HTTP: EF Core context, migrations, paging, errors, extensions |
| `CommonLibraries.AspNetCore/` | Start-up builders, filters, headers, frontend, jobs, cache, commands. Uses Core |
| `CommonLibraries.Caching/` | Redis and database caches. Uses AspNetCore |
| `CommonLibraries.Tests/` | NUnit tests; those in `Live/` need the servers of `compose.yaml` |
| `samples/BookStore/` | A web application that uses all three; CI runs it |
| `docs/` | Guides linked from `README.md` |

Start-up methods, extension methods and errors are in the namespace `CommonLibraries`; other types are in the namespace
of their folder.

### Commands and checks

```bash
dotnet build -c Release                       # 0 warnings; CI treats them as errors
dotnet test -c Release                        # live tests are skipped
dotnet format --verify-no-changes
```

Live tests, against PostgreSQL, SQL Server, MySQL and Redis in Docker:

```bash
docker compose -f CommonLibraries.Tests/compose.yaml up -d --wait
COMMONLIBRARIES_LIVE_TESTS=1 dotnet test -c Release --filter TestCategory=Live
docker compose -f CommonLibraries.Tests/compose.yaml down
```

### Hard invariants and one-way doors

- Project paths and namespaces stay: other projects reference them through a git submodule.
- Texts from `Encrypt` are stored by applications. `Decrypt` reads every version ever written; a new format gets a new
  version byte.
- The table of `LongPollingJobInfo` and the cache tables exist in installations. A new column is a breaking change,
  because each application has to add a migration.
- The name of the migration lock depends on the database and schema only. Changing it lets an old and a new version of an
  application migrate at the same time.
- Settings names, command line options and the fields of `ErrorResponseDTO` stay.
- Credentials never reach a log: `RequestUrlRedactor` and `RequestHeaderRedactor` stay in front of every logged URL and
  header.
- The libraries stay neutral: no names, texts or defaults of an application that uses them.
- A dependency must be free to use in commercial products too, because the owner grants commercial licenses. Check it at
  every upgrade; some libraries changed theirs.
- `net10.0` is the only target until the owner decides otherwise.

### Releasing

Set `<Version>` in `Directory.Build.props`, move the Unreleased lines in `CHANGELOG.md` under the new version, commit,
then push the tag `v<version>`. `release.yml` runs the checks of `ci.yml` and creates the GitHub release. A tag is the
owner's to push. The libraries are not published on nuget.org.
