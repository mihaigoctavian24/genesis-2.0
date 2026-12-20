# GENESIS 2.0

[![PR](https://github.com/mihaigoctavian24/genesis-2.0/actions/workflows/pr.yml/badge.svg)](https://github.com/mihaigoctavian24/genesis-2.0/actions/workflows/pr.yml)

*[Română](README.md)*

**GENESIS 2.0** is a web platform for generating and managing timetables in a university with several faculties. Each faculty office generates its own timetable with a **memetic genetic algorithm**, while shared resources (rooms, teachers who teach in several faculties, coupled courses) are coordinated automatically across faculties. Remaining conflicts are resolved in discussion threads with automatically verified proposals, and timetables are published with no risk of double booking.

> **Status:** end-of-year project, with the Romanian-American University in Bucharest as the pilot university. The architecture and the algorithm are fully designed and documented here; implementation is next.

## What it does

- **Automatic generation** of each faculty's timetable, targeting zero room, teacher and group clashes, within minutes.
- **Week-based recurrence**: weekly, fortnightly, 7-week module and one-off rescheduled activities, all expressed by a single representation (the week mask).
- **Cross-faculty coordination**: what other faculties have scheduled automatically appears as unavailable, and shared courses are scheduled once.
- **Interactive adjustment**: drag & drop with a real-time feasibility map.
- **Conflicts and publishing**: conflict threads with resolution proposals; serialized publishing guaranteed at the database level.
- **Personal timetables** for teachers and students, in Romanian and English.

## Code layout

- `src/` — .NET backend (API, generation engine, scheduling, worker, Aspire)
- `tests/` — automated tests
- `web/` — Next.js application
- `contracts/` — OpenAPI contract
- `deploy/` — images and deployment artefacts
- `docs/` — documentation

## Documentation

The full documentation, in Romanian, is in [`docs/`](docs/README.md). Start with the [overview](docs/01-prezentare.md), the [architecture](docs/04-arhitectura.md) and the [algorithm](docs/06-algoritmul.md).

## Technologies

.NET 11 (ASP.NET Core, EF Core), PostgreSQL, Hangfire, SignalR, Redis · Next.js, React, TypeScript, Tailwind CSS · Supabase Auth · Resend.

## License

© 2026 Mihai G. Octavian. The documentation is licensed under [CC BY 4.0](LICENSE-docs) and the code under the [MIT License](LICENSE).
