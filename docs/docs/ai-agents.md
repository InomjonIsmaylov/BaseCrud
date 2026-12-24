# Using BaseCrud with AI agents

The BaseCrud repository ships an agent skill in [`skills/basecrud`](https://github.com/InomjonIsmaylov/BaseCrud/tree/master/skills/basecrud).
It teaches coding agents (Cursor, Claude Code, and others that read `SKILL.md` skills) how to set up BaseCrud,
add CRUD features, query and filter data, customize services, handle errors, upgrade, and build PrimeNG
tables against a BaseCrud API.

The skill covers **backend** (.NET / EF Core / services and endpoints) and **frontend** (Angular + PrimeNG lazy
`p-table`, filters, and error handling). Use `references/frontend.md` and `templates/frontend/` when the agent
works in a separate Angular repo or on UI-only tasks.

## What's in the skill

| Path | Purpose |
| --- | --- |
| `SKILL.md` | Entry point: version, task router, golden rules |
| `references/setup.md` | Packages, `IUserProfile`, `AddBaseCrudService` |
| `references/add-crud-feature.md` | Entity → DTOs → mapping → service → API |
| `references/querying.md` | List/query endpoints, `TResult` reads |
| `references/customizing.md` | Scoping, custom filters, rules, overrides |
| `references/errors-troubleshooting.md` | `ServiceResult`, HTTP mapping, symptom table |
| `references/upgrading.md` | Version-to-version upgrade notes |
| `references/frontend.md` | PrimeNG lazy table, filters, API contract, errors |
| `templates/*.cs.txt` | Copy-ready backend snippets (controller, service, DTOs, …) |
| `templates/frontend/*.txt` | Copy-ready Angular/PrimeNG table and client helpers |

Replace template placeholders (`{{Namespace}}`, `{{Entity}}`, `{{Entities}}`, `{{Key}}`, `{{UserKey}}`,
`{{DbContext}}`) before use.

## Install

Copy the `skills/basecrud` folder into your project:

| Agent | Destination |
| --- | --- |
| Cursor | `.cursor/skills/basecrud/` |
| Claude Code | `.claude/skills/basecrud/` |
| Other | `.agents/skills/basecrud/` |

Copy it into the frontend repository too if your Angular app lives separately; agents there use
`references/frontend.md`.

## Keep it current

The skill states the BaseCrud version it was written for ("Written for **BaseCrud 10.3.x**" in `SKILL.md`). When you
upgrade the packages, copy the skill again from the repository at the matching version so `references/upgrading.md`
and the router stay accurate.