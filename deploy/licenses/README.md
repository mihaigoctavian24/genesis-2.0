# Lista de licențe permise

Fișierul [`allowed.json`](allowed.json) este singura sursă pentru verificările de licență din integrarea continuă (SRS-LEG-07). Conține identificatori SPDX și se aplică la tot graful de dependențe, inclusiv la cele de dezvoltare și de test.

## Cum se folosește

- Pachetele NuGet: `scripts/check-licenses.sh` rulează `nuget-license` pe `genesis.slnx` cu `-a deploy/licenses/allowed.json`, cu dependențele tranzitive incluse.
- Pachetele npm: același script construiește lista separată prin `;` din fișier și o dă lui `license-checker-rseidelsohn --onlyAllow`, o dată pentru dependențele de producție și o dată pentru tot graful.
- Verificarea pe pull request, `dependency-review`, primește aceeași listă prin `allow-licenses`.

Un pachet cu o licență din afara listei oprește verificarea. Dacă o licență nouă e acceptabilă, se adaugă aici împreună cu o notă în secțiunea următoare; dacă nu, se înlocuiește pachetul. Licența FluentAssertions (Xceed) nu e permisă, de aceea testele folosesc AwesomeAssertions.

## Licențe cu cerințe în plus

| Licență | Unde apare acum | Observație de compatibilitate |
|---------|-----------------|-------------------------------|
| MPL-2.0 | `lightningcss`, `axe-core` | Copyleft la nivel de fișier: se aplică doar modificărilor aduse fișierelor acestor pachete, pe care proiectul nu le modifică. |
| LGPL-3.0-or-later | binarele `sharp-libvips` folosite de `next/image` | Legare dinamică, ca bibliotecă separată; codul proiectului nu e derivat din ea. Hangfire.Core, adăugat într-o fază ulterioară, se verifică la adăugare. |
| CC-BY-4.0 | `caniuse-lite` | Licență pentru date: cere atribuire, asigurată de inventarul SBOM și de fișierele de licență ale pachetului. |
| CC-BY-3.0 | `spdx-exceptions`, `spdx-ranges` | Date SPDX, doar la dezvoltare; același regim de atribuire. |
| Python-2.0, PSF-2.0 | `argparse` | Licență permisivă, doar la dezvoltare. |
| PostgreSQL | `Npgsql` | Licență permisivă, echivalentă cu BSD. |

## Distribuirea

Licența cu care se distribuie platforma în sine rămâne o întrebare deschisă (Q-20). Lista de mai sus privește doar dependențele de intrare. Inventarul publicat al componentelor este SBOM-ul fiecărei construcții (CycloneDX, pentru .NET și pentru web), atașat ca artefact la fiecare pull request.
