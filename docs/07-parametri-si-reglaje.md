# 7. Parametri și reglaje

Capitolul este catalogul parametrilor motorului de planificare: pentru fiecare parametru, valoarea implicită, intervalul admis, efectul asupra căutării și modul în care se stabilește. El descrie apoi cum se reglează automat parametrii numerici, ce poate ajusta un secretariat din interfață și ce rămâne în grija administratorului, profilurile de rulare predefinite, recomandările practice și capcanele frecvente. Capitolul presupune cunoscute mecanismele din [Algoritmul](06-algoritmul.md), la care trimite pentru definiții; este destinat atât celor care configurează o instalare, cât și celor care vor să înțeleagă de ce o generare se comportă într-un anume fel.

> **Stadiu:** motorul este proiectat complet, iar implementarea urmează în 2027. Valorile implicite din acest capitol sunt **puncte de plecare** stabilite la proiectare, din literatură sau din raționamente de proiectare. Configurația implicită a produsului va fi cea rezultată din reglarea automată descrisă în §14, nu neapărat cea din tabele; acolo unde sursele nu fixează o valoare, capitolul spune că ea se fixează la reglare sau la calibrarea pe datele pilot.

## 1. Organizarea parametrilor

### 1.1 Categoriile

Parametrii motorului se împart în cinci categorii, cu reguli diferite de stabilire și de modificare (Tabelul 7.1).

*Tabelul 7.1 — Categoriile de parametri.*

| Categorie | Ce cuprinde | Cum se stabilește | Cine îi modifică |
|-----------|-------------|-------------------|------------------|
| **structurali** | arhitectura algoritmului: numărul de insule, mărimea turneului, descendenții pe generație, adâncimea lanțurilor, regulile migrației | fixați de proiectare; se schimbă doar în experimente | nimeni, în exploatare |
| **numerici** | intensitățile și ratele: mărimea populației, rata de crossover, intensitatea căutării locale, explorarea banditului, pragurile de stagnare, zgomotul inițializării | valori implicite din literatură sau din proiectare, apoi **reglați automat** cu irace (§14) și înghețați | echipa de dezvoltare, prin reglare |
| **de problemă** | ponderile constrângerilor soft, pragurile lor, regulile secretariatelor, preferințele profesorilor | aleși de secretariat, prin **profiluri** și reguli | secretariatul facultății, profesorii (pentru preferințele proprii) |
| **de rulare** | modul (generare sau replanificare), bugetul de timp, seed-ul, plafonul de generații | aleși la pornirea fiecărei generări, peste profil | secretariatul facultății |
| **de execuție** | numărul de rulări concurente pe server, numărul de procesoare vizibile, colectorul de memorie | configurația de instalare | administratorul |

Există și o a șasea categorie, a **comutatoarelor experimentale**, care activează sau dezactivează componente ale motorului pentru studiile de ablație (de exemplu evaluarea incrementală, comparatorul lexicografic sau căutarea locală). Ele sunt acceptate doar de aplicația de experimente și sunt respinse de API în produs (vezi [Testare și evaluare](13-testare-si-evaluare.md)).

### 1.2 Unde stau parametrii și cum ajung la motor

Parametrii algoritmului formează o configurație, `GaConfig`, care face parte din instantaneul imutabil al problemei (*snapshot*). Drumul ei este următorul (Figura 7.1):

1. **Profilul.** Ponderile soft și configurația algoritmului se păstrează în profiluri de parametri (`engine_profile`), la nivelul instituției sau al unei facultăți (§12).
2. **Ajustările de rulare.** La pornirea unei generări, secretariatul alege un profil și poate ajusta câțiva parametri peste el (populația, operatorii, ponderile, bugetul de timp, seed-ul); parametrii structurali, inclusiv numărul de insule, nu se ajustează.
3. **Validarea.** API-ul validează configurația rezultată înainte de a salva instantaneul: intervalele din tabelele acestui capitol sunt **limite stricte**, iar comutatoarele experimentale sunt respinse în afara aplicației de experimente.
4. **Copierea.** Configurația validată se copiază în instantaneu și în înregistrarea rulării (`generation_run.ga_config`). O modificare ulterioară a profilului nu schimbă rulările vechi, ceea ce păstrează reproductibilitatea ([N-08](02-cerinte.md)).

```mermaid
flowchart LR
    P1[("Profilul instituției<br/>sau al facultății")] --> SEL["Secretariatul alege profilul"]
    SEL --> ADJ["Ajustări opționale:<br/>populație, operatori, ponderi,<br/>buget de timp, seed"]
    ADJ --> VAL{"Validare în API:<br/>intervale stricte,<br/>fără comutatoare experimentale"}
    VAL -- "respinsă" --> ERR["Eroare de validare"]
    VAL -- "acceptată" --> SNAP[("Instantaneul problemei<br/>cu GaConfig și seed")]
    SNAP --> RUN[("Rularea<br/>ga_config copiat")]
    SNAP --> W["Worker: algoritmul memetic"]
```

*Figura 7.1 — Drumul parametrilor de la profil la motor.*

Tabelele din secțiunile 2–11 folosesc numele parametrilor din configurație (în engleză, ca în cod), simbolul din [Algoritmul](06-algoritmul.md) și o coloană „Stabilire”, cu valorile: *fix* (fixat de proiectare), *irace* (reglat automat), *profil* (ales de secretariat) sau *rulare* (ales la pornirea generării).

## 2. Populația și inițializarea

*Tabelul 7.2 — Parametrii populației și ai inițializării.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `PopulationPerIsland` | $\mu$ | 128 | 32–512 | indivizi pe insulă; o populație mai mare înseamnă mai multă diversitate, dar mai puține generații în același buget | irace |
| `OffspringPerGeneration` | $\lambda$ | 16 | 1–64 | descendenți produși și inserați într-o generație *steady-state*; fixează granularitatea generației și deci semnificația pragurilor exprimate în generații | fix |
| `TournamentSize` | $k_t$ | 2 | 2–4 | presiunea de selecție; turneul binar are presiune moderată | fix |
| `InitGreedyShare` | $\pi_g$ | 0,5 | 0–1 | fracțiunea indivizilor inițiali construiți aproape lacom (*greedy*); restul se construiesc cu zgomot mare | irace |
| `InitNoise` | $\varepsilon_{\text{mic}}$, $\varepsilon_{\text{mare}}$ | 0,05; 0,5 | 0–1, cu mic < mare | zgomotul în alegerea poziției la construcția indivizilor inițiali; controlează diversitatea de pornire | irace |

**Cum acționează.** Mărimea populației este compromisul clasic dintre diversitate și numărul de generații: cu bugetul de timp fixat, o populație de două ori mai mare înseamnă, aproximativ, de două ori mai puține reînnoiri ale ei. Valoarea de pornire, 128 pe insulă (1 024 în total pe cele 8 insule), este în ordinul de mărime folosit de algoritmii memetici pentru orare [Jat și Yang, 2008]. Turneul binar este ales pentru presiunea lui moderată și pentru că nu cere un scor scalar [Goldberg și Deb, 1991]; mărimea lui nu se reglează. Inițializarea mixtă contrabalansează omogenizarea produsă de inițializarea euristică [Burke et al., 1998]: cu $\pi_g$ mare, populația pornește aproape fezabilă, dar puțin diversă; cu $\pi_g$ mic, invers.

## 3. Recombinarea și mutația

*Tabelul 7.3 — Parametrii recombinării și ai selecției operatorilor de mutație.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `CrossoverRate` | $p_0$ | 0,8 | 0–1 | probabilitatea crossover-ului pe blocuri la instanțe mici; 0 dezactivează recombinarea | irace |
| `CrossoverRateMin` | $p_{\min}$ | 0,3 | 0–1 | rata minimă la instanțe mari | fix (validat prin ablație) |
| `CrossoverSizeRef` | $n_0$ | 300 de serii | 100–2 000 | mărimea instanței de la care rata începe să scadă | fix (validat prin ablație) |
| `ConflictDirectedShare` | $\pi_{\mathrm{conf}}$ | 0,7 | 0–1 | fracțiunea mutărilor aplicate unor serii din mulțimea de conflict; restul se aplică unor serii oarecare | irace |
| `BanditExploration` | $c$ | 1,0 | 0,1–2,0 | cât explorează banditul UCB operatorii mai puțin încercați | irace |
| `BanditWindow` | $W_b$ | 200 de aplicări | 50–1 000 | lungimea ferestrei glisante pe care banditul calculează recompensele; o fereastră scurtă reacționează repede la schimbarea fazei, una lungă dă estimări mai stabile | irace |

**Rata de crossover dependentă de mărime.** Rata efectivă este $p_c(n) = p_0$ pentru $n \le n_0$ și $\max(p_{\min},\ p_0 \sqrt{n_0 / n})$ peste $n_0$ ([Algoritmul §9.4](06-algoritmul.md#94-crossover-ul-pe-blocuri)). Cu valorile implicite, o facultate cu 300 de serii folosește 0,8, una cu 900 de serii aproximativ 0,46, iar peste circa 2 100 de serii rata ajunge la plafonul de 0,3. Scăderea urmează constatarea din literatură că, pe instanțe mari, recombinarea aduce puțin peste căutarea locală [Lewis și Paechter, 2007]; valoarea de pornire $p_0 = 0{,}8$ este cea uzuală în algoritmii genetici pentru orare [Yang și Jat, 2011]. Contribuția reală a recombinării se măsoară prin ablație, iar dacă ea se dovedește nulă, rezultatul se raportează ca atare.

**Operatorii de mutație nu au probabilități fixe.** Cei cinci operatori (`ParityFlip`, `RoomOnly`, `Shift`, `SwapEqual`, `RoomRematch`) nu au rate configurate de mână: îi alege, la fiecare aplicare, banditul UCB al insulei, după eficiența lor recentă ([Algoritmul §9.6](06-algoritmul.md#96-selecția-adaptivă-a-operatorilor-banditul-ucb)). Singurii parametri sunt explorarea $c$ și fereastra $W_b$, ambii reglați empiric: garanția teoretică a regulii UCB presupune recompense staționare și mărginite [Auer et al., 2002], condiții care nu se păstrează aici, iar valorile de pornire urmează selecția adaptivă a operatorilor din literatură [Da Costa et al., 2008]. Fiecare generație aplică exact o mutație fiecărui descendent, înaintea căutării locale; nu există o „rată de mutație” separată.

## 4. Căutarea locală

*Tabelul 7.4 — Parametrii căutării locale.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `LocalSearchMoves` | $k_{LS}$ | 200 | 0–2 000 | numărul de mutări ale căutării LAHC pe fiecare descendent; **0 dezactivează caracterul memetic** | irace |
| `LahcHistory` | $L$ | 50 | 1–1 000 | lungimea istoricului LAHC: cât de mult tolerează căutarea pași temporar mai slabi | irace |
| `EliteSearchInterval` | $n_E$ | 50 de generații | 10–500 | cât de des trece cel mai bun individ al insulei prin căutarea lungă | irace |
| `EliteSearchBudget` | $U_E$ | $2 \cdot 10^7$ unități de lucru | $10^6$–$10^8$ | durata unei căutări lungi pe elită (estimată la 20–40 ms) | irace |
| `EjectionDepth` | $a_{\max}$ | 2 | 1–3 | adâncimea maximă a lanțurilor de ejecție | fix |
| `EjectionBranching` | $\beta_{ej}$ | 1 | 1–3 | câte serii poate ejecta un pas al lanțului | fix |

**Intensitatea căutării locale** este parametrul cu cel mai mare efect așteptat. Literatura arată că forma competitivă a algoritmului genetic pe orare este cea memetică, cu căutare locală aplicată fiecărui descendent [Burke et al., 1996; Abdullah și Turabieh, 2012], iar fără căutare locală algoritmii genetici nu găsesc soluții fezabile pe date reale [Alkan și Özcan, 2003]. Cu $k_{LS} = 200$, căutarea pe un descendent este estimată la 0,4–0,8 ms și domină costul unei generații, cum cere proiectarea. Un $k_{LS}$ mai mare intensifică exploatarea fiecărui descendent, dar reduce numărul de descendenți produși în buget; un $k_{LS}$ mai mic face invers.

**Istoricul LAHC** este singurul parametru al regulii de acceptare cu acceptare întârziată [Burke și Bykov, 2017]: o mutare se acceptă dacă nu e mai slabă decât soluția curentă sau decât cea de acum $L$ pași. Cu $L = 1$, căutarea devine o urcare strictă (*hill climbing*); cu $L$ mare, ea tolerează mai multe înrăutățiri temporare și explorează mai mult. Regula folosește costul doar prin comparații, deci nu are nevoie de o „temperatură” calibrată pe scara costului.

**Lanțurile de ejecție** au adâncimea limitată la 2 și ramificarea la 1, valorile din specificația micro-solverului, fiindcă costul lor crește exponențial cu adâncimea. Aceleași limite se aplică micro-solverului interactiv, unde bugetele de timp sunt stricte ([Algoritmul §14](06-algoritmul.md#14-micro-solverul-și-harta-de-fezabilitate)).

## 5. Insulele și migrația

*Tabelul 7.5 — Parametrii modelului cu insule.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `Islands` | $I$ | 8 | 1–16 (în experimente: 1, 2, 4, 8) | numărul de subpopulații logice; **fixat, independent de hardware**, pentru determinism | fix |
| `MaxThreads` | $\Phi_{\mathrm{cfg}}$ | automat | 1–$I$ | plafonul opțional al firelor de execuție ale unei rulări | fix (opțional) |
| `MigrationInterval` | $m$ | 32 de generații | 25–50 | lungimea unei epoci: câte generații evoluează insulele izolat între două migrații | fix |
| `Migrants` | — | 2 | 1–4 | câți indivizi trimite fiecare insulă la o migrație | fix |
| `MigrantTournament` | — | 3 | 2–5 | mărimea turneului prin care se aleg migranții | fix |
| `MigrationWarmupEpochs` | $e_0$ | 2 epoci | 0–5 | numărul de epoci inițiale fără migrație | fix |

**Numărul de insule nu este numărul de fire.** Cele 8 insule logice se multiplexează pe firele disponibile; numărul de fire este $\Phi = \max(1, \min(I, \lfloor \mathrm{ProcessorCount} / \mathrm{WorkerCount} \rfloor, \Phi_{\mathrm{cfg}}))$ ([Algoritmul §10.1](06-algoritmul.md#101-insulele)). Pe o mașină cu 8 vCPU și o singură rulare concurentă, fiecare insulă are firul ei; cu două rulări concurente, fiecare rulare primește 4 fire și insulele se rulează câte două pe fir. Rezultatul este identic în ambele cazuri, la același număr de generații; se schimbă doar timpul.

**Migrația.** Valorile urmează studiul empiric al lui Skolicki și De Jong: intervalul contează mult mai mult decât numărul de migranți, intervalele foarte scurte omogenizează insulele, iar unul sau doi migranți sunt suficienți [Skolicki și De Jong, 2005]. Intervalul de 32 de generații înseamnă 512 descendenți pe insulă, aproximativ patru reînnoiri ale unei populații de 128. Topologia (inel cu rotația destinației), caracterul sincron al migrației și regula „migrantul intră doar dacă e strict mai bun” nu sunt parametri: ele sunt condiții ale determinismului și ale protecției insulelor fezabile ([Algoritmul §10.2](06-algoritmul.md#102-migrația)). Intervalul de migrație nu se reglează automat; rămâne la valoarea din literatură.

## 6. Diversitatea

*Tabelul 7.6 — Parametrii mecanismelor de diversitate.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `ImmigrantRate` | $\iota$ | 0,05 | 0,05–0,10 | fracțiunea celor mai slabi indivizi înlocuiți cu imigranți constructivi | fix |
| `ImmigrantStagnation` | $S_{\mathrm{imm}}$ | 30 de generații | 10–200 | după câte generații fără îmbunătățire locală intră imigranții | irace |
| `RestartStagnation` | $S_{\mathrm{rst}}$ | 150 de generații | 50–500 | după câte generații fără îmbunătățire se reconstruiește jumătate din insulă, păstrând elita | fix |

Imigranții constructivi urmează ideea imigranților aleatori, găsiți mai robuști decât hipermutația în mediile dinamice [Cobb și Grefenstette, 1993]; pragul reconstruirii parțiale se sprijină pe studiile despre criteriile de terminare și repornire ale algoritmilor evolutivi [Ghoreishi et al., 2017]. Pragurile trebuie să rămână ordonate: imigranții intervin înaintea reconstruirii, iar reconstruirea înaintea opririi prin convergență (§7).

## 7. Oprirea, bugetul de timp și seed-ul

*Tabelul 7.7 — Parametrii de oprire și de rulare.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `Mode` | — | `generate` | `generate`, `replan` | scorul $(h, s)$ la generare sau $(h, p, s)$ la replanificare; pornirea la cald din versiunea publicată | rulare |
| `TimeBudgetSeconds` | — | 300 s | 10–1 800 s (aceeași limită în configurația motorului și la pornirea unei generări din API) | bugetul de timp real al rulării | rulare |
| `StagnationGenerations` | $S$ | 100 de generații | 50–1 000 | oprirea prin convergență: soluție fezabilă și cost soft neîmbunătățit de $S$ generații | fix |
| `MaxGenerations` | $G_{\max}$ | nelimitat | ≥ 1 | plafonul de generații; criteriul primar când se cere replicarea exactă | rulare |
| seed | — | generat de server | întreg pe 64 de biți | sămânța generatoarelor pseudoaleatoare; salvată cu rularea | rulare |

**Bugetul de timp.** Valoarea implicită de 300 s este ținta cerinței [N-01](02-cerinte.md): o generare completă pentru o facultate medie în cel mult 5 minute (percentila 95) pe 8 vCPU dedicate, cu 0 violări hard în cel puțin 95 % dintre rulări. Timpul se măsoară de la începutul fazei de motor, inclusiv construcția modelului și inițializarea populației.

**Ordinea criteriilor.** La fiecare barieră de epocă se verifică, în ordine: anularea cerută de secretariat, plafonul de generații, bugetul de timp și convergența ([Algoritmul §12](06-algoritmul.md#12-criteriile-de-oprire)). O rulare oprită pe timp sau prin anulare se oprește într-un punct dependent de ceas; de aceea fiecare rulare înregistrează numărul de generații atins.

**Seed-ul.** Dacă cererea de generare nu conține un seed, serverul generează unul și îl salvează. Același instantaneu, același seed și aceeași configurație dau, pe aceeași platformă și la același număr de generații, exact același rezultat, oricare ar fi numărul de fire ([Algoritmul §11](06-algoritmul.md#11-determinismul-și-reproductibilitatea)). Seed-ul este afișat în detaliile tehnice ale generării și se poate copia.

## 8. Parametrii de evaluare și de afișare

*Tabelul 7.8 — Parametrii care privesc evaluarea și indicatorul afișat.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `IncludeDraftOccupancy` | — | da | da / nu | include drafturile celorlalte facultăți ca ocupare externă soft (S12) | fix (dezactivabil) |
| `AdaptiveSoftWeights` | — | nu | da / nu | ajustarea adaptivă a ponderilor soft în timpul căutării, doar ca ghidaj | fix |
| `SoftBudgetPerSeries` | $\beta$ | 100 | 10–1 000 | scala indicatorului de 0–100 % afișat secretariatelor | calibrare pe datele pilot |
| `CapacityOversize` | $\theta$ | 1,5 | 1–3 | supradimensionarea tolerată a sălii în constrângerea S8 | profil |
| `HardDegreeUnits` | — | `Native` | `Native`, `TickWeek` | unitățile gradului hard: naturale, sau toate în tick·săptămână (doar pentru analiza de sensibilitate) | doar în experimente |

Alte mărimi ale modelului se stabilesc la configurarea instituției, nu în profil: pasul tick-ului (implicit 5 minute), fereastra instituțională (implicit 07:00–22:00) și grilele orare ale programelor ([Algoritmul §2](06-algoritmul.md#2-modelul-timpului-și-grila)).

**Indicatorul afișat.** Scorul de 0–100 % al unui orar fezabil este $100 \cdot \max(0, 1 - s / (\beta n))$, unde $s$ este costul soft și $n$ numărul de serii ([Algoritmul §7.3](06-algoritmul.md#73-indicatorul-afișat)). Valoarea $\beta = 100$ de puncte pe serie este definită la ponderile profilului implicit și **se calibrează pe datele pilot**, astfel încât un orar acceptat de secretariat fără ajustări să fie peste 90 %. Indicatorul nu participă la selecție; parametrul $\beta$ schimbă doar afișarea.

**Ponderile adaptive.** Opțiunea `AdaptiveSoftWeights`, dezactivată implicit, permite creșterea temporară a ponderilor constrângerilor soft încălcate de cel mai bun individ, în spiritul schemelor de ponderare adaptivă [Eiben et al., 1999]. Ea ghidează doar căutarea: scorul raportat și comparațiile finale folosesc întotdeauna ponderile profilului. Ponderile hard nu pot fi adaptate, fiindcă nu există.

## 9. Ponderile și pragurile constrângerilor soft

### 9.1 Ponderile

Costul soft este $s(x) = \sum_{k=1}^{14} w_k\, s_k(x)$, cu ponderi **întregi** $w_k$, câte una pentru fiecare constrângere soft S1–S14 ([Algoritmul §6.4](06-algoritmul.md#64-catalogul-constrângerilor-soft)). Ponderile fac parte din profil (§12) și sunt parametrii pe care un secretariat îi ajustează cel mai des. Sursele proiectului nu fixează valori numerice pentru ponderile profilurilor predefinite; ele se stabilesc la configurarea profilurilor și se calibrează pe datele universității pilot, împreună cu $\beta$ (§8). Tabelul 7.9 descrie efectul creșterii fiecărei ponderi.

*Tabelul 7.9 — Ponderile constrângerilor soft și efectul creșterii lor.*

| Pondere | Constrângere | Efectul unei ponderi mai mari |
|---------|--------------|-------------------------------|
| $w_1$ | preferințele profesorilor | intervalele de evitat și cele preferate, declarate de profesori, sunt respectate mai strict |
| $w_2$ | ferestre mari în program | programe mai compacte pentru grupe și profesori |
| $w_3$ | pauza de masă | se păstrează mai des o pauză în fereastra de masă |
| $w_4$ | aceeași disciplină de două ori pe zi | seriile aceleiași componente sunt împinse în zile diferite (important pe module, unde frecvențele se dublează) |
| $w_5$ | zi liberă preferată | ziua liberă preferată rămâne mai des liberă |
| $w_6$ | prea multe ore consecutive | blocuri continue mai scurte |
| $w_7$ | încărcarea zilnică maximă | mai puține zile supraîncărcate |
| $w_8$ | potrivirea capacității | sălile se potrivesc mai bine cu audiența; amfiteatrele mari rămân libere pentru cursurile mari |
| $w_9$ | clădirea „acasă” și deplasarea | mai puține deplasări între clădiri și mai puține săli în afara clădirilor facultății |
| $w_{10}$ | ordinea curs → seminar | cursul precedă mai des seminarul în săptămână |
| $w_{11}$ | stabilitatea față de versiunea de bază | mai puține mutări față de versiunea publicată (la replanificare, S11 devine componentă separată a scorului, §10) |
| $w_{12}$ | resursele din drafturile altor facultăți | mai puține coliziuni potențiale cu facultățile care generează în paralel |
| $w_{13}$ | distribuția echilibrată pe zile | încărcare mai uniformă a grupelor pe zilele săptămânii |
| $w_{14}$ | regulile soft ale secretariatelor | regulile soft introduse de secretariat (cu ponderea lor proprie) cântăresc mai mult |

Ponderile sunt întregi pentru ca toate scorurile să fie întregi, condiție a determinismului. Ele exprimă **prețuri relative**: dublarea tuturor ponderilor nu schimbă ordinea soluțiilor, deci nici rezultatul căutării, dar schimbă valoarea indicatorului afișat (§16).

### 9.2 Pragurile

Mai multe constrângeri soft au praguri de la care încep să penalizeze (Tabelul 7.10).

*Tabelul 7.10 — Pragurile constrângerilor soft.*

| Prag | Constrângere | Implicit | Observații |
|------|--------------|---------:|------------|
| $L_{\mathrm{gap}}$ | S2, ferestre | 24 de tick-uri (2 ore) | se penalizează doar partea ferestrei care depășește pragul |
| fereastra de masă $[\ell_1, \ell_2)$ și durata pauzei $\Lambda$ | S3, pauza de masă | se fixează în profil | penalizarea apare doar dacă există activități înainte și după fereastra de masă |
| $C_{\max}$ și distanța $b$ care unește activitățile într-un bloc | S6, ore consecutive | se fixează în profil | activitățile separate de mai puțin de $b$ tick-uri formează un singur bloc |
| $L_{\max}$ | S7, încărcarea zilnică | se fixează în profil | se aplică profesorilor și grupelor |
| $\theta$ | S8, capacitatea | 1,5 | o sală de cel mult 1,5 × audiența nu este penalizată |
| matricea timpilor de deplasare între clădiri | S9, deplasarea | dată a universității | se presupune că o furnizează secretariatul general |

### 9.3 Regulile și preferințele

Pe lângă ponderile globale ale profilului, două surse de date influențează costul soft fără a fi parametri ai motorului:

- **regulile soft ale secretariatelor** (`scheduling_rule` cu tărie soft, de exemplu `avoid_window`), fiecare cu ponderea ei, intră în S14;
- **preferințele profesorilor** (intervale preferate sau de evitat, zi liberă preferată), declarate de profesori sau, în numele lor, de secretariatul facultății, intră în S1 și S5.

Regulile **hard** ale secretariatelor (ferestre de timp, zile fixe, intervale blocate) nu au ponderi: ele restrâng domeniile sau intră în gradul hard H10 ([Algoritmul §6.2](06-algoritmul.md#62-catalogul-constrângerilor-hard)). Constrângerile hard nu se pot „cumpăra” cu penalizare soft; singura excepție de la o constrângere hard este forța majoră aprobată formal, iar ea nu este un parametru, ci o decizie înregistrată (vezi [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).

## 10. Parametrii replanificării

*Tabelul 7.11 — Parametrii modului de replanificare.*

| Parametru | Simbol | Implicit | Interval | Efect | Stabilire |
|-----------|--------|---------:|----------|-------|-----------|
| `ReplanDistance` | $c_{\mathrm{sală}}, c_{\mathrm{oră}}, c_{\mathrm{mască}}, c_{\mathrm{zi}}$ | 1; 3; 4; 5 | ordine strictă sală < oră < zi | costul fiecărui tip de schimbare față de versiunea publicată | fix |
| `ReplanCommunicatedWeight` | $\omega$ | 2 | 1–5 | cât de protejate sunt seriile deja comunicate studenților | fix |
| `ReplanPerturbFraction` | $\varphi$ | 0,03 | 0,02–0,05 | fracțiunea genelor reamplasate în copiile versiunii publicate la pornirea la cald | fix |
| `ReplanMaxRadius` | $z_{\max}$ | 3 | 1–5 | raza maximă a vecinătății deblocate în graful de conflicte | fix |

În modul de replanificare, scorul este $(h, p, s)$: după fezabilitate, criteriul următor este perturbarea $p$, adică suma ponderată a distanțelor față de versiunea publicată ([Algoritmul §15](06-algoritmul.md#15-replanificarea-cu-perturbare-minimă)). Ordinea costurilor (o altă sală costă mai puțin decât o altă oră, iar aceasta mai puțin decât o altă zi) este o cerință a modelului, nu doar o valoare implicită; validarea refuză configurațiile care nu o respectă. Raza vecinătății crește automat, de la 1 până la $z_{\max}$, doar dacă nu s-a găsit o soluție fezabilă în vecinătatea curentă; bugetul de timp se împarte între raze.

## 11. Parametrii de execuție

Parametrii de execuție țin de instalare și sunt în grija administratorului (vezi [Instalare și operare](12-instalare-si-operare.md)).

*Tabelul 7.12 — Parametrii de execuție ai procesului de fundal.*

| Parametru | Valoare recomandată | Efect |
|-----------|---------------------|-------|
| numărul de rulări concurente pe coada de generare (`WorkerCount`) | 1–2, stabilit explicit | câte generări rulează simultan pe o mașină; implicitul bibliotecii de joburi este nepotrivit pentru sarcini care folosesc intens procesorul |
| numărul de procesoare vizibile (`DOTNET_PROCESSOR_COUNT`) | egal cu numărul de vCPU dedicate | numărul de fire disponibile motorului; respectă și limitele containerului |
| colectorul de memorie | *Workstation* concurent (implicit) | varianta *Server* creează un fir de colectare pe procesor, care concurează cu insulele; se activează doar dacă măsurătorile o justifică |
| rulările concurente pe coada micro-solverului (`solver`) | 4 | reparările mari, rulate în fundal |

Cu 8 vCPU și o singură rulare concurentă, o generare folosește toate cele 8 fire; cu două rulări concurente, fiecare primește 4 fire. Rezultatul unei generări nu depinde de această alegere (doar durata ei), fiindcă numărul de insule logice este fix. Pe mașini cu mai mult de 8 vCPU pe rulare, firele suplimentare nu se folosesc.

## 12. Profilurile de rulare

### 12.1 Profilurile predefinite

Un **profil de parametri** (`engine_profile`) reunește un mod (generare sau replanificare), o configurație a algoritmului și ponderile S1–S14. La instalare se creează trei profiluri ale instituției:

*Tabelul 7.13 — Profilurile predefinite.*

| Profil | Mod | Ponderi soft | Buget implicit | Destinație |
|--------|-----|--------------|---------------:|------------|
| **Echilibrat** | generare | ponderile implicite, calibrate pe datele universității pilot înainte de pilot | 300 s | profilul propus implicit pentru orice generare |
| **Început de semestru** | generare | ponderile de confort (S1, S2, S3, S5, S6, S7, S13) reduse — punct de plecare: jumătate din valorile profilului „Echilibrat”, ajustat la calibrare; celelalte ca la „Echilibrat” | 600 s | prima generare a semestrului, când contează să se ajungă repede la un orar fezabil, pe date încă incomplete |
| **Replanificare** | replanificare | ca la „Echilibrat”, cu ponderea stabilității (S11) ridicată | 300 s | regenerarea parțială a unui orar publicat, în timpul semestrului; păstrează cât mai mult din orarul publicat |

Profilurile diferă deci prin destinație, prin ponderi și prin bugetul implicit; bugetul se poate schimba la fiecare generare (§7). Valorile numerice exacte ale ponderilor se fixează la calibrarea pe datele universității pilot și se scriu în datele inițiale ale instalării; tabelul fixează rolul fiecărui profil și sensul în care diferă. Profilurile instituției le administrează secretariatul general.

### 12.2 Profilurile facultății

Fiecare facultate își poate crea profiluri proprii, pornind de la cele ale instituției, cu numele, modul, configurația și ponderile ei; unul dintre profiluri poate fi marcat ca propus implicit. Numele unui profil este unic pentru proprietarul lui. La pornirea unei generări, configurația profilului ales se **copiază** în rulare, deci modificarea ulterioară a profilului nu afectează rulările anterioare și nici reproducerea lor.

### 12.3 Ajustările de rulare

În dialogul de pornire a generării, secretariatul vede profilul ales și poate ajusta, opțional, câțiva parametri peste el: populația, operatorii, ponderile, bugetul de timp și seed-ul (numărul de insule e fix). Interfața arată câte valori diferă de profil, ca ajustarea să rămână vizibilă. Cât rulează generarea, parametrii sunt doar de citit; ei apar, împreună cu seed-ul, într-o secțiune „Detalii tehnice”, restrânsă implicit, singurul loc din interfața secretariatelor unde apar termeni ca „algoritm genetic”, „insule” sau „LAHC” (vezi [Interfața](09-interfata.md)).

## 13. Cine ce poate ajusta

Tabelul 7.14 rezumă drepturile asupra parametrilor, după rolurile definite în [Securitate](11-securitate.md).

*Tabelul 7.14 — Drepturile asupra parametrilor și a datelor care influențează generarea.*

| Ce | Secretariatul facultății | Secretariatul general | Profesorul | Administratorul |
|----|:------------------------:|:---------------------:|:----------:|:---------------:|
| alege profilul și pornește o generare | ✓ | — | — | — |
| ajustări de rulare (populație, operatori, ponderi, buget de timp, seed) | ✓ | — | — | — |
| creează și modifică profilurile facultății (ponderi, configurație) | ✓ | — | — | — |
| vede profilurile instituției și ale facultății | ✓ | ✓ | — | — |
| modifică profilurile instituției (ponderile, pragurile, bugetul implicit) | — | ✓ | — | — |
| restricțiile hard și soft (`scheduling_rule`) ale facultății | ✓ (facultatea proprietară) | citire | citire (ale lui) | — |
| disponibilitatea și preferințele profesorului | ✓ (în numele profesorului afiliat, cu notificare) | citire | ✓ (proprii) | — |
| fixarea parității unei serii, blocarea plasărilor | ✓ | — | — | — |
| anularea unei generări în curs | ✓ | — | — | — |
| calendarul, perioadele de predare, grilele orare | — | ✓ | — | — |
| parametrii de execuție (rulări concurente, procesoare, colectorul de memorie) | — | — | — | ✓ |
| descărcarea instantaneului unei rulări, pentru depanare și reproducere | — | — | — | ✓ |
| comutatoarele experimentale și reglarea automată | — | — | — | — (doar aplicația de experimente, în afara produsului) |

Principiul de împărțire este simplu: secretariatul decide **ce înseamnă un orar bun** pentru facultatea lui (ponderi, reguli, preferințe, profiluri), administratorul decide **cu ce resurse** rulează motorul, iar **cum caută** motorul (parametrii structurali și numerici) se stabilește prin proiectare și prin reglare automată, nu din interfață. Ajustările de populație și de operatori disponibile la rulare există pentru demonstrații și pentru cazuri speciale; în exploatarea obișnuită, configurația reglată a profilului este cea recomandată (§15).

## 14. Reglarea automată cu irace

### 14.1 Principiul

Parametrii **numerici** ai motorului se reglează automat cu irace, o metodă de configurare automată bazată pe curse iterate, care elimină pe parcurs configurațiile dominate statistic [López-Ibáñez et al., 2016]. Reglarea face parte din metodă, nu este un detaliu de implementare, și se raportează explicit [Eiben și Smit, 2011]. Alegerea irace în locul altor configuratoare automate, precum ParamILS [Hutter et al., 2009] sau SMAC [Hutter et al., 2011], are trei motive: suportul nativ pentru parametri micști (întregi, reali, pe scară logaritmică), apelarea motorului ca program extern și testul pe ranguri cu care elimină configurațiile, potrivit unui scor lexicografic.

**Separarea reglării de test.** Reglarea se face **numai** pe un set sintetic de antrenare, `syn-train`: 24 de instanțe generate pe o grilă de trăsături (numărul de facultăți — 2, 4 sau 8; procentul de profesori partajați — 10 % sau 30 %; gradul de ocupare a sălilor — 60 % sau 85 %; procentul de serii la două săptămâni sau modulare — 0 % sau 30 %). Fiecare instanță sintetică este construită pornind de la un orar-soluție ascuns, deci este fezabilă prin construcție. Configurația rezultată, notată $\theta^{*}$, se **îngheață** și se folosește neschimbată pe toate instanțele de test: datele universității pilot, setul sintetic de test `syn-test` (generat cu alte seed-uri) și instanțele publice. Nicio decizie de configurare nu se ia privind instanțele de test.

```mermaid
flowchart LR
    TR[("syn-train<br/>24 de instanțe sintetice")] --> IR["irace: curse iterate,<br/>configurația implicită ca punct de plecare"]
    IR --> EL["Cele 5 configurații elite"]
    EL --> VER["Verificare la 300 s<br/>pe 8 instanțe, câte 10 rulări"]
    VER --> TH[("θ*: configurația înghețată")]
    TH --> TEST["Instanțele de test:<br/>datele pilot, syn-test, instanțe publice"]
    TH --> PROD["Configurația implicită a produsului"]
```

*Figura 7.2 — Reglarea automată și separarea ei de test.*

### 14.2 Spațiul de parametri

Se reglează doar parametrii marcați „irace” în tabelele de mai sus (Tabelul 7.15). Parametrii structurali, cei de problemă și intervalul de migrație nu se reglează: contribuția componentelor de arhitectură (operatorii, căutarea locală, insulele) se măsoară prin experimente de ablație, cu ceilalți parametri fixați la $\theta^{*}$.

*Tabelul 7.15 — Spațiul de parametri explorat de irace.*

| Parametru | Tip | Interval | Scară |
|-----------|-----|----------|-------|
| `PopulationPerIsland` | întreg | 32–512 | logaritmică |
| `CrossoverRate` | real | 0–1 | liniară |
| `ConflictDirectedShare` | real | 0–1 | liniară |
| `BanditExploration` | real | 0,1–2,0 | liniară |
| `BanditWindow` | întreg | 50–1 000 | logaritmică |
| `LocalSearchMoves` | întreg | 0–2 000 | liniară |
| `LahcHistory` | întreg | 1–1 000 | logaritmică |
| `EliteSearchInterval` | întreg | 10–500 | logaritmică |
| `EliteSearchBudget` | întreg | $10^6$–$10^8$ | logaritmică |
| `ImmigrantStagnation` | întreg | 10–200 | logaritmică |
| `InitGreedyShare` | real | 0–1 | liniară |
| `InitNoise` (mic, mare) | real | 0–1 | liniară, cu condiția mic < mare |

### 14.3 Setările reglării

- **Bugetul:** 3 000 de experimente pentru configurația completă a motorului.
- **Bugetul unui experiment:** 60 s pe mașina de referință (8 vCPU dedicate), cu 8 fire.
- **Punctul de plecare:** valorile implicite din acest capitol, date explicit ca configurație inițială.
- **Varianta elitistă:** configurațiile câștigătoare se păstrează între iterații.
- **Seed-ul reglării** este fix și publicat, distinct de seed-urile de test.

**Costul raportat.** irace compară configurațiile pe fiecare instanță prin ranguri, deci costul trebuie doar să păstreze ordinea lexicografică. Programul apelat de irace raportează

$$
c = h \cdot (S_{\max} + 1) + s,
$$

unde $S_{\max}$ este o margine superioară a costului soft al instanței, calculată din profil. Pentru $h$ mai mic, costul este întotdeauna mai mic, oricare ar fi $s$, deci ordinea „fezabilitatea înaintea calității” se păstrează. Scalarizarea există doar la interfața cu irace; motorul nu o folosește niciodată.

**Verificarea bugetului redus.** Reglarea la 60 s poate favoriza configurații rapide, dar mai slabe la 300 s. De aceea cele cinci configurații elite finale se rulează pe 8 instanțe din setul de antrenare, câte 10 rulări la 300 s; dacă ordinea lor diferă de cea dată de irace, se alege prima configurație la 300 s, iar discordanța se raportează.

**Echitatea comparațiilor.** Metodele de referință folosite în evaluare (de exemplu călirea simulată pe același evaluator) primesc **același buget de reglare**, pe aceleași instanțe: o metodă reglată comparată cu una nereglată ar măsura efortul de reglare, nu metoda [Eiben și Smit, 2011]. Protocolul experimental complet este descris în [Testare și evaluare](13-testare-si-evaluare.md).

> **Stadiu:** reglarea se execută după implementare. Configurația $\theta^{*}$ și istoricul reglării vor fi publicate odată cu rezultatele experimentale; până atunci, valorile din tabele sunt cele de pornire.

## 15. Recomandări practice

**Pentru secretariate:**

1. **Porniți de la profilul „Echilibrat”** și schimbați doar ponderile. Configurația algoritmului din profil este cea reglată; populația și insulele nu se ajustează pentru a „îmbunătăți” un orar.
2. **Rulați verificarea datelor înaintea generării** și rezolvați erorile blocante. Un preflight cu erori de infezabilitate garantează că nicio generare, oricât de lungă, nu va da un orar fără conflicte.
3. **Schimbați câte o pondere o dată** și comparați versiunile rezultate (scorul, conflictele, ferestrele, mutările). Ponderile sunt prețuri relative: creșterea uneia scade, implicit, importanța celorlalte.
4. **Folosiți regulile pentru cerințele locale** („profesorul X nu poate vineri după-amiaza”, „grupa Y are practică marți dimineața”), nu ponderile globale: o regulă hard restrânge domeniul exact acolo unde trebuie, iar una soft are ponderea ei proprie.
5. **Blocați ce e deja bun.** Plasările blocate nu se mai mută; regenerarea doar a unei părți a orarului se face prin blocarea restului.
6. **Pentru modificări în timpul semestrului, folosiți profilul „Replanificare”**, care păstrează cât mai mult din orarul publicat și nu rescrie ședințele deja ținute.
7. **Păstrați seed-ul** unei generări bune: împreună cu instantaneul salvat, el permite reproducerea exactă.

**Pentru administratori:**

1. Setați explicit numărul de rulări concurente pe coada de generare (1 sau 2) și numărul de procesoare vizibile egal cu vCPU-urile dedicate; o valoare greșită supraîncarcă nucleele sau lasă motorul cu prea puține fire.
2. Rulați motorul pe mașini dedicate, din aceeași clasă cu mașina de referință (8 vCPU), pentru ca ținta de 5 minute să rămână relevantă.
3. Pentru depanare, descărcați instantaneul rulării și reproduceți-o local cu același seed și același număr de generații, pe aceeași platformă.

**Pentru reglare și experimente:**

1. Nu reglați niciodată pe instanțele de test; folosiți doar setul de antrenare.
2. Pentru replicare exactă, opriți rulările după un număr fix de generații, nu după timp.
3. Raportați timpul CPU alături de timpul real atunci când comparați configurații cu numere diferite de fire.

## 16. Capcane frecvente

- **Compararea scorului afișat între profiluri diferite.** Indicatorul de 0–100 % depinde de ponderi și de $\beta$: același orar are scoruri diferite sub profiluri diferite. Două versiuni se compară prin scor doar dacă au fost evaluate cu aceleași ponderi; altfel se compară conflictele și indicatorii concreți (ferestre, mutări).
- **Confundarea indicatorului cu funcția de cost.** Motorul nu maximizează procentul afișat; el minimizează lexicografic (conflicte hard, apoi cost soft). Procentul este doar o proiecție a costului soft pentru soluțiile fezabile.
- **Încercarea de a „compensa” un conflict hard prin ponderi.** Nicio pondere soft nu poate face acceptabil un conflict hard: o unitate hard domină orice cantitate soft. Dacă un conflict nu se poate elimina, calea este verificarea datelor sau o cerere de forță majoră.
- **Mărirea bugetului de timp pe o instanță infezabilă.** Dacă preflight-ul raportează erori de infezabilitate, o rulare mai lungă nu ajută. Bugetul suplimentar este util doar când rularea se oprește pe timp cu conflicte reziduale, iar datele sunt fără erori.
- **Mărirea numărului de insule pentru viteză.** Insulele nu sunt fire: numărul de fire se stabilește automat din procesoarele disponibile. Schimbarea numărului de insule schimbă algoritmul (și rezultatul pentru același seed), nu viteza.
- **Dezactivarea căutării locale.** Cu `LocalSearchMoves = 0`, motorul devine un algoritm genetic fără componenta memetică, formă despre care literatura arată că nu găsește soluții fezabile pe date reale.
- **Migrație prea frecventă.** Intervalele foarte scurte omogenizează insulele și anulează avantajul lor; intervalul rămâne de aceea fixat la valoarea din literatură.
- **Crossover cu rată mare pe instanțe mari.** Pe instanțe mari, recombinarea se comportă ca o macro-mutație; de aceea rata scade automat cu mărimea instanței. Fixarea ei manuală la o valoare mare anulează această protecție.
- **Așteptarea reproducerii exacte după o oprire pe timp.** Oprirea pe timp și anularea depind de ceas. Reproducerea exactă cere același număr de generații, același instantaneu, același seed, aceeași configurație și aceeași platformă.
- **Reglarea pe datele pe care se raportează rezultatele.** Configurația s-ar adapta instanțelor de test, iar rezultatele ar fi supraestimate. Reglarea se face doar pe setul de antrenare, iar configurația se îngheață.
- **Modificarea unui profil pentru a „corecta” o rulare veche.** Rulările copiază configurația la pornire; modificarea profilului afectează doar generările viitoare.
