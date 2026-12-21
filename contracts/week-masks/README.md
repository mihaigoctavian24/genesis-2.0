# Vectori de afișare pentru măștile de săptămâni

`display-vectors.json` este contractul de afișare al recurenței: pentru o mască de săptămâni, o perioadă de predare și numărul întâlnirii din săptămână, fișierul fixează **codul semantic al insignei** (`RecurrenceBadge`) și **banda de săptămâni** (`WeekStrip`), după regulile de mai jos. Același fișier îl citesc testele xUnit din `tests/Genesis.Scheduling.Tests` (implementarea de referință `Genesis.Scheduling.Display`) și testele Vitest din `web/` (oglinda TypeScript). Nu există copii: fiecare suită îl citește de aici.

Codul semantic nu conține text tradus. Etichetele (`S`/`W`, `I`/`O`, `M2-I`, `×2`, `C·10`) vin din internaționalizare, ca vectorii să rămână independenți de limbă.

## Forma fișierului

```json
{ "version": 1,
  "vectors": [
    { "id": "P11.41-02", "mask": "0x1555",
      "period": { "code": null, "mask": "0x3FFF" },
      "meeting": 1, "weeks": 14,
      "badge": { "kind": "biweekly", "parity": "odd", "period": null, "weekCount": 7, "singleWeek": null, "doubled": false },
      "strip": { "cells": [1,0,1,0,1,0,1,0,1,0,1,0,1,0], "moduleSeparatorAfter": null } } ] }
```

| Câmp | Sens |
|------|------|
| `id` | identificator stabil și unic; prefixul arată familia |
| `mask` | masca seriei, text hexazecimal canonic |
| `period.code` | codul perioadei de predare (`M1`, `M2`, un cod de perioadă suplimentară); `null` pentru `FULL` |
| `period.mask` | masca perioadei de predare |
| `meeting` | indicele seriei în săptămână pentru aceeași formație (1, 2, …) |
| `weeks` | numărul de săptămâni al semestrului, 1…63; atâtea celule are banda |
| `badge.kind` | `weekly`, `biweekly`, `single` sau `custom` |
| `badge.parity` | `odd`, `even` sau `null` (doar pentru `biweekly`) |
| `badge.period` | codul perioadei; `null` pentru `FULL`, `single` și `custom` |
| `badge.weekCount` | numărul de săptămâni active din mască |
| `badge.singleWeek` | săptămâna unică, doar pentru `single` |
| `badge.doubled` | `true` când `meeting ≥ 2`, doar pentru `weekly` și `biweekly` |
| `strip.cells` | `weeks` valori `1` (activă) sau `0` (inactivă); celula `i` corespunde săptămânii `i + 1` |
| `strip.moduleSeparatorAfter` | `7` când perioada e `M1` sau `M2` și `weeks > 7`, altfel `null` |

## Reguli

- **Mască canonică:** `0x` urmat de cifre hexazecimale cu litere mari, fără zerouri la început (`^0x(0|[1-9A-F][0-9A-F]*)$`), exact forma scrisă de `WeekMask.ToHex`; ambele cititoare (`maskFromHex` și încărcătorul vectorilor din testele .NET) refuză orice altă formă, de exemplu `0x00FF`. Masca vidă apare o singură dată (`0x0`, în `EDGE-empty-mask`). Bitul 63 este mereu zero.
- **Transport:** în API, `weekMask` este un întreg JSON pe 64 de biți, iar un browser nu îl poate citi exact peste 2^53. Clientul construiește `bigint` din lista `weeks[]` sau din textul hexazecimal, niciodată din numărul JSON ([API și timp real](../../docs/10-api-si-timp-real.md#11-convenții), §1.1).
- **Domeniul:** ambele implementări refuză aceleași intrări: o mască negativă sau cu bitul 63 setat, o săptămână în afara 1…63, un număr de săptămâni al benzii în afara 1…63 și un număr de săptămâni pentru `Odd`/`Even` (`oddWeeks`/`evenWeeks`) în afara 0…63. În TypeScript, unde tipurile nu garantează asta, se refuză în plus numerele neîntregi și o mască care nu e `bigint`. Complementul se calculează doar în cele 63 de poziții (`WeekMask.Not`, respectiv `not`), niciodată cu `~` pe un `bigint`, care ar da un număr negativ. Vectorii conțin doar intrări valide; refuzurile sunt verificate de testele unitare ale fiecărei implementări.
- **Regulile insignei (ordinea contează):** `m` este masca seriei, iar `D` masca perioadei de predare.
  1. `popcount(m) = 1` → `single`, verificat primul, inclusiv când `m = D`; `period: null`, `doubled: false`.
  2. `m = 0` sau `m ⊄ D` → `custom`, `weekCount = popcount(m)`, `period: null`, `doubled: false`; intrarea nu aruncă excepție.
  3. `m = D` → `weekly`, inclusiv când `D` are doar săptămâni impare sau doar pare.
  4. `m` = perioada intersectată cu săptămânile impare (`m = perioadă ∧ impar`, cu `|m| < |D|`) → `biweekly`, paritate `odd`; `m` = perioada intersectată cu săptămânile pare (`m = perioadă ∧ par`) → `biweekly`, paritate `even`. Masca seriei este deci perioada restrânsă la o paritate, nu perioada întreagă (aceea e regula 3).
  5. orice altceva → `custom`.
  6. `weekly` și `biweekly` poartă `period` (`null` pentru `FULL`) și `doubled = (meeting ≥ 2)`.
- **Separatorul de module:** apare după săptămâna 7 doar pentru `M1` sau `M2` și doar dacă `weeks > 7`; la 7 săptămâni sau mai puține nu există celulă după separator.

## Familii de vectori

| Prefix | Conținut |
|--------|----------|
| `P11.41-01…08` | opt exemple de referință pe un semestru de 14 săptămâni, verificate de mână: săptămânal, la două săptămâni impar și par, `M1`, `M2` impar, `M1` cu întâlnire dublă, o singură săptămână și o mască personalizată |
| `N-01…63-weekly` | câte o familie pentru fiecare N = 1…63, săptămânal pe `FULL`; pentru un set de N-uri (inclusiv 2, 53, 54, 62, 63) și variantele `odd`, `even`, `last`, `first-half` și dublări |
| `HI-*` | măști cu biți peste poziția 53, inclusiv săptămâna 63 (bitul 62) |
| `SB-*` | măști cu o singură săptămână (1, 7, 8, 14, 53, 54, 62, 63), inclusiv o perioadă formată dintr-o singură săptămână |
| `MOD-*` | `M1` și `M2` la 7, 8, 14, 20 și 63 de săptămâni, cu și fără separator, cu întâlnire dublă |
| `EXTRA-*` | perioade suplimentare (`P10`, o perioadă necontiguă, una în zona înaltă) |
| `EDGE-*` | cazurile-limită ale regulilor: mască vidă, mască în afara perioadei, perioade doar cu săptămâni impare sau pare, întâlnire dublă pe `single` și `custom`, mască peste numărul de săptămâni |

## Cum au fost produse valorile

Valorile așteptate nu provin din niciuna dintre cele două implementări (altfel vectorii ar verifica doar că implementarea e de acord cu ea însăși). Au fost scrise de un script independent, necomis, care lucrează pe **mulțimi de numere de săptămână**, nu pe biți: formează `I` (săptămânile impare ale lui `D`) și `P` (cele pare), aplică regulile insignei în ordinea de mai sus, completează banda celulă cu celulă și scrie măștile în hexazecimal. Scriptul verifică la rulare cele opt exemple de referință (mască, tip, paritate, perioadă, număr de săptămâni, bandă), scrise de mână înaintea lui, iar exemplele au prioritate: dacă scriptul nu s-ar potrivi cu ele, scriptul ar fi greșit.

Specificația: regulile de afișare din [Algoritmul de generare a orarului](../../docs/06-algoritmul.md#31-definiție-și-operații), §3.1, și transportul măștilor din [API și timp real](../../docs/10-api-si-timp-real.md#11-convenții), §1.1. Prefixul `P11.41` al primelor opt identificatoare este doar un nume stabil, nu o trimitere.
