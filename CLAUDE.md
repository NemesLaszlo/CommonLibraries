# CommonLibraries

@AGENTS.md

`AGENTS.md` (imported above) owns the loop, the landing rules and everything about this repo. `REVIEW.md` holds the
review questions. This file holds only what Claude Code needs on top of them.

Three libraries for ASP.NET Core applications on .NET 10: errors and logging, paging, migrations, background jobs, caching,
security headers and hosting of a frontend. Applications add them as a git submodule, as source, and switch on what they
want through the `Common()` builders. Several servers and four database engines are the normal case.

## Where to work

Tests are in `CommonLibraries.Tests/`, and one without a folder is in the same folder as the test named before it. Other
paths start at the root of the repository.

| If the task touches... | Work in | Read first | Proven by (`CommonLibraries.Tests/`) |
|---|---|---|---|
| Contexts, schemas, migrations and their lock | `CommonLibraries.Core/Database/` | `docs/database.md` | `Core/SchemaTests`, `Core/ModelOrderAndPopulateTests`, `Live/LiveTests` (the lock) |
| The engine that the installation chooses | `CommonLibraries.AspNetCore/Database/` | `docs/database.md` | `AspNetCore/AppDbFactoryTests` |
| Paging and order | `CommonLibraries.Core/Pagination/` | `docs/queries.md` | `Core/QueryHelperTests` |
| Encryption and other extensions | `CommonLibraries.Core/Extensions/` | `docs/queries.md`, Other extensions | `Core/EncryptExtensionsTests`, `Core/ExtensionsTests` |
| Error responses, input checks, credentials in logs | `CommonLibraries.Core/ErrorHandling/`, `CommonLibraries.AspNetCore/Filters/`, `CommonLibraries.AspNetCore/Services/LogHelperService/` | `docs/errors-and-logging.md` | `AspNetCore/FiltersTests`, `RedactionTests` |
| Scheduled and long-running jobs | `HostedJobs/`, `LongPollingJobs/` in `CommonLibraries.AspNetCore/` | `docs/jobs.md` | `AspNetCore/HostedJobsTests`, `LongPollingJobsTests` |
| One server for each run of a job | `CommonLibraries.AspNetCore/HostedJobs/Runs/` | `docs/jobs.md` | `AspNetCore/JobRunTests` |
| `/health/live` and `/health/ready` | `CommonLibraries.AspNetCore/Health/` | `docs/health.md` | `AspNetCore/HealthTests` |
| The `database` commands | `DatabaseCli/`, `Cli/` in `CommonLibraries.AspNetCore/` | `docs/database.md` | `AspNetCore/CliTests`, `DatabaseCopyTests`, `Live/LiveTests` |
| CORS, headers, hosting a frontend | `Cors/`, `SecurityHeaders/`, `Frontend/` in `CommonLibraries.AspNetCore/` | `docs/browser.md` | `AspNetCore/HeadersTests`, `FrontendTests` |
| Mistakes in the settings, found at the start | `CommonLibraries.Core/Settings/` | `docs/settings.md` | `Core/SettingsReaderTests` |
| Updating `appsettings.json` | `CommonLibraries.AspNetCore/Services/AppSettingsPatch/` | `docs/settings.md` | `AspNetCore/AppSettingsPatchTests` |
| Permissions | `Authorization/` in `CommonLibraries.Accounts/` | `docs/permissions.md` | `Accounts/Authorization/` |
| Accounts, login, sessions | `Services/`, `Controllers/`, `Models/` in `CommonLibraries.Accounts/` | `AGENTS.md`, Code | `Accounts/`; tables also `Accounts/Database/AccountTablesTests` with the servers |
| Deleting an account, `make-admin` | `Services/Accounts/`, `Cli/` in `CommonLibraries.Accounts/` | `docs/accounts.md` | `Accounts/Accounts/DeleteAccountTests`, `Accounts/Cli/` |
| The logins: password, directory, Windows, providers | `Services/Login/` in `CommonLibraries.Accounts/` | `docs/sign-in.md` | `Accounts/Login/`; directories and a provider in its `*LiveTests` |
| Settings of accounts and login | `CommonLibraries.Accounts/Settings/`, `appsettings.sample.json` | `docs/settings.md` | `Accounts/Settings/` |
| Caches | `CommonLibraries.AspNetCore/Cache/`, `CommonLibraries.Caching/` | `docs/caching.md` | `AspNetCore/CacheTests`, `Live/LiveTests` |
| How it looks to an application | `samples/BookStore/` | `docs/getting-started.md` | CI runs the sample |
| Checks and releases | `.github/workflows/` | `AGENTS.md`, Releasing | the checks of the pull request; `release.yml` runs only on a tag |

## Rules

- Run the loop without being asked: `start-work` before the first edit of a code change, `review-code` after the
  last one, `finish-work` before saying anything is done. Say in one line which step you are on.
- Query Microsoft Learn (in `.mcp.json`) or Context7, if you have it, before coding against a library, SDK, CLI tool or
  GitHub action.
- C#: questions about a symbol (callers, implementations, unused code) go to the LSP tool first, if you have it; grep is
  for text in docs, settings and strings.
- Before you change a public member, a setting or a table, think of an application that updates the submodule and changes
  nothing else.
- Models: agents that plan, investigate or review correctness run on **fable**; agents that build, and the design side
  of reviews, run on **opus**. Never downgrade an agent without asking.
- Builders do the building: a task or a fix goes to its builder agent, unless it is a one-line change.
- Ask questions as a choice of options with a recommendation first, one decision at a time.
- Apply `/unslop` to every commit message, report, plan, doc edit and comment.

## Agents

Each agent ends with project notes: what matters in this repo for its job.

| Agent | Role | Model |
|---|---|---|
| Feature Planner (`feature-planner`) | Plans against the public API, stored data, several servers and every engine, read-only | fable |
| DeepDive (`deepdive`) | Root causes in migrations, jobs, caches and the request pipeline, read-only | fable |
| Security Vulnerability Scanner (`security-vulnerability-scanner`) | Redactors, encryption, CORS and headers, read-only | fable |
| Clean Code Architect (`clean-code-architect`) | The three libraries, their tests, the sample, docs | opus |
| DevOps Automator (`devops-automator`) | Workflows, the servers of the live tests, releases | opus |

## Which skill runs which agent

| Step | Skill | Agents |
|---|---|---|
| Start | `start-work` | `plan-feature` (Feature Planner) drafts, `review-plan` (fresh reviewers) reviews |
| Build | `implement` | Clean Code Architect or DevOps Automator, per task |
| Review | `review-code` | fresh reviewers; fixes by the builder that owns each file |
| Finish | `finish-work` | main context |
| Any | `investigate` | DeepDive |
| Before a release | `security-scan` | Security Vulnerability Scanner |

## Hand-offs between agents

- Bug: DeepDive (`investigate`) → the builder that owns the file, with the handoff as its brief, or `plan-feature`
  when the fix has several tasks → `review-code`.
- Security: Security Scanner (`security-scan`) → the owner's yes for a sensitive area (`REVIEW.md`) →
  the builder that owns each file → `review-code`.
- Another server for the live tests: DevOps Automator (`compose.yaml`, `ci.yml`) → Clean Code Architect (tests).
- Applications that use the libraries are updated afterwards, in their own repos.
