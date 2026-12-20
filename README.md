# GENESIS 2.0

[![PR](https://github.com/mihaigoctavian24/genesis-2.0/actions/workflows/pr.yml/badge.svg)](https://github.com/mihaigoctavian24/genesis-2.0/actions/workflows/pr.yml)

*[English](README.en.md)*

**GENESIS 2.0** este o platformă web pentru generarea și gestionarea orarelor într-o universitate cu mai multe facultăți. Fiecare secretariat de facultate își generează orarul cu un **algoritm genetic memetic**, iar resursele comune (săli, profesori care predau la mai multe facultăți, discipline cuplate) sunt corelate automat între facultăți. Conflictele rămase se rezolvă în threaduri de discuție, cu propuneri verificate automat, iar orarele se publică fără riscul de dublă rezervare.

> **Stadiu:** proiect de sfârșit de an, cu Universitatea Româno-Americană din București ca universitate pilot. Arhitectura și algoritmul sunt proiectate complet și documentate aici; implementarea urmează.

## Ce face

- **Generare automată** a orarului fiecărei facultăți, cu zero suprapuneri de săli, profesori și grupe ca țintă, în câteva minute.
- **Recurență pe săptămâni**: activități săptămânale, la două săptămâni, pe module de 7 săptămâni sau reprogramări punctuale, toate exprimate printr-o singură reprezentare (masca de săptămâni).
- **Corelare între facultăți**: ce au planificat celelalte facultăți apare automat ca indisponibil, iar disciplinele comune se planifică o singură dată.
- **Ajustare interactivă**: mutarea activităților prin drag & drop, cu harta locurilor posibile calculată în timp real.
- **Conflicte și publicare**: threaduri de conflict cu propuneri de rezolvare, publicare serializată garantată la nivelul bazei de date.
- **Orare personale** pentru profesori și studenți, în română și engleză.

## Structura codului

- `src/` — backend .NET (API, motor de generare, planificare, worker, Aspire)
- `tests/` — teste automate
- `web/` — aplicația Next.js
- `contracts/` — contractul OpenAPI
- `deploy/` — imagini și artefacte de implementare
- `docs/` — documentația

## Documentația

Documentația completă este în [`docs/`](docs/README.md):

| | |
|---|---|
| [Prezentare](docs/01-prezentare.md) | [Cerințe](docs/02-cerinte.md) |
| [Stadiul cunoașterii](docs/03-stadiul-cunoasterii.md) | [Arhitectura](docs/04-arhitectura.md) |
| [Modelul de date](docs/05-modelul-de-date.md) | [Algoritmul](docs/06-algoritmul.md) |
| [Parametri și reglaje](docs/07-parametri-si-reglaje.md) | [Corelare, conflicte și publicare](docs/08-corelare-conflicte-publicare.md) |
| [Interfața](docs/09-interfata.md) | [API și timp real](docs/10-api-si-timp-real.md) |
| [Securitate](docs/11-securitate.md) | [Instalare și operare](docs/12-instalare-si-operare.md) |
| [Testare și evaluare](docs/13-testare-si-evaluare.md) | [Ghid de utilizare](docs/14-ghid-de-utilizare.md) |

## Tehnologii

.NET 11 (ASP.NET Core, EF Core), PostgreSQL, Hangfire, SignalR, Redis · Next.js, React, TypeScript, Tailwind CSS · Supabase Auth · Resend.

## Licență

© 2026 Mihai G. Octavian. Documentația este licențiată sub [CC BY 4.0](LICENSE-docs), iar codul sub [licența MIT](LICENSE).
