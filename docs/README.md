# Documentația GENESIS 2.0

Documentația oficială a platformei GENESIS 2.0: ce problemă rezolvă, pe ce se sprijină, cum este construită și cum se folosește. Capitolele se pot citi în ordine sau independent; fiecare trimite la celelalte acolo unde se sprijină pe ele.

> **Stadiu:** sistemul este proiectat complet; implementarea urmează. Capitolele descriu aplicația așa cum este proiectată. Părțile care depind de cod (instalare, rezultate măsurate, capturi de ecran) sunt marcate și se completează odată cu implementarea.

## Cuprins

| # | Capitol | Conținut |
|---|---------|----------|
| 01 | [Prezentare](01-prezentare.md) | Problema, scopul, actorii, ce intră în versiunea 2.0, termenii cheie |
| 02 | [Cerințe](02-cerinte.md) | Catalogul cerințelor funcționale, tehnice și nefuncționale; cazurile de utilizare |
| 03 | [Stadiul cunoașterii](03-stadiul-cunoasterii.md) | Orarele universitare în literatură; algoritmii genetici, hibridizarea memetică, paralelismul; ce fundamentează alegerile proiectului |
| 04 | [Arhitectura](04-arhitectura.md) | Principii, straturi, componente, fluxuri, stack și deciziile de arhitectură |
| 05 | [Modelul de date](05-modelul-de-date.md) | Entitățile, diagramele ER, registrul de angajamente, invarianții |
| 06 | [Algoritmul](06-algoritmul.md) | Masca de săptămâni, cromozomul, constrângerile, GA memetic cu evaluare incrementală, insule, micro-solverul |
| 07 | [Parametri și reglaje](07-parametri-si-reglaje.md) | Parametrii motorului, efectul lor și cum se reglează |
| 08 | [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md) | Fazele de planificare, cuplajele, threadurile de conflict, forța majoră, publicarea serializată |
| 09 | [Interfața](09-interfata.md) | Personajele, ecranele, interacțiunile cheie, bilingvismul, accesibilitatea |
| 10 | [API și timp real](10-api-si-timp-real.md) | Endpoint-uri, joburi, evenimente în timp real, notificări, import și export |
| 11 | [Securitate](11-securitate.md) | Autentificare, roluri, autorizare, amenințări, protecția datelor |
| 12 | [Instalare și operare](12-instalare-si-operare.md) | Găzduire, configurare, CI/CD, backup, observabilitate |
| 13 | [Testare și evaluare](13-testare-si-evaluare.md) | Strategia de testare, seturile de date, protocolul experimental |
| 14 | [Ghid de utilizare](14-ghid-de-utilizare.md) | Pașii principali pentru fiecare rol |
| — | [Bibliografie](bibliografie.md) | Sursele citate |

## Trasee de lectură

- **Pe scurt:** 01 → 04 → 06.
- **Algoritmul:** 03 → 06 → 07 → 13.
- **Aplicația:** 01 → 02 → 08 → 09 → 14.
- **Implementare și operare:** 04 → 05 → 10 → 11 → 12.
