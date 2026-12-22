# 6. Algoritmul de generare a orarului

Capitolul descrie motorul de planificare al GENESIS 2.0: modelul timpului, reprezentarea recurenței prin măști de săptămâni, reprezentarea soluției, modul în care o facultate „vede” restul universității, catalogul constrângerilor, funcția de cost, evaluatorul incremental și algoritmul memetic care îl folosește, împreună cu cele trei regimuri care împart același evaluator: diagnosticul de fezabilitate dinaintea generării (*preflight*), micro-solverul interactiv și replanificarea cu perturbare minimă. Este capitolul central al documentației: toate celelalte capitole care ating generarea, editarea manuală, conflictele sau publicarea se sprijină pe noțiunile definite aici. Valorile parametrilor sunt prezentate doar cât e nevoie pentru a înțelege mecanismele; catalogul lor complet, cu intervalele și modul de reglare, este în [Parametri și reglaje](07-parametri-si-reglaje.md).

> **Stadiu:** motorul este proiectat complet, iar implementarea urmează în 2027. Proprietățile enunțate în capitol (corectitudinea evaluării incrementale, determinismul, necesitatea condițiilor din preflight) decurg din proiectare și vor fi verificate prin teste automate. Cifrele de cost și de durată sunt **estimări de proiectare**, obținute din numărul de operații, nu măsurători; rezultatele măsurate vor fi raportate în [Testare și evaluare](13-testare-si-evaluare.md).

## 1. Problema și principiile motorului

### 1.1 Ce face problema diferită

Formularea clasică a problemei orarului universitar este una închisă: o singură facultate, o săptămână-tip, fiecare activitate o dată pe săptămână, pe o grilă comună de intervale. GENESIS 2.0 trebuie să depășească această formulare în trei privințe:

1. **Recurența nu este uniformă.** Activitățile pot avea loc săptămânal, o dată la două săptămâni (în săptămânile pare sau impare), pe module de 7 săptămâni cu frecvențe dublate sau de mai multe ori pe săptămână ([R-09, R-10, R-11](02-cerinte.md)).
2. **Problema nu este închisă.** O facultate își planifică orarul în timp ce sălile, profesorii comuni și unele grupe sunt deja parțial ocupate de alte facultăți ([R-08, R-19](02-cerinte.md)).
3. **Pe lângă generarea completă, sunt necesare reparări locale rapide:** mutarea prin tragere (*drag & drop*), reprogramările punctuale și propunerile pentru rezolvarea conflictelor ([R-05, R-15](02-cerinte.md)).

Răspunsul la toate trei pornește de la două idei: **masca de săptămâni**, care reduce orice tipar de recurență la o operație pe un cuvânt de 64 de biți, și **ocuparea externă**, care tratează ce au planificat celelalte facultăți ca indisponibilitate a resurselor.

### 1.2 Principiile de proiectare

Motorul urmează câteva principii, fiecare fundamentat în literatura de specialitate (vezi [Stadiul cunoașterii](03-stadiul-cunoasterii.md)):

- **Un singur evaluator.** Același cod calculează costul unei soluții în algoritmul genetic, în căutarea locală, în micro-solver, în harta de fezabilitate de la mutarea prin tragere și în verificarea dinaintea publicării. O plasare nu poate fi „fezabilă” într-un loc și „în conflict” în altul.
- **Algoritmul genetic este scheletul, nu tot algoritmul.** Niciun algoritm genetic pur nu a câștigat vreuna dintre competițiile internaționale de orare, iar forma lui competitivă pe aceste probleme este cea memetică, în care fiecare descendent trece printr-o căutare locală [Abdullah și Turabieh, 2012]; fără căutare locală, algoritmii genetici nu găsesc nici măcar soluții fezabile pe date reale [Alkan și Özcan, 2003]. Motorul este de aceea un **algoritm memetic** ([T-10](02-cerinte.md)).
- **Fezabilitatea înaintea calității.** Soluțiile se compară lexicografic: o singură unitate de violare hard contează mai mult decât orice cantitate de penalizare soft.
- **Evaluare incrementală.** Costul unei mutări se calculează din diferența față de starea curentă, atingând doar resursele afectate, nu reevaluând întregul orar.
- **Reproductibilitate prin construcție.** O rulare se poate repeta identic pornind de la aceleași date de intrare și aceeași sămânță a generatorului pseudoaleator (*seed*) ([N-08](02-cerinte.md)).

### 1.3 Straturile motorului

Motorul are patru straturi, prezentate în Figura 6.1 de la interior spre exterior: evaluatorul incremental, căutarea locală, scheletul genetic și modelul cu insule. Același strat de evaluare servește și cele două regimuri care nu pornesc algoritmul genetic: micro-solverul și preflight-ul.

```mermaid
flowchart TB
    subgraph L4["4 · Insule: 8 subpopulații logice, migrare sincronă"]
        subgraph L3["3 · Schelet genetic: turneu lexicografic, crossover pe blocuri, mutații alese adaptiv"]
            subgraph L2["2 · Căutare locală: LAHC pe fiecare descendent, lanțuri Kempe și de ejecție pe elită"]
                L1["1 · Evaluator incremental<br/>hărți de ocupare cu contoare pe săptămâni"]
            end
        end
    end
    SNAP[("Instantaneul problemei (snapshot)<br/>serii, domenii, ocupare externă")]
    MS["Micro-solver<br/>(hartă de fezabilitate, what-if, propuneri A/B/C)"]
    PF["Preflight<br/>(condiții necesare de fezabilitate)"]
    SNAP --> L1
    MS -->|"aceeași evaluare"| L1
    PF -->|"aceleași domenii"| SNAP
```

*Figura 6.1 — Straturile motorului și componentele care împart evaluatorul.*

Motorul nu este un proces separat, ci o pereche de biblioteci .NET. Tot ce are nevoie micro-solverul (modelul, evaluatorul, mutările, preflight-ul, generatoarele pseudoaleatoare, importul și exportul în formatele standard) stă în biblioteca `Genesis.Scheduling`, încărcată de API; tot ce ține de populație (algoritmul memetic, operatorii genetici, insulele, criteriile de oprire, raportarea progresului) stă în `Genesis.Engine`, încărcată doar de procesul de fundal (*worker*). Principiul „un singur evaluator” devine astfel o proprietate a grafului de dependențe, nu o convenție. Locul acestor biblioteci în arhitectura aplicației este descris în [Arhitectura](04-arhitectura.md).

### 1.4 Notații

Tabelul 6.1 fixează mărimile folosite în formulele și estimările capitolului.

*Tabelul 6.1 — Mărimile folosite în capitol și ordinul lor de mărime pentru o facultate medie.*

| Simbol | Semnificație | Ordin de mărime |
|--------|--------------|-----------------|
| $n$ | numărul de serii de întâlniri ale unei rulări (genele cromozomului) | 300–900 ([N-01](02-cerinte.md)) |
| $D$, $\tau$ | zilele planificabile; tick-urile unei zile | 5–7; 180 |
| $N_W$ | numărul de săptămâni didactice ale semestrului | 14 (cel mult 63) |
| $\delta_s$ | durata seriei $s$, în tick-uri | în jur de 20 (100 de minute) |
| $\nu_s$ | numărul de resurse atinse de seria $s$ (sală, profesori, grupe-frunză) | 3–8; până la 40 la cursurile pe an |
| $R_s$, $T_s(d)$, $M_s$ | domeniile de săli, de ore de start în ziua $d$ și de măști ale seriei $s$ | 5–40; 5–8; 1–2 |
| $\mu$, $\lambda$ | indivizi pe insulă; descendenți pe generație | 128; 16 |
| $I$, $\Phi$ | insule logice; fire de execuție ale unei rulări | 8; 1–8 |
| $k_{LS}$, $L$ | numărul de mutări ale căutării locale pe un descendent; lungimea istoricului LAHC | 200; 50 |

## 2. Modelul timpului și grila

Primul obstacol al unei universități cu mai multe facultăți nu este algoritmic, ci de măsurare: programele au grile orare diferite. La universitatea pilot, licența cu frecvență începe activitățile la 08:30, 10:00 și 11:30, cu ședințe de 80 de minute, masterul începe la 16:30, iar frecvența redusă are, sâmbăta și duminica, altă grilă; alte universități folosesc ora de 50 de minute. O formulare pe intervale fixe (*sloturi*) presupune o grilă comună tuturor activităților, iar două grile diferite nu se pot compara slot cu slot. Motorul separă de aceea două noțiuni: **grila** unui program spune unde *poate începe* o activitate, iar **tick-ul** spune ce timp *ocupă* ea.

**Tick-ul.** Ziua se împarte în tick-uri de $\Delta t = 5$ minute (valoare configurabilă), numărate de la începutul ferestrei instituționale (implicit 07:00) până la sfârșitul ei (implicit 22:00), deci $\tau = 180$ de tick-uri pe zi. Ora $h{:}mm$ corespunde tick-ului

$$
\mathrm{tick}(h{:}mm) = \frac{60\,h + mm - 420}{\Delta t}, \qquad 0 \le \mathrm{tick} < \tau .
$$

O ședință de 80 de minute care începe la 10:00 ocupă intervalul semideschis de tick-uri $[36, 52)$, oricare ar fi grila facultății care o planifică. Pasul de 5 minute este granularitatea comună a grilelor universitare (orele de start și duratele uzuale sunt multipli de 5 minute) și este exact unitatea de timp a formatului competiției internaționale de orare din 2019 (ITC-2019) [Müller et al., 2018], ceea ce face corespondența cu acest format directă (§3.6).

**Grila și fereastra.** Fiecare program de studii are o **grilă orară** (`time_grid`): mulțimea orelor de start permise și o fereastră zilnică în care activitățile programului pot avea loc. O serie poate începe doar la o oră din grila programului ei, dar ocuparea se calculează întotdeauna pe tick-uri. Astfel, două activități ale unor facultăți cu grile diferite se compară corect pe resursele comune, iar problema „grilelor incompatibile” dispare fără vreo regulă de conversie.

**Zilele.** Zilele planificabile sunt de luni până duminică; sâmbăta și duminica sunt disponibile doar programelor care le permit (la universitatea pilot, frecvenței reduse).

**Săptămânile.** Săptămânile didactice ale semestrului se numerotează $1, \dots, N_W$, cu $N_W \le 63$; vacanțele nu se numără. Paritatea unei săptămâni se calculează pe numărul ei **din semestru**, nu din modul, pentru ca programele standard și cele modulare care împart săli și profesori să aibă aceeași noțiune de „săptămână pară”. Două măști fixate la nivel de calendar completează modelul: $H_d$, săptămânile în care ziua $d$ cade într-o zi liberă, și **orizontul** $\Theta$, săptămânile asupra cărora poate acționa rularea (toate, la generare; cele de la săptămâna de aplicare încolo, la replanificare, §15).

Modelul are deci trei axe discrete — zi, tick, săptămână —, iar ocuparea unei activități este o submulțime a produsului lor. Decizia esențială, tratată în secțiunea următoare, este că a treia axă nu se enumeră: ea se comprimă într-un cuvânt de memorie.

## 3. Masca de săptămâni

### 3.1 Definiție și operații

Orice serie de întâlniri ocupă **aceeași zi și aceeași oră** într-o **mulțime de săptămâni**. Mulțimea se reprezintă ca mască de biți pe 64 de biți (`ulong` în .NET, `bigint` în PostgreSQL): bitul $k-1$ este 1 dacă și numai dacă activitatea are loc în săptămâna $k$. Formal, unei mulțimi de săptămâni $A$ i se asociază masca

$$
\chi(A) = \sum_{k \in A} 2^{\,k-1}.
$$

Codificarea este o bijecție între mulțimile de săptămâni și măștile cu biții superiori nuli, iar operațiile pe mulțimi devin operații pe cuvinte: intersecția este conjuncția pe biți ($\wedge$), reuniunea este disjuncția ($\vee$), diferența este $m_a \wedge \neg m_b$, iar numărul de săptămâni este numărul de biți nenuli, $\mathrm{popcount}(m)$. Fiecare dintre aceste operații costă o singură instrucțiune a procesorului, oricare ar fi tiparul de recurență. Limita de 63 de săptămâni (nu 64) vine din stocarea ca `bigint` cu semn: cu bitul cel mai semnificativ nul, măștile rămân nenegative, iar ordonarea și indexarea lor în SQL rămân naturale. Decizia este consemnată în [Arhitectura](04-arhitectura.md) ca decizie de arhitectură: recurența se exprimă **doar** prin măști de săptămâni.

Măștile uzuale ale unui semestru de 14 săptămâni au nume (Tabelul 6.2).

*Tabelul 6.2 — Măștile uzuale.*

| Nume | Săptămâni | Mască | Insignă afișată |
|------|-----------|-------|-----------------|
| `FULL` | 1–14 | `0x3FFF` | `S` (săptămânal) |
| `M1` | 1–7 (primul modul) | `0x007F` | `M1` |
| `M2` | 8–14 (al doilea modul) | `0x3F80` | `M2` |
| impare | 1, 3, 5, …, 13 | `0x1555` | `I` |
| pare | 2, 4, 6, …, 14 | `0x2AAA` | `P` |
| o singură săptămână $k$ | $\{k\}$ | $2^{k-1}$ | reprogramare punctuală |

În interfață, masca se afișează inteligibil, ca bandă de pătrățele (de exemplu `■□■□■□■□■□■□■□` pentru săptămânile impare) sau ca insignă scurtă (`S`, `I`, `P`, `M1`, `M2-I`); altfel, utilizatorii n-ar înțelege de ce două activități „suprapuse” pe grilă nu sunt în conflict (vezi [Interfața](09-interfata.md)).

**Tipul din cod.** Masca este un tip valoare (`WeekMask`) cu constructor care validează: bitul 63 trebuie să fie zero, altfel construirea aruncă o eroare, iar tipul nu se poate reconstrui biți cu biți printr-o expresie `with`. Oferă fabricile `FromWeek`, `FromWeeks`, `Range`, `Odd(n)` și `Even(n)`, operațiile pe biți (`And`, `Or`, `Not` în cele 63 de poziții), intersecția cu o perioadă (`Within`), diferența (`Except`) și forma de text canonică (`ToHex`, de exemplu `0x3FFF`).

**Regulile de afișare.** Codul semantic al insignei se derivă din mască, din masca perioadei și din numărul întâlnirii în săptămână; regulile, în ordinea aplicării, sunt: (1) o singură săptămână este *punctuală*, chiar și când coincide cu perioada; (2) o mască vidă sau care iese din perioadă este *personalizată*, fără eroare; (3) masca egală cu perioada este *săptămânală*; (4) perioada intersectată cu săptămânile impare, respectiv pare, este *la două săptămâni* (impar, respectiv par); (5) orice altceva este *personalizat*. Doar insignele săptămânale și cele la două săptămâni poartă perioada (absentă pentru `FULL`) și semnul dublării. Banda de săptămâni pune separatorul de module după săptămâna 7 doar pentru `M1` și `M2` și doar când semestrul are mai mult de 7 săptămâni (există o celulă după separator). Implementările .NET și TypeScript sunt verificate pe același fișier de vectori (`contracts/week-masks/display-vectors.json`, 220 de cazuri), iar TypeScript lucrează pe `bigint`, pentru că numerele JavaScript pierd precizia peste $2^{53}$.

### 3.2 Masca efectivă, suprapunerea și severitatea

O **plasare** a seriei $s$ este tuplul $x_s = (d_s, t_s, r_s, m_s)$: ziua, tick-ul de start, sala și masca. Intervalul ocupat este $I_s = [t_s, t_s + \delta_s)$. Înainte de orice verificare, masca aleasă se corectează cu zilele libere și cu orizontul; rezultatul este **masca efectivă**

$$
\tilde m_s = m_s \wedge \neg H_{d_s} \wedge \Theta .
$$

Ședințele care cad într-o zi liberă nu se pierd în tăcere: numărul lor se raportează separat, iar la publicare ele devin ocurențe de tip `holiday`, pentru care micro-solverul propune automat recuperări (§14).

Fie $\mathrm{res}(s)$ resursele atinse de seria $s$: sala (omisă când sala este virtuală, la activitățile online), profesorii și grupele-frunză ale audienței. Două plasări care au o resursă comună **se suprapun** dacă și numai dacă

$$
d_a = d_b \;\text{ și }\; I_a \cap I_b \ne \varnothing \;\text{ și }\; \tilde m_a \wedge \tilde m_b \ne 0 .
$$

Condiția rezultă direct din faptul că ocuparea unei plasări este produsul cartezian {zi} × interval × săptămâni, iar un produs cartezian este nevid exact când fiecare factor este nevid. Numărul de unități tick·săptămână în care cele două serii se suprapun este produsul cardinalelor:

$$
[d_a = d_b] \cdot \ell(I_a, I_b) \cdot \mathrm{popcount}(\tilde m_a \wedge \tilde m_b), \qquad \ell(I_a, I_b) = \max\bigl(0,\ \min(t_a + \delta_a, t_b + \delta_b) - \max(t_a, t_b)\bigr),
$$

unde $[\cdot]$ valorează 1 când condiția e adevărată și 0 altfel. Factorul $\mathrm{popcount}(\tilde m_a \wedge \tilde m_b)$ este **severitatea** conflictului: numărul de săptămâni în care el chiar se întâmplă.

Consecințele sunt imediate și nu cer nicio regulă specială:

- o activitate în săptămânile impare și una în săptămânile pare pot folosi aceeași sală, același profesor și aceeași grupă la aceeași oră, fiindcă $\texttt{0x1555} \wedge \texttt{0x2AAA} = 0$;
- un program modular (`M1`, săptămânile 1–7) și unul standard (`FULL`) se ciocnesc doar în săptămânile 1–7;
- o reprogramare punctuală este tot o plasare, cu o mască de un singur bit;
- testul de suprapunere costă un număr constant de operații, oricare ar fi tiparul de recurență, iar gradul conflictului se obține cu încă o instrucțiune.

### 3.3 Regula de derivare a seriilor

Secretariatele nu gândesc în măști, ci în ședințe din planul de învățământ. Regula de derivare traduce planul în serii, determinist, astfel încât masca să nu fie introdusă de mână în cazurile obișnuite. Pentru o componentă $c$ a unei oferte (curs, seminar, laborator sau proiect), cu $N$ ședințe în plan și o perioadă de predare de $W$ săptămâni (14 pentru `FULL`, 7 pentru `M1` și `M2`), rata de ședințe pe săptămână se descompune ca

$$
r = \frac{N}{W}, \qquad N = k\,W + h, \qquad k = \lfloor N / W \rfloor, \qquad 0 \le h < W,
$$

unde $k$ este numărul de serii săptămânale, iar $h$ numărul de ședințe rămase. Regula are trei cazuri:

- **(A) $h = 0$:** se generează $k$ serii săptămânale, fiecare cu masca întregii perioade de predare;
- **(B) $h \in \{\lfloor W/2 \rfloor, \lceil W/2 \rceil\}$:** se generează $k$ serii săptămânale și o serie la două săptămâni, al cărei domeniu de măști conține paritățile perioadei care au exact $h$ săptămâni;
- **(C) altfel:** componenta trece pe recurență personalizată (`recurrence_policy = custom`); preflight-ul propune o mască cu cele $h$ ședințe distribuite uniform în perioadă, iar secretariatul o confirmă sau o modifică.

Regula se aplică politicii *derivate*. Politicile explicite se comportă astfel: `weekly` dă o singură serie săptămânală pe masca perioadei; `biweekly` dă o singură serie la două săptămâni, cu paritatea fixată de secretariat sau, altfel, cu ambele opțiuni când paritățile perioadei au același număr de săptămâni și cu paritatea care are mai multe săptămâni în perioadă în caz contrar, adică paritatea primei săptămâni pe o perioadă contiguă (`M1` → săptămânile impare, `0x55`; `M2` → cele pare, `0x2A80`), pentru ca pe o perioadă necontiguă seria să nu piardă majoritatea săptămânilor; `custom` dă o serie cu masca explicită, care trebuie să fie nevidă și inclusă în perioadă. O paritate fixată care ar da alt număr de ședințe decât $h$ este o eroare de validare, nu o serie care pierde ședințe. Perioada de predare poate fi orice mulțime de săptămâni (secretariatul le alege prin clic), nu doar un interval: pe o perioadă necontiguă cazul B se aplică doar dacă domeniul de măști rămâne nevid, altfel componenta trece în cazul C. Pe o perioadă necontiguă, „la două săptămâni” înseamnă paritatea **absolută** a numărului săptămânii din semestru, nu alternanța în lista ordonată a săptămânilor perioadei: pentru perioada formată din săptămânile 1, 2, 4 și 5 (`0x1B`), opțiunea impară este {1, 5} (`0x11`), iar cea pară {2, 4} (`0x0A`); săptămânile 1 și 5 sunt la patru săptămâni distanță, iar seria se afișează tot ca „la două săptămâni, impar”, nu ca recurență personalizată. Alegerea păstrează paritatea comună tuturor programelor care împart săli și profesori; secretariatul care vrea altă distribuție alege recurența personalizată.

Masca uniformă a cazului C se calculează pe lista ordonată a săptămânilor perioadei, cu aritmetică întreagă: a $i$-a săptămână din cele $h$ are indicele $\lfloor (2i(W-1) + (h-1)) / (2(h-1)) \rfloor$ în listă (prima, pentru $h = 1$). Pentru $(h, W) = (10, 14)$ rezultă săptămânile 1, 2, 4, 5, 7, 8, 10, 11, 13, 14 (`0x36DB`), iar pentru $(2, 7)$ rezultă săptămânile 1 și 7 (`0x41`).

Pentru o perioadă de lungime pară ($W = 14$), cazul B este exact $r = k + \tfrac12$, iar ambele parități au $W/2$ săptămâni: paritatea devine **variabilă de decizie** a motorului, cu excepția cazului în care secretariatul o fixează („curs în săptămânile impare”). Pentru o perioadă de lungime impară (modulele de 7 săptămâni), cele două parități au 4 și 3 săptămâni, deci exact o paritate are $h$ săptămâni: paritatea **nu mai este** variabilă de decizie, ci o fixează numărul de ședințe din plan. În ambele situații, seriile derivate au împreună exact $N$ ședințe (înainte de zilele libere). Recurența personalizată rămâne și opțiunea secretariatului pentru tipare cerute explicit („doar primele 10 săptămâni”, „bloc de 4 ore la două săptămâni”).

Figura 6.2 prezintă regula ca diagramă de decizie, cu exemplele din cerințe.

```mermaid
flowchart TD
    IN["Componenta: N ședințe în plan,<br/>perioadă de W săptămâni"] --> P0{"Recurență personalizată?"}
    P0 -- da --> MC["O serie cu masca explicită"]
    P0 -- nu --> R["N = k · W + h, cu 0 ≤ h < W"]
    R --> F0{"h = 0?"}
    F0 -- da --> CA["(A) k serii săptămânale"]
    F0 -- nu --> FH{"h egal cu jumătatea lui W,<br/>rotunjită în jos sau în sus?"}
    FH -- da --> CB["(B) k serii săptămânale + 1 serie la două săptămâni<br/>paritatea: variabilă de decizie dacă W e par,<br/>fixată de h dacă W e impar"]
    FH -- nu --> CC["(C) k serii săptămânale + 1 serie cu mască uniformă,<br/>propusă de preflight, confirmată de secretariat"]
    CA -.-> E1["R-11 pe M1: curs 7/7 → 1 serie, seminar 14/7 → 2 serii"]
    CB -.-> E2["R-11 pe FULL: curs 7/14 → 1 serie,<br/>în săptămânile impare sau pare"]
    CB -.-> E3["4 ședințe pe M1 → săptămânile 1, 3, 5, 7"]
    CC -.-> E4["2 ședințe pe M1 → săptămânile 1 și 7"]
```

*Figura 6.2 — Regula de derivare a seriilor, cu exemple. Nodurile legate prin linii punctate sunt instanțe ale cazului respectiv.*

Pseudocodul regulii este următorul:

```text
funcție DerivăSerii(c)
intrare: componenta c: N ședințe, perioada Π de W săptămâni, politica de recurență,
         paritatea fixată (opțional), masca explicită (opțional)
ieșire: lista seriilor, fiecare cu domeniul ei de măști
  dacă c.politică = custom atunci returnează [ Serie(măști ← {c.mascăExplicită}) ]
  k ← ⌊N / W⌋ ; h ← N − k · W
  L ← k serii săptămânale, fiecare cu masca χ(Π)                    // cazul A, partea comună
  dacă h = 0 atunci returnează L
  dacă h = ⌊W/2⌋ sau h = ⌈W/2⌉ atunci                              // cazul B
      dacă paritatea e fixată atunci M ← { χ(Π) ∧ paritateaFixată }
      altfel M ← { m ∈ {χ(Π) ∧ impare, χ(Π) ∧ pare} : popcount(m) = h }
      L.adaugă( Serie(măști ← M) )                                   // |M| = 2 doar pentru W par
  altfel                                                            // cazul C
      m ← masca a h săptămâni distribuite uniform în Π
      L.adaugă( Serie(măști ← {m}, ambiguă ← adevărat) )            // blochează rularea până la confirmare
  returnează L
```

O serie marcată „ambiguă” blochează pornirea generării până când secretariatul confirmă masca propusă (§13).

### 3.4 Săptămâni pare și impare, module de 7 săptămâni

Cerințele [R-10 și R-11](02-cerinte.md) descriu două situații reale de la programele de master și de la programele în limba engleză, organizate pe module de 7 săptămâni. Tabelul 6.3 arată cum le rezolvă regula de derivare, fără niciun caz special.

*Tabelul 6.3 — Exemplele din cerințe, derivate cu regula din §3.3 (ședințe de 80 de minute).*

| Componentă | Plan | Program standard, `FULL` ($W = 14$) | Program modular, `M1` ($W = 7$) |
|------------|------|--------------------------------------|----------------------------------|
| Curs (R-11) | 7 ședințe | $r = \tfrac12$ → 1 serie la două săptămâni, mască `0x1555` sau `0x2AAA` | $r = 1$ → 1 serie săptămânală, mască `0x007F` |
| Seminar (R-11) | 14 ședințe | $r = 1$ → 1 serie săptămânală, mască `0x3FFF` | $r = 2$ → 2 serii săptămânale, mască `0x007F` |
| Curs și 3 formații de seminar (R-10) | câte 14 ședințe | câte 1 serie săptămânală: 1 + 3 serii | câte 2 serii săptămânale: 2 + 3 × 2 = 8 serii |

Pe modul, rezultatul este exact cel cerut: pentru R-11, un curs și două seminarii pe săptămână; pentru R-10, „un curs și trei seminarii pe săptămână” devin „două cursuri și șase seminarii”. Seriile multiple ale aceleiași componente sunt împinse în zile diferite de constrângerea soft S4 (§6.4), nu de o regulă nouă. Ambele scenarii sunt teste de acceptanță ale motorului.

Pe modulele de 7 săptămâni, paritățile nu sunt echilibrate. În `M1` (săptămânile 1–7) sunt 4 săptămâni impare (1, 3, 5, 7) și 3 pare; în `M2` (săptămânile 8–14), cu paritatea calculată pe numărul săptămânii din semestru, sunt 4 săptămâni pare (8, 10, 12, 14) și 3 impare (9, 11, 13). O serie la două săptămâni cu 4 ședințe cade deci pe săptămânile impare în `M1` și pe cele pare în `M2`, iar una cu 3 ședințe pe paritatea opusă. Sistemul presupune, ca ipoteză de lucru, că paritatea se calculează pe numărul săptămânii din semestru (săptămâna 8 este pară) și că, atunci când planul nu impune paritatea, se alege paritatea primei săptămâni a modulului; ipotezele se confirmă cu secretariatele universității pilot. Regula acoperă și cazurile „4 din 7” (o serie la două săptămâni pe 1, 3, 5, 7) și „11 din 7” (o serie săptămânală plus una pe săptămânile impare); recurența personalizată rămâne pentru celelalte resturi, de exemplu 2 sau 5 ședințe în 7 săptămâni.

### 3.5 Cazuri particulare

**Semigrupele alternante.** Două semigrupe care fac laborator în același interval, cu același profesor și în aceeași sală, în săptămâni alternative, se declară cu regula `alternate_with`. Motorul le tratează ca o singură **serie compusă**, cu o singură genă: aceeași zi, același start, aceeași sală, același profesor, iar măștile formațiilor sunt complementare,

$$
m_A \in \{\chi(\Pi) \wedge \text{impare},\ \chi(\Pi) \wedge \text{pare}\}, \qquad m_B = \chi(\Pi) \wedge \neg m_A .
$$

Sala și profesorul primesc masca $m_A \vee m_B$, grupele formației A masca $m_A$, iar ale formației B masca $m_B$. Cum $m_A \wedge m_B = 0$, seria compusă nu intră niciodată în conflict cu ea însăși: complementaritatea este garantată prin construcție, nu prin penalizare.

**Reprogramările punctuale.** O ședință mutată dintr-o singură săptămână (de exemplu din cauza unei conferințe) este o plasare cu o mască de un bit. Micro-solverul caută întâi un loc în aceeași săptămână, apoi, ca recuperare, în săptămâna următoare, dar niciodată după sfârșitul perioadei de predare a disciplinei (§14).

**Zilele libere.** Ședințele care cad într-o zi liberă ies din masca efectivă (§3.2) și devin, la publicare, ocurențe `holiday` cu propuneri automate de recuperare.

**Recurența personalizată.** Pentru orice alt tipar, secretariatul dă masca explicit, într-un editor de măști; motorul o tratează exact ca pe o mască derivată.

### 3.6 Corespondența cu formatul ITC-2019

Formatul competiției ITC-2019 este singura formulare standard publică (*benchmark*) cu recurență pe săptămâni: un timp admis al unei clase este un tuplu (zile, start, durată, săptămâni), în care zilele și săptămânile sunt șiruri de biți, iar startul și durata se exprimă în sloturi de 5 minute [Müller et al., 2018]. Corespondența cu modelul GENESIS este directă: masca efectivă corespunde exact șirului `weeks`, ziua unui singur bit din șirul `days`, tick-ul de start atributului `start` (cu o translație fixă, fiindcă fereastra începe la 07:00), iar durata atributului `length`. Transformarea este injectivă și păstrează predicatul de suprapunere, deci exportul unei probleme în format ITC-2019 este exact ([T-11](02-cerinte.md)).

În sens invers, corespondența pierde informație, fiindcă formatul ITC-2019 este mai general: domeniul unei clase este o listă de timpi corelați, nu un produs cartezian; o clasă poate avea tipare cu mai multe zile; repartizarea studenților pe formații este acolo o variabilă de decizie, pe când în GENESIS formațiile sunt fixate înainte de planificare. Importul păstrează exact clasele cu un singur tipar de zile, îngheață repartizarea studenților în grupe și raportează, pentru fiecare instanță, clasele și constrângerile pierdute. Corespondența servește experimentelor pe instanțe publice (vezi [Testare și evaluare](13-testare-si-evaluare.md)).

## 4. Reprezentarea soluției: cromozomul

### 4.1 Gena

Cromozomul folosește codificarea directă, cu o **genă pentru fiecare serie de întâlniri** ([R-12](02-cerinte.md)). Codificarea directă este cea mai naturală, dar rezultatele bune ale algoritmilor genetici pe orare au venit dintr-o variantă a ei în care spațiul valorilor fiecărei gene este restrâns *prin construcție* la valori care respectă constrângerile unare [Yang și Jat, 2011]. Motorul urmează această linie.

Gena poartă doar **decizia**; atributele fixe ale seriei (durata, profesorii, grupele, domeniile) stau într-un model compilat, imutabil și partajat. Gena este o structură de 8 octeți (Tabelul 6.4).

*Tabelul 6.4 — Structura genei.*

| Deplasament | Câmp | Tip | Semnificație |
|------------:|------|-----|--------------|
| 0 | `Day` | octet | indexul zilei |
| 1 | `MaskChoice` | octet | indexul măștii în domeniul seriei (0 sau 1; la seria compusă, paritatea formației A) |
| 2 | `StartTick` | 16 biți | tick-ul de start |
| 4 | `RoomIndex` | 16 biți | indexul local al sălii |
| 6 | `Flags` | 16 biți | bitul 0 `Locked` (plasare blocată), bitul 1 `Unplaced` (scoasă temporar) |

Un cromozom de 900 de gene ocupă 7,2 KB, încape în memoria *cache* de nivel 1 a unui nucleu, iar clonarea unui individ este o simplă copiere de memorie, fără alocări. Indicatorul `Locked` reflectă plasările blocate de secretariat și seriile cuplate deja acceptate, pe care operatorii nu le ating; `Unplaced` marchează genele scoase temporar în timpul reinserției constructive și al lanțurilor de ejecție.

### 4.2 Domeniile precalculate

Înainte de rulare, pentru fiecare serie se calculează **domeniul**: mulțimea plasărilor pe care operatorii au voie să le propună,

$$
\mathcal{D}_s = \{(d, t, r, j) : d \in D_s,\ t \in T_s(d),\ r \in R_s,\ 0 \le j < \lvert M_s \rvert\}, \qquad \lvert \mathcal{D}_s \rvert = \lvert R_s \rvert \cdot \lvert M_s \rvert \cdot \sum_{d \in D_s} \lvert T_s(d) \rvert .
$$

- **Sălile eligibile** $R_s$ sunt cele cu tip admis de componentă (un curs poate cere „amfiteatru sau sală de curs”), cu toate dotările cerute, cu capacitate cel puțin egală cu audiența seriei (sau virtuale) și cu o politică de rezervare care permite facultatea. Dotările cerute și dotările sălii sunt și ele măști de biți, deci incluziunea „dotările cerute ⊆ dotările sălii” este o singură operație.
- **Orele de start eligibile** $T_s(d)$ sunt orele din grila programului pentru care intervalul seriei încape în fereastra programului și în ferestrele regulilor hard ale secretariatului (`time_window`, `not_before`, `fixed_day`, `blocked_window`) și care nu sunt blocate de indisponibilitățile recurente hard ale profesorilor.
- **Măștile eligibile** $M_s$ vin din regula de derivare (§3.3) și din perioada de predare.

O oră de start este eliminată din cauza unei indisponibilități recurente a profesorului doar dacă **pentru fiecare** mască posibilă a seriei există o suprapunere cu indisponibilitatea. Condiția contează la seriile la două săptămâni: un profesor indisponibil doar în săptămânile pare nu trebuie să elimine plasarea în săptămânile impare. Domeniul este astfel *sigur*: nu exclude nicio plasare fezabilă; plasările care se lovesc de o indisponibilitate doar pentru una dintre măști rămân în domeniu și sunt penalizate de evaluator.

Domeniile se calculează în API, la construirea instantaneului problemei, unde sunt disponibile catalogul de dotări, politicile de rezervare și regulile; aceleași domenii le folosește preflight-ul, deci o singură implementare decide eligibilitatea. Ele se stochează compact, ca tablouri concatenate cu deplasamente, astfel încât domeniul unei serii este o vedere fără alocare peste un tablou comun.

### 4.3 Reducerea spațiului de căutare

Operatorii aleg valori **doar din domenii**, deci capacitatea, tipul sălii, dotările, fereastra, grila și perioada de predare nu mai pot fi încălcate prin construcție (*constraint-by-construction*). Pentru o serie tipică — 6 zile, 8 ore de start pe zi, 15 săli eligibile, 2 măști — și o universitate cu 300 de săli, raportul dintre spațiul nerestrâns și cel restrâns este de ordinul

$$
\frac{6 \cdot 180 \cdot 300 \cdot 2^{14}}{6 \cdot 8 \cdot 15 \cdot 2} \approx 3{,}7 \cdot 10^{6}
$$

**pe genă**, adică aproximativ 6,6 ordine de mărime pentru fiecare serie. Mai important decât mărimea este forma: jumătate dintre constrângerile hard dispar din căutare. Constrângerile unare (care privesc o singură serie) se pot elimina prin domenii; cele relaționale (între serii) rămân în evaluator. Verificările unare rămân totuși și în evaluator, pentru plasările manuale din editor și pentru excepțiile aprobate prin forță majoră.

## 5. Ocuparea externă și corelarea între facultăți

### 5.1 Instantaneul problemei

O rulare durează minute, timp în care baza de date se schimbă. De aceea, la pornirea unei rulări, API-ul construiește un **instantaneu imutabil al problemei** (*snapshot*, `ProblemSnapshot`), pe care procesul de fundal lucrează exclusiv. Instantaneul conține seriile facultății cu domeniile precalculate, ocuparea externă, forțele majore aprobate, regulile compilate, ponderile constrângerilor soft și configurația algoritmului:

```text
ProblemSnapshot
├─ SchemaVersion, RunId, Seed, FacultyId, SemesterId
├─ Time: TickMinutes, DayWindow, Days[], TeachingWeeks (N), HolidayMasks per zi
├─ Rooms[]: Capacity, Type, FeatureBits, BuildingIndex
├─ Teachers[]: HardUnavailable[zi][tick] → mască, Preferences,
│              ExternalSessions (zi, interval, mască, clădire)
├─ LeafGroups[]: Size, ParentChain
├─ Series[]: DurationTicks, TeacherIdx[], LeafGroupBits, EligibleRooms[],
│            EligibleStarts[zi][], MaskOptions[], Locked?, CurrentPlacement?, SoftPrefs
├─ External: ocuparea altora pe săli / profesori / grupe (resursă, zi, interval, mască, hard|soft)
├─ Overrides[]: seriile, grupele-frunză și săptămânile acoperite de fiecare forță majoră
├─ Rules[]: regulile compilate (tip, ținte, parametri, pondere)
├─ Weights: ponderile constrângerilor soft
└─ GaConfig: configurația algoritmului (vezi 07-parametri-si-reglaje.md)
```

Instantaneul conține doar indecși locali și numere, fără nume de persoane; corespondența cu identificatorii din baza de date rămâne în API. El se salvează comprimat, împreună cu seed-ul, ceea ce face rulările reproductibile și depanabile (§11). Rezultatul unei rulări este întotdeauna o **versiune draft nouă** a orarului; conflictele apărute între construirea instantaneului și publicare sunt prinse la publicare (vezi [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).

### 5.2 Categoriile ocupării externe

Fiecare rulare vede restul universității ca **ocupare externă**: pentru fiecare resursă, zi, tick și categorie, masca săptămânilor ocupate în afara rulării. Stratul extern nu se modifică în timpul rulării, deci o singură mască pe celulă este suficientă. Tabelul 6.5 enumeră categoriile.

*Tabelul 6.5 — Categoriile ocupării externe.*

| Categorie | Sursa | Resurse ocupate | Tratare |
|-----------|-------|-----------------|---------|
| `published` | orarele publicate ale celorlalte facultăți (angajamente confirmate) | săli, profesori, grupe-frunză | hard |
| `held` | rezervările provizorii: plasările trimise ale seriilor cuplate (în așteptarea confirmării sau ancorate, chiar cu acordul încă propus), rezervările provizorii ale secretariatului general, locul propunerilor pentru care s-a cerut forță majoră | săli, profesori, grupe | hard |
| `booking` | rezervările secretariatului general (evenimente, examene, mentenanță) | săli | hard |
| `coupled` | seriile cuplate deținute de alte facultăți care includ grupe ale facultății curente | grupe-frunză, profesori | hard (fixe) |
| `unavailable` | indisponibilitățile profesorilor, recurente și punctuale, în perioada de predare | profesori | hard |
| `draft` | versiunile draft curente ale celorlalte facultăți | săli, profesori | soft (S12), opțional |

Angajamentele proprii ale facultății nu sunt ocupare externă: la o republicare, API-ul le exclude la construirea instantaneului.

### 5.3 Restricția „dinamică” a profesorului comun

Mecanismul rezolvă cerința [R-08](02-cerinte.md) fără ca vreun secretariat să introducă restricții: un profesor care predă la trei facultăți nu are nimic în profil, dar la a doua și la a treia facultate intervalele în care predă deja apar automat ca ocupare externă hard. La fel pentru sălile partajate și pentru grupele din cuplaje. Formal, dacă un orar al unei facultăți are gradul hard nul cu stratul extern activ, nicio plasare a lui nu se intersectează cu ocuparea publicată a celorlalte facultăți; publicarea succesivă a orarelor, fiecare verificat față de ocuparea deja publicată, păstrează astfel absența conflictelor pe întreaga universitate.

Drafturile celorlalte facultăți intră doar **soft**, pentru că facultățile planifică *concurent*: două facultăți care generează simultan nu și-au văzut reciproc rezultatele, iar un draft nu este un angajament. Penalizarea S12 reduce probabilitatea coliziunilor, fiecare facultate evitând, pe cât posibil, resursele pe care cealaltă le folosește deja în draft, dar nu le exclude. Garanția finală o dau publicarea serializată și constrângerea de excludere din registrul de angajamente, descrise în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md) și în [Modelul de date](05-modelul-de-date.md). Figura 6.3 rezumă fluxul.

```mermaid
sequenceDiagram
    participant SF as Secretariatul facultății
    participant API as API
    participant DB as Baza de date
    participant W as Worker
    SF->>API: Generează orarul
    API->>DB: citește seriile facultății, regulile, profilul ales
    API->>DB: citește angajamentele publicate și provizorii ale altora
    API->>DB: citește rezervările SG și indisponibilitățile profesorilor
    API->>API: construiește instantaneul (domenii, ocupare externă, seed)
    API->>DB: salvează instantaneul comprimat și rularea în coadă
    DB-->>W: jobul de generare
    W->>W: rulează algoritmul memetic doar pe instantaneu
    W->>DB: scrie o versiune draft nouă și statisticile
    W-->>SF: notificare de final
```

*Figura 6.3 — Construirea instantaneului cu ocuparea externă și execuția rulării.*

Modelul reproduce descompunerea folosită în practică în sistemele de orar universitar ale altor instituții, unde problemele departamentale se rezolvă separat, iar soluțiile deja angajate ale celorlalte departamente sunt tratate drept constrângeri fixe [Rudová et al., 2011]. Diferențele GENESIS sunt invariantul garantat în baza de date, ocuparea soft a drafturilor, grupele partajate prin cuplaje și fluxul de forță majoră: reconcilierea se mută de la generare la publicare.

## 6. Constrângerile

### 6.1 Gradul violării, nu un indicator

Fiecare constrângere raportează un **grad** al violării, nu un indicator 0/1: câte unități tick·săptămână se suprapun, câte locuri lipsesc, câte dotări lipsesc. Penalizarea pe grad păstrează un gradient în regiunea infezabilă, unde căutarea își petrece prima parte a rulării, și evită platourile produse de penalizările de tip indicator [Coello Coello, 2002].

Toate constrângerile hard relaționale sunt de resurse și se exprimă prin două mărimi elementare. Fie $n_{\rho,d,t}(w)$ numărul de serii ale rulării care ocupă resursa $\rho$ în ziua $d$, la tick-ul $t$, în săptămâna $w$. **Excesul intern** al resursei este

$$
\eta(\rho) = \sum_{d} \sum_{t} \sum_{w} \max\bigl(0,\ n_{\rho,d,t}(w) - 1\bigr),
$$

adică numărul minim de unități tick·săptămână care trebuie eliberate pentru ca resursa să nu mai fie dublă. **Suprapunerea externă** a resursei $\rho$ cu o categorie $c$ a ocupării externe este suma, peste seriile care ating $\rho$ și peste tick-urile lor, a numărului de săptămâni comune între masca efectivă a seriei și masca externă $X^c_{\rho,d,t}$:

$$
\xi(\rho, c) = \sum_{s :\ \rho \in \mathrm{res}(s)} \ \sum_{t \in I_s} \mathrm{popcount}\bigl(\tilde m_s \wedge X^{c}_{\rho, d_s, t}\bigr).
$$

### 6.2 Catalogul constrângerilor hard

Tabelul 6.6 enumeră cele zece constrângeri hard. „Clasică” înseamnă o constrângere standard în literatura orarelor universitare; „specifică” înseamnă o constrângere cerută de cadrul cu mai multe facultăți și de recurența pe măști.

*Tabelul 6.6 — Constrângerile hard.*

| Cod | Constrângere | Tip | Gradul violării | Unde e tratată |
|-----|--------------|-----|-----------------|----------------|
| H1 | sală dublă | clasică | excesul intern al sălilor + suprapunerea cu ocuparea `published` și `held` | evaluator |
| H2 | profesor dublu | clasică | excesul intern + suprapunerea cu `published`, `held`, `coupled` | evaluator, inclusiv celelalte facultăți |
| H3 | grupă dublă, verificată pe grupe-frunză | clasică | excesul intern + suprapunerea cu `held`, `coupled`, minus suprapunerile aprobate prin forță majoră | evaluator |
| H4 | capacitatea sălii | clasică | locurile lipsă × săptămânile neacoperite de o forță majoră de capacitate | domeniu, plus verificare |
| H5 | tipul sălii, dotările | clasică | dotările lipsă (și tipul nepotrivit) × săptămânile | domeniu, plus verificare |
| H6 | profesor indisponibil | clasică | suprapunerea cu ocuparea `unavailable` | domeniu (sigur), plus evaluator |
| H7 | plasare blocată modificată | clasică | câmpurile schimbate față de plasarea blocată × săptămânile | operatorii nu ating genele blocate, plus verificare |
| H8 | sală rezervată de secretariatul general sau indisponibilă | specifică | suprapunerea cu ocuparea `booking` | evaluator (strat extern) |
| H9 | fereastra programului, grila orară, perioada de predare | specifică | ieșirile din grilă, fereastră sau perioadă × săptămânile | domeniu, plus verificare |
| H10 | regulile hard ale secretariatelor (`scheduling_rule`) | specifică | gradul fiecărei reguli încălcate | domeniu când se poate, altfel evaluator |

Ierarhia studenților (an, serie, grupă, semigrupă) se aplatizează la **grupe-frunză**: două activități se suprapun pentru studenți dacă au în comun cel puțin o grupă-frunză. Testul folosește un set de biți al frunzelor, deci costă câteva operații pe cuvinte.

**Gradul hard total** este suma neponderată a gradelor:

$$
h(x) = \sum_{k=1}^{10} h_k(x) .
$$

Absența ponderilor explicite este deliberată, dar suma este ea însăși o ponderare implicită, fiindcă gradele au unități diferite: tick·săptămână la H1–H3, H6, H8, student·săptămână la H4, dotare·săptămână la H5. O suprapunere de 100 de minute valorează 20 de unități pe săptămână, o dotare lipsă una. Ponderarea nu schimbă mulțimea soluțiilor fezabile ($h = 0$ exact când fiecare grad este 0, pentru orice ponderi pozitive), dar ordonează soluțiile infezabile și deci orientează căutarea în regiunea infezabilă. Unitățile naturale se păstrează, fiindcă fiecare măsoară efortul de reparare al constrângerii ei, iar ponderi calibrate ar reintroduce problema calibrării penalizărilor, pe care comparatorul lexicografic tocmai o elimină [Deb, 2000; Eiben et al., 1999]. Sensibilitatea la această alegere se măsoară experimental cu un comutator care trece toate gradele în tick·săptămână (vezi [Parametri și reglaje](07-parametri-si-reglaje.md)).

Pentru afișare, se numără separat **instanțele** violate — perechile de serii în conflict, seriile cu sală nepotrivită, regulile încălcate —, mărime pe care secretariatul o citește ca „infezabil (3 conflicte)”.

### 6.3 Forța majoră în evaluare

O **forță majoră** este o excepție aprobată formal de la o constrângere hard, când nu există altă variantă ([R-07](02-cerinte.md)). Ea se poate acorda doar pentru suprapuneri de grupă și pentru capacitate; sălile (H1) și profesorii (H2) nu pot fi scutiți niciodată. În evaluator, suprapunerile de grupă dintre seriile unei forțe majore aprobate sunt **creditate** în H3, pentru grupele-frunză și săptămânile acoperite de ea, iar o forță majoră de capacitate scutește H4 în săptămânile ei.

Ca creditul să fie exact, pe o pereche (grupă-frunză, săptămână) poate exista cel mult o forță majoră aprobată activă; trei activități suprapuse se aprobă ca o singură forță majoră cu trei serii. Regula devine o validare la aprobare, în fluxul de forță majoră descris în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md). Cu ea, gradul H3 este nul dacă și numai dacă toate suprapunerile de grupă sunt aprobate.

### 6.4 Catalogul constrângerilor soft

Tabelul 6.7 enumeră cele paisprezece constrângeri soft, cu gradul fiecăreia.

*Tabelul 6.7 — Constrângerile soft.*

| Cod | Constrângere | Tip | Gradul |
|-----|--------------|-----|--------|
| S1 | preferințele profesorilor (interval preferat sau de evitat) | clasică | tick·săptămâni în intervalele de evitat, plus timpul în afara intervalelor preferate, pentru profesorii care le-au declarat |
| S2 | ferestre mari în program (grupe și profesori) | clasică | lungimea ferestrelor care depășesc pragul $L_{\mathrm{gap}}$ (implicit 2 ore), × săptămâni |
| S3 | pauza de masă | clasică | lipsa unei pauze de durată $\Lambda$ în fereastra de masă, când există activități înainte și după ea |
| S4 | aceeași disciplină de două ori în aceeași zi pentru aceeași grupă | clasică | aparițiile în plus, pe grupă, zi și săptămână |
| S5 | zi liberă preferată | clasică | săptămânile ocupate în ziua liberă preferată |
| S6 | prea multe ore consecutive | clasică | depășirea lungimii maxime $C_{\max}$ a unui bloc continuu |
| S7 | încărcare zilnică maximă (profesori, grupe) | clasică | depășirea încărcării maxime $L_{\max}$ |
| S8 | potrivirea capacității (fără amfiteatre de 300 de locuri pentru 25 de studenți) | clasică | locurile peste audiența tolerată ($\theta$ × audiența, implicit $\theta = 1{,}5$), × săptămâni |
| S9 | clădirea „acasă” a facultății și timpul de deplasare între clădiri | specifică | timpul de deplasare lipsă între activități consecutive din clădiri diferite, plus sălile din afara clădirilor facultății |
| S10 | ordinea curs → seminar în săptămână | clasică | perechile curs–seminar în ordine inversă, × săptămânile comune |
| S11 | stabilitatea față de versiunea de bază | clasică | distanța gradată față de plasarea publicată (§15) |
| S12 | resurse folosite de drafturile altor facultăți | specifică | suprapunerea cu ocuparea externă `draft` |
| S13 | distribuția echilibrată pe zile | clasică | excesul încărcării zilnice a grupei peste media ei săptămânală |
| S14 | regulile soft ale secretariatelor | specifică | gradul fiecărei reguli soft încălcate |

Pentru profesorii comuni, profilul zilnic folosit de S9 include și activitățile lor de la celelalte facultăți, deci timpul de deplasare se socotește și între facultăți. Matricea timpilor de deplasare între clădiri este o dată de configurare a universității; sistemul presupune că secretariatul general o furnizează.

**Costul soft total** este combinația ponderată

$$
s(x) = \sum_{k=1}^{14} w_k \, s_k(x), \qquad w_k \in \mathbb{N},
$$

cu ponderile din **profilul** ales de facultate (vezi [Parametri și reglaje](07-parametri-si-reglaje.md#9-ponderile-și-pragurile-constrângerilor-soft)). Ponderile și gradele sunt întregi, deci toate scorurile sunt întregi; aceasta elimină sumele în virgulă mobilă între fire, condiție a determinismului (§11). În modul de replanificare, S11 iese din suma soft și devine componenta separată a scorului (§7, §15). Opțional, ponderile soft pot fi ajustate adaptiv în timpul căutării, ca ghidaj (de exemplu prin creșterea ponderii constrângerilor încălcate de cel mai bun individ) [Eiben et al., 1999], dar scorul raportat folosește întotdeauna ponderile profilului.

### 6.5 Profilul zilnic pe atomi de săptămâni

Majoritatea constrângerilor soft (S2, S3, S6, S7, S9) privesc **profilul zilnic** al unei resurse: mulțimea tick-urilor ocupate de un profesor sau de o grupă într-o zi. Profilul depinde de săptămână, fiindcă două serii cu măști diferite dau profiluri diferite în săptămâni diferite. Evaluarea profilului pentru fiecare dintre cele 14 săptămâni ar înmulți costul cu 14.

Observația care evită înmulțirea este că săptămânile cu același profil formează clase puține. Măștile seriilor unei resurse într-o zi induc o partiție a săptămânilor, ale cărei elemente — **atomii** — sunt de obicei „toate săptămânile”, „impare”, „pare”, „primul modul”. Costul se calculează o dată pe atom și se înmulțește cu numărul de săptămâni al atomului; atomii se obțin prin rafinarea succesivă a partiției cu fiecare mască, iar invariantul rafinării garantează că suma pe atomi este egală cu suma pe săptămâni. În practică, o pereche (resursă, zi) are cel mult 6 serii și cel mult 4 atomi.

## 7. Funcția de cost: scorul lexicografic

### 7.1 Definiție

Scorul unei soluții este tuplul

$$
\sigma(x) = (h(x),\ s(x)) \quad \text{la generare}, \qquad \sigma(x) = (h(x),\ p(x),\ s(x)) \quad \text{la replanificare},
$$

unde $p(x)$ este perturbarea față de versiunea publicată (§15). Soluțiile se compară **lexicografic**: întâi după $h$, apoi după $p$, apoi după $s$,

$$
\sigma(x) \prec \sigma(y) \iff h(x) < h(y) \ \vee\ \bigl(h(x) = h(y) \wedge p(x) < p(y)\bigr) \ \vee\ \bigl(h(x) = h(y) \wedge p(x) = p(y) \wedge s(x) < s(y)\bigr),
$$

cu $p \equiv 0$ la generare, astfel încât același comparator servește ambele moduri. Relația este o ordine totală pe tupluri, iar o singură unitate hard domină orice cantitate soft: $h(x) < h(y)$ implică $\sigma(x) \prec \sigma(y)$, oricare ar fi $p$ și $s$. În implementare, scorul este o structură de trei întregi pe 64 de biți, iar o comparație costă trei comparații de întregi.

Selecția, înlocuirea, migrarea și regulile de acceptare ale căutării locale folosesc **doar** această relație; selecția prin ruletă, care cere un scalar, nu se folosește.

### 7.2 De ce nu un fitness scalar

Un fitness scalar multiplicativ de forma $100\,(1 - \hat h)(1 - \hat s)$, cu $\hat h$ și $\hat s$ normalizate, apare frecvent în implementările aplicate de algoritmi genetici pentru orare. El are trei defecte documentate:

- **Pierde dominanța hard/soft.** O soluție fezabilă cu $\hat s = 0{,}5$ valorează 50, iar una infezabilă cu $\hat h = 0{,}1$ și $\hat s = 0{,}44$ valorează $100 \cdot 0{,}9 \cdot 0{,}56 = 50{,}4$: soluția infezabilă câștigă turneul.
- **Produce platouri la saturație.** Când toți indivizii ajung la aceeași valoare normalizată, gradientul selecției dispare.
- **Cere calibrare.** Orice combinație ponderată de penalizări depinde de ponderi; penalizările statice sunt fragile, iar cele adaptive pot fi „trișate” de adaptarea însăși [Coello Coello, 2002; Eiben et al., 1999].

Regulile de fezabilitate ale lui Deb compară două soluții întâi după fezabilitate, apoi după gradul violării și abia apoi după obiectiv, fără niciun parametru [Deb, 2000]; comparatorul lexicografic le extinde, departajând după $p$ și $s$ și două soluții infezabile cu același grad. Cadrele mature de căutare locală pentru orare folosesc aceeași soluție: costurile hard și soft se compară separat, pe niveluri, iar un punct hard domină orice cantitate soft [Di Gaspero și Schaerf, 2003].

### 7.3 Indicatorul afișat

Secretariatele au totuși nevoie de un număr ușor de citit și de comparat între versiuni. Indicatorul afișat este

$$
\mathrm{scoreUI}(x) = 100 \cdot \max\Bigl(0,\ 1 - \frac{s(x)}{\beta \cdot n}\Bigr) \quad \text{dacă } h(x) = 0,
$$

iar o soluție infezabilă se afișează ca „infezabil (*k* conflicte)”, unde *k* este numărul de instanțe violate, nu gradul. Bugetul soft $\beta \cdot n$ face indicatorul independent de soluția inițială și comparabil între versiunile aceluiași orar; $\beta$ (implicit 100 de puncte pe serie) se calibrează pe datele pilot astfel încât un orar acceptat de secretariat fără ajustări să fie peste 90 %. Indicatorul **nu participă la selecție**; fiind o funcție monotonă a lui $s$ pe soluțiile fezabile, el nu poate contrazice ordinea lexicografică între două soluții fezabile.

## 8. Evaluatorul incremental

### 8.1 Localitatea costului

Cadrele mature de căutare locală pentru orare calculează costul unei mutări din diferența față de starea curentă, atingând doar constrângerile afectate (*delta evaluation*) [Di Gaspero și Schaerf, 2003; Lewis și Thompson, 2015]. Fundamentul este o proprietate de localitate: orice măsură care se scrie ca sumă peste celulele (resursă, zi, tick, săptămână) a unei funcții de numărul de ocupanți se modifică, la schimbarea plasării unei singure serii $s$, doar pe celulele vechii și noii plasări ale lui $s$ — cel mult $2\,\delta_s\,\nu_s$ celule. Costul unei evaluări coboară astfel de la ordinul $n \cdot \bar\delta \cdot \bar\nu$ (toate seriile) la ordinul $\delta_s \cdot \nu_s$ (o singură serie), **independent de numărul de serii**. Rămâne ca acest cost să fie atins fără alocări și ca rezultatul să fie *exact*, inclusiv pe soluțiile foarte infezabile.

### 8.2 Hărțile de ocupare cu contoare pe săptămâni

Harta de ocupare asociază fiecărei celule (resursă, zi, tick) ocuparea internă pe săptămâni. Varianta cea mai simplă — o singură mască pe celulă — nu este suficientă. Fie o celulă ocupată de seria A cu masca `FULL` (`0x3FFF`) și de seria B cu masca impară (`0x1555`); masca celulei este `0x3FFF`. Eliminarea lui B prin `mask &= ~0x1555` dă `0x2AAA`, adică șterge și ocuparea lui A din săptămânile impare. Eroarea apare exact în regiunea infezabilă, unde mai multe serii împart o celulă — deci exact acolo unde căutarea are nevoie de un cost corect.

Motorul ține de aceea, în fiecare celulă, un **contor pe săptămâni în formă *bit-sliced***: patru cuvinte de 64 de biți $c^{(0)}, \dots, c^{(3)}$, unde bitul $w$ al cuvântului $c^{(j)}$ este bitul $j$ al numărului de serii care ocupă celula în săptămâna $w$. Fiecare celulă numără astfel exact, în paralel pe toate săptămânile, până la 15 ocupanți; adunarea și scăderea unei măști sunt un sumator și un scăzător cu propagare, executate simultan pe 64 de benzi (paralelism de date în registru, fără instrucțiuni vectoriale):

```text
funcție Adaugă(celula c, masca m)                 // c are planele c[0..3]
  transport ← m
  pentru j ← 0 până la 3 execută
      (c[j], transport) ← (c[j] ⊕ transport, c[j] ∧ transport)
  dacă transport ≠ 0 atunci Depășire.Adună(c, transport)

funcție Elimină(celula c, masca m)                // precondiție: seria e prezentă în celulă
  împrumut ← m
  pentru j ← 0 până la 3 execută
      (c[j], împrumut) ← (c[j] ⊕ împrumut, ¬c[j] ∧ împrumut)
  dacă împrumut ≠ 0 atunci Depășire.Scade(c, împrumut)
```

Depășirile peste 15 ocupanți (posibile doar pe cromozomi arbitrari, generați de teste) nu se pierd: se înregistrează într-o tabelă rară, consultată prin masca $o$ a săptămânilor cu depășire. Din plane se obțin două măști derivate,

$$
G_{\ge 1} = c^{(0)} \vee c^{(1)} \vee c^{(2)} \vee c^{(3)} \vee o, \qquad G_{\ge 2} = c^{(1)} \vee c^{(2)} \vee c^{(3)} \vee o,
$$

săptămânile cu cel puțin un ocupant, respectiv cu cel puțin doi. Cu ele, variația excesului unei celule se citește direct, fără a ști *care* serii o ocupă: la adăugarea unei serii cu masca $m$, excesul crește cu $\mathrm{popcount}(m \wedge G_{\ge 1})$; la eliminarea unei serii prezente, scade cu $\mathrm{popcount}(m \wedge G_{\ge 2})$, ambele calculate înaintea operației. Planele unei celule sunt contigue (32 de octeți), iar celulele unui rând (resursă, zi) sunt consecutive, deci plasarea unei serii de 20 de tick-uri atinge, pe fiecare resursă, 640 de octeți contigui — acces secvențial, eficient pentru memoria *cache*.

### 8.3 Celelalte structuri

Figura 6.4 prezintă structurile evaluatorului: starea proprie unui fir (hărțile, profilurile zilnice, jurnalul de anulare) și datele partajate imutabile (stratul extern, domeniile, grupele-frunză).

```mermaid
classDiagram
    class DeltaEvaluator {
        -Gene[] current
        -Score score
        +long WorkUnits
        +Build(genes)
        +Delta(move) Score
        +Undo()
        +Peek(move) Score
    }
    class OccupancyMaps {
        -ulong[] planes
        -uint[] rowStamp
        +Add(row, t0, t1, mask)
        +Remove(row, t0, t1, mask)
        +Reset()
    }
    class ExternalLayer {
        -ulong[] hard0
        -ulong[] hard1
        -ulong[] soft
        +HardOverlap(row, t0, t1, mask) long
    }
    class DayProfileCache {
        +Recompute(res, day) long
    }
    class UndoLog {
        +Mark()
        +Record(entry)
        +Rollback()
    }
    class DomainStore
    class LeafGroupIndex {
        +Intersects(a, b) bool
    }
    DeltaEvaluator *-- OccupancyMaps
    DeltaEvaluator *-- DayProfileCache
    DeltaEvaluator *-- UndoLog
    DeltaEvaluator --> ExternalLayer : partajat
    DeltaEvaluator --> DomainStore : partajat
    DeltaEvaluator --> LeafGroupIndex : partajat
```

*Figura 6.4 — Structurile evaluatorului incremental: compoziția marchează starea proprie firului, asocierea simplă datele partajate imutabile.*

- **Ștampilele de generație.** Reconstruirea hărților pentru fiecare individ nou ar cere ștergerea lor. În locul ștergerii, harta ține un contor de generație și, pentru fiecare rând (resursă, zi), ștampila generației la care a fost scris ultima dată; un rând cu ștampilă veche este considerat gol și se golește abia la prima scriere. Resetarea hărții devine o incrementare, de cost constant.
- **Stratul extern.** Ocuparea externă este imutabilă pe durata rulării, deci se ține separat și se partajează de toate insulele: două plane hard (un contor al numărului de categorii hard care ocupă fiecare săptămână) și o mască soft pentru drafturi. Suprapunerea hard a unei măști $m$ se citește ca $\mathrm{popcount}(m \wedge e^{(0)}) + 2\,\mathrm{popcount}(m \wedge e^{(1)})$, egalitate valabilă fiindcă angajamentele `published`, `held` și `booking` ale aceleiași resurse sunt disjuncte prin garanția bazei de date, deci peste ele se poate suprapune cel mult indisponibilitatea unui profesor.
- **Profilurile zilnice.** Pentru fiecare pereche (resursă, zi), un cache ține lista seriilor plasate acolo și costurile memorate ale constrângerilor de profil (§6.5). Lista răspunde și la întrebarea *care* serii ocupă o celulă, necesară mutațiilor direcționate, lanțurilor și explicațiilor.
- **Jurnalul de anulare.** Reține valorile vechi ale genelor, ale costurilor de profil și ale scorului; hărțile nu se jurnalizează, fiindcă anularea unei plasări este chiar scăderea măștii ei.

### 8.4 Evaluarea unei mutări, anularea și varianta fără scriere

O mutare atribuie gene noi uneia sau mai multor serii (una la o schimbare, două la un schimb, mai multe la un lanț). Evaluarea are două faze: întâi toate plasările vechi ies din hărți, apoi toate plasările noi intră; profilurile atinse se recalculează o singură dată fiecare.

```text
funcție Delta(μ)
intrare: mutarea μ asupra seriilor s₁, …, s_q; starea curentă (soluția x)
ieșire: Δσ = σ(x') − σ(x); starea reflectă x'
  jurnal.Marchează() ; Δ ← (0, 0, 0) ; murdare ← ∅
  pentru fiecare s ∈ μ.serii execută                    // faza 1: plasările vechi ies
      pentru fiecare resursă ρ a lui s și fiecare tick din I_s execută
          Δ.h ← Δ.h − popcount(m̃_s ∧ G≥2) − suprapunereaHardExternă
          Δ.s ← Δ.s − w₁₂ · suprapunereaCuDrafturile
          Elimină(celula, m̃_s)
      Δ ← Δ − costulLocal(s) ; murdare ← murdare ∪ perechile (resursă, zi) ale lui s
  jurnal.Înregistrează(genele vechi) ; aplică genele noi
  pentru fiecare s ∈ μ.serii execută                    // faza 2: plasările noi intră
      pentru fiecare resursă ρ a lui s și fiecare tick din I'_s execută
          Δ.h ← Δ.h + popcount(m̃'_s ∧ G≥1) + suprapunereaHardExternă
          Δ.s ← Δ.s + w₁₂ · suprapunereaCuDrafturile
          Adaugă(celula, m̃'_s)
      Δ ← Δ + costulLocal(s) ; murdare ← murdare ∪ perechile (resursă, zi) ale lui s
  pentru fiecare pereche (ρ, d) ∈ murdare execută       // fiecare profil atins, o dată
      Δ.s ← Δ.s + profilNou(ρ, d) − profilMemorat(ρ, d)
  Δ ← Δ + variațiaTermenilorDePereche(μ)                 // forța majoră, S4, S10, S13, reguli
  scor ← scor + Δ
  returnează Δ

funcție Anulează()
  scoate plasările noi și readaugă plasările vechi în hărți
  jurnal.Revino()                                        // genele, profilurile, scorul
```

Faptul că toate eliminările preced adăugările garantează că, la un schimb, cele două serii nu se „văd” reciproc în poziții intermediare care nu aparțin nici soluției vechi, nici celei noi. Termenii care nu sunt de celulă (forța majoră, S4, S10, S13, regulile secretariatelor) au fiecare un **suport** declarat — mulțimea seriilor sau a perechilor (resursă, zi) de care depind —, iar evaluatorul îi recalculează exact pe cei al căror suport a fost atins. Din acest motiv, regulile secretariatelor sunt admise în evaluarea incrementală doar pentru tipurile cu suport declarat.

**Corectitudinea: „delta = complet”.** După `Delta(μ)`, scorul ținut de evaluator este exact scorul soluției noi, calculat de la zero: $\sigma(x) + \mathrm{Delta}(\mu) = \sigma(x')$. După `Anulează()`, starea evaluatorului este echivalentă observațional cu cea dinaintea mutării. Proprietatea decurge din localitate (§8.1) și din exactitatea contoarelor (§8.2) și este verificată automat printr-un test pe proprietăți care generează instanțe și cromozomi aleatori, inclusiv foarte infezabili, și compară scorul incremental cu evaluarea completă după secvențe lungi de mutări (vezi [Testare și evaluare](13-testare-si-evaluare.md)).

**Varianta fără scriere (`Peek`).** Micro-solverul din API evaluează mii de candidați pe un model partajat de mai multe cereri concurente, iar aplicarea și anularea ar cere acces exclusiv. `Peek(μ)` execută aceeași secvență de operații ca `Delta`, dar pe o **suprapunere locală rară**, proprie apelului (celulele și profilurile modificate de pașii anteriori ai mutării); fiecare citire consultă întâi suprapunerea, apoi modelul. Rezultatul este identic cu al lui `Delta`, iar modelul rămâne neschimbat, deci poate fi citit simultan de mai multe fire.

**Unitățile de lucru.** Evaluatorul numără **unitățile de lucru** consumate: operațiile elementare pe o celulă (o adăugare, o eliminare sau o citire de plane). Unitatea este, în medie, proporțională cu timpul, dar este o funcție a stării, nu a mașinii; ea servește drept măsură deterministă a costului pentru selecția adaptivă a operatorilor (§9.6) și pentru bugetele căutărilor lungi.

### 8.5 Costul estimat

Pentru o facultate medie ($n = 900$ de serii, durată medie de 20 de tick-uri, 5 resurse pe serie), estimarea de proiectare este de 50–100 µs pentru construcția completă a stării unui individ (circa 90 000 de operații pe celule, plus profilurile) și de 2–4 µs pentru evaluarea incrementală a unei mutări simple, pe un nucleu. Evaluarea incrementală ar evalua deci de 12 până la 50 de ori mai multe mutări pe secundă decât evaluarea completă. Cifrele sunt estimări; verificarea lor, prin numărul de mutări evaluate pe secundă, face parte din evaluarea experimentală. Memoria este dominată de hărțile de ocupare (32 de octeți pe celulă): circa 22 MB pe insulă și 195 MB pe rulare, alocați o singură dată, cu ținta de zero alocări în bucla critică.

## 9. Algoritmul memetic

### 9.1 Schema generală

Un algoritm memetic combină căutarea populațională a unui algoritm genetic [Holland, 1975; Goldberg, 1989] cu o căutare locală aplicată indivizilor [Moscato, 1989; Neri și Cotta, 2012]. Trei principii de proiectare decurg din literatura orarelor și se regăsesc în fiecare componentă:

1. bugetul de timp este dominat de căutarea locală, nu de recombinare;
2. operatorii de mutație sunt și vecinătățile căutării locale, cu același cod de evaluare;
3. contribuția recombinării și a insulelor peste căutarea locală singură se **măsoară** prin experimente de ablație, nu se presupune.

Scheletul este de tip ***steady-state***: descendenții se inserează unul câte unul în populație, înlocuind cel mai slab individ, în loc să înlocuiască populația întreagă. O **generație** a unei insule înseamnă $\lambda = 16$ descendenți produși și inserați; o **epocă** înseamnă $m$ generații ale fiecărei insule, urmate de o barieră de sincronizare și de migrare (§10). Pseudocodul unei rulări este următorul:

```text
funcție RuleazăRulare(model, configurație, seed, anulare)
  r ← Xoshiro256**( SplitMix64(seed) )
  pentru i ← 0 până la I − 1 execută                    // I = 8 insule logice
      insulă[i].rng ← r ; r ← r.Salt()                  // fluxuri disjuncte (§11)
      InițializeazăPopulația(insulă[i])                 // §9.2
  epocă ← 0 ; global ← cel mai bun din toate insulele
  repetă
      în paralel, pe Φ fire, pentru fiecare insulă i execută
          pentru g ← 1 până la m execută GenerațieInsulă(insulă[i])
      barieră                                            // toate insulele au terminat epoca
      dacă epocă ≥ e₀ atunci Migrează(epocă)             // un singur fir, ordinea indecșilor
      global ← cel mai bun dintre global și cei mai buni ai insulelor
      raportează progresul ; motiv ← Oprire(...) ; epocă ← epocă + 1
  până când motiv ≠ niciunul
  returnează (global, motiv, statistici)

funcție GenerațieInsulă(I)
  repetă de λ ori
      p₁ ← Turneu(2) ; p₂ ← Turneu(2)                   // comparator lexicografic
      dacă U() < p_c(n) atunci copil ← CrossoverPeBlocuri(p₁, p₂) altfel copil ← clonă(p₁)
      evaluator.Construiește(copil) ; σ₀ ← σ(copil) ; u₀ ← unitățiDeLucru
      a ← bandit.Alege()                                 // §9.6
      evaluator.Delta( mutare propusă de operatorul a ) // mutația se acceptă necondiționat
      bandit.Recompensează(a, σ₀, σ(copil), unitățiDeLucru − u₀)
      LAHC(copil, k_LS, L)                               // §9.7, lamarckian
      Înlocuiește(copil)                                 // fără duplicate, §9.3
  g ← g + 1
  dacă g mod n_E = 0 atunci CăutareLungăPeElită()        // §9.8
  dacă stagnare ≥ S_imm atunci imigranți constructivi    // §9.9
  dacă stagnare ≥ S_rst atunci reconstruiește 50 % din insulă, păstrând elita
```

Figura 6.5 prezintă producerea unui descendent ca activitate.

```mermaid
flowchart TD
    A["Turneu binar lexicografic: părinții p1 și p2"] --> B{"Crossover cu probabilitatea pc(n)?"}
    B -- da --> C["Crossover pe blocuri<br/>cu reinserție constructivă"]
    B -- nu --> D["Clonă a lui p1"]
    C --> E["Construiește starea evaluatorului"]
    D --> E
    E --> F["Mutație aleasă de bandit,<br/>recompensată imediat"]
    F --> G["Căutare locală LAHC:<br/>k mutări alese de bandit, Delta sau Anulează"]
    G --> H{"Duplicat sau mai slab<br/>decât cel mai slab individ?"}
    H -- nu --> I["Înlocuiește cel mai slab individ"]
    H -- da --> J["Copilul se aruncă"]
```

*Figura 6.5 — Producerea și inserarea unui descendent într-o insulă.*

### 9.2 Populația inițială

Populația inițială se **construiește**, nu se generează aleator: o inițializare euristică ridică substanțial calitatea de pornire [Burke et al., 1998], iar metodele competitive pe probleme de orar pornesc din soluții aproape fezabile. Ordinea de plasare este „cel mai constrâns întâi”, principiul euristicii de colorare a grafurilor după gradul de saturație [Brélaz, 1979]:

1. plasările blocate se plasează primele;
2. celelalte serii se extrag dintr-o coadă de priorități după numărul de poziții încă libere pe profesorii și grupele lor (crescător), gradul în graful de conflicte (descrescător), durată (descrescătoare) și un număr aleator;
3. pentru seria extrasă, costul pe profesori și grupe se calculează o singură dată pentru fiecare (zi, start, mască), independent de sală, iar sala se alege apoi doar pentru cele mai bune câteva poziții.

Inițializarea euristică omogenizează însă populația [Burke et al., 1998], de aceea populația este **mixtă**: o fracțiune (implicit jumătate) se construiește aproape lacom (*greedy*), cu zgomot mic în alegerea poziției, iar restul cu zgomot mare; duplicatele se perturbă până devin distincte. Diversitatea se măsoară (distanța Hamming medie pe epocă), nu se presupune.

### 9.3 Selecția și înlocuirea

**Selecția** folosește turneul binar pe comparatorul lexicografic: doi indivizi aleși uniform, câștigă cel mai bun, iar la egalitate primul extras, pentru determinism. Turneul are presiune de selecție moderată, cost constant și, spre deosebire de ruletă, nu cere un scalar [Goldberg și Deb, 1991].

**Înlocuirea** este *steady-state*: copilul ia locul celui mai slab individ dacă nu este mai slab decât acesta și dacă nu este duplicat. Interzicerea duplicatelor este cea mai eficientă măsură simplă de diversitate raportată pe orare [Alkan și Özcan, 2003]; acceptarea egalității permite deriva neutră pe platourile frecvente la orare, fără ca populația să se umple cu copii ale aceluiași individ. Testul de duplicat folosește o funcție de dispersie (*hash*) Zobrist: disjuncția exclusivă a câte unei valori pseudoaleatoare pentru fiecare pereche (serie, genă), actualizată în timp constant la fiecare mutare; coliziunile se confirmă prin compararea genelor. Cum se înlocuiește doar cel mai slab individ, cel mai bun scor al populației nu se pierde niciodată: elitismul este garantat prin construcție.

### 9.4 Crossover-ul pe blocuri

Crossover-ul *n-point* sau uniform pe vectorul de gene distruge structura orarului: pe instanțe mari, recombinarea devine o macro-mutație [Lewis și Paechter, 2007]. Operatorii competitivi sunt structurali. **Crossover-ul pe blocuri** aplică această idee codificării directe: seriile se partiționează în blocuri după o resursă-pivot — grupa sau primul profesor —, iar toate seriile unui bloc vin de la același părinte. Orarul unei grupe sau al unui profesor, coerent la părinte, rămâne coerent la copil; coliziunile apar doar între blocuri moștenite de la părinți diferiți și se repară constructiv.

```text
funcție CrossoverPeBlocuri(a, b)
  tip ← alege aleator {grupă, profesor} ; B ← partiția seriilor în blocuri după tip
  pentru fiecare bloc β, într-o ordine aleatoare execută
      părinte ← a sau b, cu probabilitatea ½ ; copiază genele seriilor din β de la părinte
  E ← ∅
  pentru fiecare serie s, în ordinea moștenirii execută        // eliminarea coliziunilor hard
      dacă s e blocată atunci plaseaz-o ; continuă
      dacă plasarea lui s creează un conflict hard atunci E ← E ∪ {s} (scoasă temporar)
      altfel plaseaz-o
  pentru fiecare s ∈ E, „cel mai constrâns întâi” execută      // reinserție constructivă
      candidați ← plasarea lui s în celălalt părinte ∪ un eșantion din domeniul lui s
      plasează s la candidatul cu cel mai bun scor (evaluat cu Peek)
  returnează copilul
```

Fiindcă literatura arată că pe instanțe mari recombinarea aduce puțin peste căutarea locală [Lewis și Paechter, 2007; Song et al., 2018], **rata de crossover scade cu mărimea instanței**:

$$
p_c(n) = \begin{cases} p_0 & \text{dacă } n \le n_0, \\ \max\bigl(p_{\min},\ p_0 \sqrt{n_0 / n}\bigr) & \text{dacă } n > n_0, \end{cases}
$$

cu valorile implicite $p_0 = 0{,}8$, $n_0 = 300$ și $p_{\min} = 0{,}3$. Valorile sunt puncte de plecare pentru reglare (vezi [Parametri și reglaje](07-parametri-si-reglaje.md#3-recombinarea-și-mutația)); dacă experimentele arată că recombinarea nu aduce nimic, rezultatul se raportează ca atare.

### 9.5 Mutațiile specifice

Mutațiile corespund vecinătăților de mutare și de schimb folosite de metaeuristicile de vârf pentru orare [Lewis și Thompson, 2015], adaptate recurenței pe măști (Tabelul 6.8).

*Tabelul 6.8 — Operatorii de mutație, care sunt și vecinătățile căutării locale.*

| Operator | Mutarea | Aplicabil când | Ținta tipică |
|----------|---------|----------------|--------------|
| `ParityFlip` | schimbă paritatea măștii (la seria compusă, a ambelor formații) | seria are două măști posibile | conflicte de grupă sau de profesor în săptămânile unei parități |
| `RoomOnly` | altă sală din domeniu, preferând sălile libere în acel interval și în acele săptămâni | cel puțin două săli eligibile | H1, H8, S8 |
| `Shift` | ora de start vecină din domeniu; la margine, ziua vecină | cel puțin două ore de start | H2, H3, ferestre |
| `SwapEqual` | interschimbă (zi, start) între două serii de aceeași durată, compatibile reciproc | există un partener | conflicte simetrice |
| `RoomRematch` | reatribuie sălile tuturor seriilor dintr-un interval, prin potrivire bipartită lacomă | cel puțin două serii | H1, S8 |

Seria asupra căreia se aplică o mutare se alege, cu o probabilitate configurabilă (implicit 0,7), din **mulțimea de conflict** — seriile cu contribuție hard nenulă —, ceea ce direcționează căutarea pe violări, ca în algoritmii memetici competitivi pe orare [Jat și Yang, 2008; Alkan și Özcan, 2003]. Orice mutare propusă rămâne în domeniu și nu atinge genele blocate, deci constrângerile de domeniu și H7 se păstrează prin construcție.

### 9.6 Selecția adaptivă a operatorilor: banditul UCB

Care mutație este utilă depinde de fază: în regiunea infezabilă, `Shift` și `ParityFlip` pe mulțimea de conflict rezolvă conflictele de grupă și de profesor; în faza de rafinare soft, `RoomOnly` și `RoomRematch` reduc penalizarea de capacitate. Alegerea operatorului este de aceea o problemă de **bandit cu mai multe brațe**: fiecare operator este un braț, iar recompensa este îmbunătățirea adusă. Fiecare insulă are propriul bandit, cu cele cinci brațe din Tabelul 6.8, iar alegerea folosește regula UCB (*upper confidence bound*) [Auer et al., 2002], în forma folosită de selecția adaptivă a operatorilor [Da Costa et al., 2008]:

$$
a^{*} = \operatorname*{arg\,max}_{a} \left( Q_a + c \sqrt{\frac{2 \ln N}{n_a}} \right), \qquad N = \sum_a n_a,
$$

unde $Q_a$ este recompensa medie a brațului $a$, iar $n_a$ numărul aplicărilor lui, ambele calculate pe o **fereastră glisantă** a ultimelor $W_b$ aplicări (implicit 200), care face banditul sensibil la schimbarea fazei; $c$ (implicit 1) dozează explorarea. Un braț fără aplicări în fereastră se alege înaintea celorlalte, iar la egalitate câștigă indexul cel mai mic, pentru determinism. Garanția teoretică a regulii UCB presupune recompense staționare și mărginite, condiții care nu se păstrează aici; de aceea $c$ și $W_b$ se reglează empiric.

**Recompensa.** Banditul alege operatorul atât pentru mutația fiecărui descendent, cât și pentru fiecare pas al căutării locale. Recompensa unei aplicări compară soluția **imediat după** mutarea propusă cu soluția dinaintea ei, indiferent dacă mutarea este apoi acceptată sau anulată, și păstrează ierarhia scorului:

$$
g = \begin{cases} 1 & \text{dacă partea } (h, p) \text{ s-a îmbunătățit}, \\ \tfrac12 \min\bigl(1,\ \Delta s / \hat s\bigr) & \text{dacă } (h, p) \text{ e neschimbată și } s \text{ a scăzut cu } \Delta s, \\ 0 & \text{altfel,} \end{cases} \qquad r = \frac{g}{u / \bar u},
$$

unde $\hat s$ este mediana mobilă a îmbunătățirilor soft nenule, $u$ unitățile de lucru consumate de acea mutare, iar $\bar u$ media lor mobilă. Orice îmbunătățire hard valorează 1, orice îmbunătățire soft cel mult ½, iar împărțirea la costul normalizat transformă câștigul în *eficiență*. Măsurarea imediată izolează efectul brațului ales de cel al crossover-ului și al celorlalte mutări ale căutării locale.

**De ce unități de lucru, nu milisecunde.** O recompensă calculată pe ceasul real ar face alegerea operatorilor dependentă de încărcarea mașinii: două rulări cu același seed ar alege operatori diferiți, iar reproductibilitatea s-ar pierde. Costul se măsoară de aceea în unități de lucru deterministe (§8.4); raportul dintre unități și milisecunde se măsoară separat, pentru analiză.

### 9.7 Căutarea locală pe descendent: LAHC

Fiecare descendent trece printr-o căutare locală scurtă, **lamarckiană** — genele îmbunătățite se scriu înapoi în cromozom, nu doar scorul [Whitley et al., 1994] —, înainte de a intra în populație. Regula de acceptare este *late acceptance hill climbing* (LAHC, „urcarea cu acceptare întârziată”) [Burke și Bykov, 2017]: o mutare se acceptă dacă soluția candidată nu este mai slabă decât cea curentă sau decât soluția curentă de acum $L$ pași.

```text
funcție LAHC(evaluator, x, k, L)
  F[0 .. L−1] ← σ(x) ; xBest ← copie(x) ; σBest ← σ(x)
  pentru i ← 0 până la k − 1 execută
      o ← bandit.Alege() ; u₀ ← unitățiDeLucru
      Δ ← evaluator.Delta( mutare propusă de o ) ; σ' ← σ(x) + Δ
      bandit.Recompensează(o, σ(x), σ', unitățiDeLucru − u₀)
      v ← i mod L
      dacă σ' ⪯ σ(x) sau σ' ⪯ F[v] atunci σ(x) ← σ'     // acceptă
      altfel evaluator.Anulează()                        // respinge: starea revine exact
      F[v] ← σ(x)
      dacă σ(x) ≺ σBest atunci xBest ← copie(x) ; σBest ← σ(x)
  dacă σBest ≺ σ(x) atunci x ← xBest
  returnează σBest
```

LAHC are un singur parametru, lungimea istoricului $L$, și folosește costul **doar prin comparații**. De aici trei proprietăți: este bine definită pe tupluri lexicografice; se comportă identic sub orice transformare strict monotonă a costului; nu întoarce niciodată o soluție mai slabă decât cea primită. Aceasta este rațiunea alegerii ei în locul călirii simulate (*simulated annealing*), care acceptă o înrăutățire $\Delta E$ cu probabilitatea $e^{-\Delta E / T}$ [Kirkpatrick et al., 1983] și are deci nevoie de diferențe numerice de cost și de o temperatură calibrată, adică de o scalarizare a tuplului — exact ponderile pe care comparatorul lexicografic le elimină. Cu $k_{LS} = 200$ de mutări și un cost de ordinul microsecundelor pe evaluare, căutarea pe un descendent durează, după estimările de proiectare, sub o milisecundă și domină costul unei generații, așa cum cere primul principiu din §9.1.

### 9.8 Căutarea lungă pe elită: lanțuri Kempe și lanțuri de ejecție

La fiecare $n_E$ generații (implicit 50), cel mai bun individ al insulei trece printr-o căutare lungă, cu vecinătăți compuse și cu un buget de unități de lucru. Alegerea vecinătății este decizia cea mai importantă a unei căutări locale pentru orare, iar vecinătățile bazate pe **lanțuri Kempe** s-au dovedit cele mai eficiente [Thompson și Dowsland, 1998]; conceptul provine din teoria colorării grafurilor [Kempe, 1879]. **Lanțurile de ejecție** — secvențe în care fiecare pas „ejectează” o activitate ce trebuie reinserată — provin de la [Glover, 1996] și au fost generalizate pentru repararea orarelor de [Kingston, 2016].

- **Lanțul Kempe.** Fie o serie $s$ la poziția (zi₁, start₁) și o poziție opusă (zi₂, start₂). Lanțul este componenta conexă a lui $s$ în graful de conflicte dintre seriile de aceeași durată de la cele două poziții (două serii sunt legate dacă au un profesor sau o grupă comună și măști efective care se intersectează). Mutarea compusă schimbă între ele cele două părți ale lanțului, apoi reatribuie sălile pe ambele poziții. Dacă înainte nicio pereche de serii de la aceeași poziție nu era în conflict de profesor sau de grupă și cele două zile au aceleași săptămâni libere, mutarea nu creează conflicte interne de profesor sau de grupă; restricția la serii de aceeași durată face această proprietate adevărată pe tick-uri. Fără ipoteza zilelor libere, mutarea rămâne evaluată exact și se acceptă doar dacă nu înrăutățește scorul; de aceea căutarea alege de preferință poziții opuse în zile cu aceleași săptămâni libere.
- **Lanțul de ejecție.** O serie se mută într-o poziție țintă; dacă apar conflicte hard cu o singură altă serie (ramificare 1), pentru aceasta se caută la rândul ei o mutare fezabilă, până la adâncimea 2. Costul crește exponențial cu adâncimea, de aceea adâncimea și ramificarea sunt limitate, iar un lanț eșuat lasă starea neschimbată, prin anulări în cascadă.

Căutarea pe elită alternează cele două vecinătăți, pornind de la o serie din mulțimea de conflict dacă elita este infezabilă sau de la seria cu cel mai mare cost soft local altfel, și înlocuiește elita doar cu o soluție strict mai bună și nedublată. Aceleași lanțuri de ejecție servesc micro-solverul (§14).

### 9.9 Diversitatea

Două mecanisme refac diversitatea unei insule care stagnează:

- **imigranții constructivi:** după un număr de generații fără îmbunătățire, între 5 % și 10 % dintre cei mai slabi indivizi sunt înlocuiți cu indivizi construiți ca la inițializare, cu zgomot mare — prin analogie cu imigranții aleatori, găsiți mai robuști decât hipermutația în mediile dinamice [Cobb și Grefenstette, 1993];
- **reconstruirea parțială:** după o stagnare mai lungă, jumătate din populația insulei se reconstruiește, păstrând elita.

## 10. Modelul cu insule și migrația

### 10.1 Insulele

Modelul cu insule rulează $I = 8$ subpopulații fixe, care evoluează independent și schimbă rar indivizi. Insulele sunt un alt algoritm decât algoritmul genetic cu o singură populație, nu doar o accelerare a lui [Cantú-Paz și Goldberg, 2000; Alba și Tomassini, 2002]: izolarea parțială menține diversitatea, iar avantajul este mai mare pe problemele parțial separabile [Whitley et al., 1999], cum este orarul unei facultăți, în care anii de studiu și catedrele interacționează puțin. Pe orare, câștigul raportat al insulelor este mai ales robustețea — ieșirea din platourile cu violări hard reziduale. Modelul *master–slave*, care distribuie doar evaluarea, aduce puțin când evaluarea este deja incrementală, fiindcă sincronizarea domină costul [Alba și Tomassini, 2002].

Numărul de insule este **fix și independent de hardware**: cele 8 insule logice se multiplexează pe firele disponibile. Numărul de fire al unei rulări este

$$
\Phi = \max\left(1,\ \min\left(I,\ \left\lfloor \frac{\mathrm{ProcessorCount}}{\mathrm{WorkerCount}} \right\rfloor,\ \Phi_{\mathrm{cfg}}\right)\right),
$$

unde `ProcessorCount` este numărul de procesoare logice vizibile procesului, `WorkerCount` numărul de rulări concurente ale procesului de fundal, iar $\Phi_{\mathrm{cfg}}$ un plafon opțional. Insulele se atribuie static firelor (insula $i$ pe firul $i \bmod \Phi$): cu 8 fire, câte o insulă pe fir; cu 4 fire, câte două, rulate alternativ în epocă. Starea fiecărei insule este alocată de firul ei și nu împarte linii de *cache* cu a altor insule.

```mermaid
flowchart LR
    subgraph T0["Firul 0"]
        I0["Insula 0"]
        I4["Insula 4"]
    end
    subgraph T1["Firul 1"]
        I1["Insula 1"]
        I5["Insula 5"]
    end
    subgraph T2["Firul 2"]
        I2["Insula 2"]
        I6["Insula 6"]
    end
    subgraph T3["Firul 3"]
        I3["Insula 3"]
        I7["Insula 7"]
    end
    BAR{{"Barieră la sfârșitul epocii"}}
    POST["Pe un singur fir: migrare pe inel,<br/>cel mai bun global, progres, oprire"]
    I0 --> BAR
    I4 --> BAR
    I1 --> BAR
    I5 --> BAR
    I2 --> BAR
    I6 --> BAR
    I3 --> BAR
    I7 --> BAR
    BAR --> POST
```

*Figura 6.6 — Cele 8 insule logice multiplexate pe 4 fire, bariera de la sfârșitul epocii și acțiunea secvențială de după ea.*

### 10.2 Migrația

Parametrii migrației urmează studiul empiric al lui Skolicki și De Jong: intervalul contează mult mai mult decât numărul de migranți, intervalele foarte scurte omogenizează insulele, iar unul sau doi migranți sunt suficienți [Skolicki și De Jong, 2005]. Regulile sunt:

- **migrația este sincronă**, la granița epocii, după bariera la care toate insulele au terminat cele $m$ generații (implicit 32, adică 512 descendenți, circa patru reînnoiri ale unei populații de 128);
- **topologia este un inel cu rotație:** la epoca $e$, insula $i$ trimite doi migranți, aleși prin turneu de 3, insulei $(i + k_e) \bmod I$, cu $k_e = 1 + (e \bmod (I - 1))$, astfel încât în $I - 1$ epoci fiecare insulă primește de la toate celelalte;
- **nu se migrează în primele 2 epoci**, ca insulele să-și stabilizeze diversitatea înaintea primului schimb;
- **toate ieșirile se calculează înaintea oricărei intrări**, deci ordinea în care insulele primesc migranți nu influențează migranții trimiși;
- **un migrant intră doar dacă este strict mai bun** decât cel mai slab individ al destinației și nu este duplicat, ca o insulă fezabilă să nu importe violări hard;
- **cel mai bun individ global** se actualizează la barieră; la o anulare, se compară în plus cei mai buni indivizi curenți ai insulelor, ca rezultatul să nu piardă progresul ultimei epoci incomplete.

Migrația sincronă este mai lentă decât cea asincronă, preferată pe clustere, dar este condiția determinismului (§11).

## 11. Determinismul și reproductibilitatea

Cerința [N-08](02-cerinte.md) cere ca o rulare să poată fi repetată identic. Literatura algoritmilor paraleli tratează rar această cerință; motorul o obține prin construcție.

**Generatoarele pseudoaleatoare.** Fiecare insulă are propriul generator xoshiro256** [Blackman și Vigna, 2021]. Starea primei insule se obține prin SplitMix64 din seed-ul rulării, iar starea fiecărei insule următoare din cea precedentă prin funcția de salt a generatorului (`Jump`, echivalentă cu $2^{128}$ apeluri):

$$
\mathrm{rng}_0 = \mathrm{SplitMix64}(\mathrm{seed}), \qquad \mathrm{rng}_{i+1} = \mathrm{Salt}(\mathrm{rng}_i), \quad i = 0, \dots, I - 2 .
$$

Fluxurile insulelor sunt astfel subsecvențe **disjuncte** ale aceluiași generator, nu doar decorelate. Generatoarele standard ale platformei nu se folosesc în motor: instanțele lor nu sunt sigure pentru fire, generatorul partajat nu poate fi însămânțat, iar generatorul însămânțat păstrează, pentru compatibilitate, un algoritm mai vechi.

**Garanția.** Pentru un instantaneu al problemei, un seed și o configurație date, pe aceeași platformă, starea tuturor insulelor la sfârșitul oricărei epoci încheiate fără anulare — populații, evaluatoare, generatoare, bandiți — și cel mai bun individ global sunt aceleași pentru orice număr de fire și pentru orice ordonanțare a firelor de către sistemul de operare. Argumentul este o inducție pe epoci: fiecare insulă citește în timpul epocii doar modelul imutabil și propria stare, pe care nu o scrie nicio altă insulă; succesiunea operațiilor ei este fixă; nicio decizie nu depinde de ceas (banditul măsoară costul în unități de lucru); scorurile sunt întregi; acțiunea de după barieră rulează pe un singur fir, în ordinea fixă a indecșilor. Atribuirea insulelor pe fire schimbă doar *momentul* în care se calculează fiecare stare, nu valoarea ei.

**Limitele garanției** sunt declarate explicit:

- **Aceeași platformă** înseamnă aceeași arhitectură de procesor, același sistem de operare, aceeași versiune a runtime-ului .NET și același binar al motorului. Banditul folosește calcule în virgulă mobilă (logaritm, radical), a căror reproducere exactă nu este garantată între biblioteci matematice și arhitecturi (x64, ARM64); între platforme, reproducerea este **statistică**.
- **Oprirea pe timp și anularea** opresc insulele în puncte dependente de ceas, deci ultima epocă incompletă nu intră sub garanție. Fiecare rulare înregistrează de aceea numărul de generații atins, iar o reluare cu criteriul „număr maxim de generații” egal cu acel număr reproduce exact rezultatul.
- **Trei condiții de implementare**, verificate prin revizuirea codului și printr-un test automat de regresie: niciun apel la generatorul global sau la ceas în interiorul unei epoci; nicio iterare peste colecții cu ordine dependentă de valori de dispersie aleatorizate; nicio sumă în virgulă mobilă între fire.

Cu fiecare rulare se persistă instantaneul (cu o sumă de control a conținutului), seed-ul, configurația completă, versiunea motorului, platforma și numărul de generații atins. Din ele, orice rulare se poate reproduce bit cu bit pe aceeași platformă și statistic pe oricare alta. Interfața afișează seed-ul în detaliile tehnice ale generării, cu posibilitatea de a-l copia.

## 12. Criteriile de oprire

Criteriile de oprire se verifică după fiecare epocă, la barieră, în ordinea din Tabelul 6.9; primul îndeplinit decide motivul opririi.

*Tabelul 6.9 — Criteriile de oprire.*

| Ordine | Criteriu | Condiție | Reproductibil |
|-------:|----------|----------|---------------|
| 1 | anulare | secretariatul a cerut oprirea generării | nu (depinde de ceas) |
| 2 | număr maxim de generații | numărul de generații a atins plafonul configurat (implicit nelimitat) | da |
| 3 | buget de timp | timpul scurs a atins bugetul (implicit 300 s) | nu (depinde de ceas) |
| 4 | convergență | cel mai bun individ global este fezabil ($h = 0$) și costul soft nu s-a îmbunătățit de $S$ generații (implicit 100) | da |

Când se cere replicarea exactă a unei rulări, numărul maxim de generații devine criteriul primar. Anularea se semnalează pe două canale — baza de date, ca sursă de adevăr, și un canal rapid prin Redis — și se verifică între generații; în cazul unei rulări în curs, cel mai bun individ găsit se salvează **întotdeauna** ca versiune draft (vezi [API și timp real](10-api-si-timp-real.md)). O rulare care se încheie cu violări hard reziduale produce tot o versiune draft, în care conflictele apar marcate în editor, cu propuneri de rezolvare.

În timpul rulării, motorul publică progresul (generația, timpul scurs, cel mai bun individ, cel mai bun individ al fiecărei insule, fracția indivizilor fezabili, defalcarea violărilor hard pe tip, o hartă de căldură) printr-un canal mărginit care păstrează cele mai recente evenimente, cu cel mult 4 actualizări pe secundă ([N-01](02-cerinte.md)); un consumator lent pierde evenimente vechi, dar nu încetinește evoluția.

## 13. Preflight-ul: verificarea fezabilității înainte de generare

### 13.1 Rolul

Un algoritm de căutare nu poate distinge o instanță grea de una imposibilă: pe o instanță infezabilă, rularea consumă bugetul și se încheie cu violări reziduale, fără explicație. **Preflight-ul** verifică, înaintea pornirii unei rulări și oricând din editor, **condiții necesare** de fezabilitate și refuză sau avertizează. Condițiile sunt numărări simple de tip graf și cuplaj din teoria orarelor [de Werra, 1985], calculate pe aceleași domenii pe care le folosește motorul (§4.2). În interfața secretariatelor, preflight-ul se numește „verificarea datelor”.

### 13.2 Verificările

*Tabelul 6.10 — Verificările preflight-ului.*

| Problemă | Tip | Exemplu de mesaj |
|----------|-----|------------------|
| serie fără sală eligibilă (domeniu de săli vid) | blocantă, de infezabilitate | „Cursul X (două serii cuplate, 212 studenți, proiector): nicio sală cu cel puțin 212 locuri și proiector.” |
| serie fără oră de start eligibilă | blocantă, de infezabilitate | „Laboratorul Y: fereastra programului și indisponibilitățile profesorului nu lasă nicio oră de start.” |
| profesor supraîncărcat | blocantă, de infezabilitate | „Profesorul Z: 26 de ore pe săptămână în primul modul, dar disponibil doar 20.” |
| grupă supraîncărcată | blocantă, de infezabilitate | „Grupa W: 12 ședințe pe săptămână în fereastra 16:30–20:50 a 4 zile, adică 12 intervale disponibile, fără marjă.” |
| săli insuficiente pe un prag de capacitate | blocantă, de infezabilitate | „Activitățile de peste 150 de studenți cer mai mult timp decât au liber sălile de această capacitate.” |
| conflict deja inevitabil între serii fixe | blocantă, de infezabilitate | „Grupa V are două cuplaje fixate de alte facultăți la aceeași oră (marți 11:30, săptămânile 1–7).” → sugestie: cerere de forță majoră |
| reguli hard contradictorii (ale unui profesor comun, sau ale unei ținte și ale țintelor de deasupra ei) | blocantă, de infezabilitate | regulile nu lasă nicio poziție comună: zile fixe („doar în aceste zile”) fără zi comună sau numai cu zile libere, ferestre permise disjuncte, fereastra unei zile acoperită de ferestre blocate |
| recurență ambiguă | blocantă, de date | „Seminarul U: 10 ședințe în 14 săptămâni — alegeți tiparul.” |
| cuplaj încă neacceptat | avertisment | cursul cuplat se planifică provizoriu cu grupele ambelor facultăți; orarul nu se poate publica până la decizia celeilalte facultăți |

Erorile blocante sunt de două feluri. Erorile **de infezabilitate** certifică faptul că nu există niciun orar fără violări hard. Eroarea **de date** (recurența ambiguă) nu spune nimic despre fezabilitate: ea blochează rularea fiindcă modelul este incomplet până la decizia secretariatului. Cuplajul neacceptat devine blocant abia la publicare, la ambele facultăți (vezi [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).

### 13.3 Condițiile de încărcare și de capacitate

O serie este *prezentă sigur* în săptămâna $w$ dacă $w$ este în orizont, aparține tuturor măștilor posibile ale seriei și nu este liberă în nicio zi permisă seriei: oriunde ar fi plasată, seria ocupă atunci $\delta_s$ tick-uri în săptămâna $w$. Pentru o resursă $\rho$ (profesor sau grupă) și o săptămână $w$, **condiția de încărcare** cere ca cererea seriilor prezente sigur să nu depășească timpul permis resursei, minus ocuparea ei externă hard:

$$
\sum_{s :\ \rho \in \mathrm{res}(s),\ s \text{ prezentă sigur în } w} \delta_s \;\le\; \bigl\lvert \text{tick-urile din ferestrele lui } \rho \bigr\rvert - \mathrm{ExtHard}_\rho(w).
$$

Pentru săli se verifică o **condiție de tip Hall** pe fiecare prag de capacitate $\kappa$ dintre valorile distincte ale audiențelor: cererea seriilor cu audiența cel puțin $\kappa$ (și fără săli virtuale) nu poate depăși timpul liber al sălilor cu capacitatea cel puțin $\kappa$. Verificarea se repetă pe clase de tip de sală și de dotări.

Dacă preflight-ul raportează o eroare de infezabilitate, atunci, în absența unei forțe majore aprobate pentru entitățile implicate, nu există niciun orar cu gradul hard nul: un domeniu vid face mulțimea soluțiilor vidă; o încălcare a condiției de încărcare obligă, după principiul cutiei, două serii să ocupe același tick sau o serie să ocupe un tick ocupat extern; la fel pentru capacitate. Reciproca nu este adevărată: un preflight fără erori nu garantează existența unei soluții fezabile. Valoarea condițiilor este de **diagnostic**: fiecare eroare indică entitățile implicate și o sugestie — sala cea mai apropiată și ce îi lipsește, ferestrele și indisponibilitățile care golesc domeniul, cererea de forță majoră pentru conflictele inevitabile —, exprimate ca chei de mesaj cu argumente, afișate în română sau în engleză ([N-07](02-cerinte.md)). Pentru o facultate medie, preflight-ul durează sub o secundă.

## 14. Micro-solverul și harta de fezabilitate

### 14.1 Rolul și utilizările

Micro-solverul răspunde la întrebarea „unde pot pune *această* serie sau ocurență fără să stric nimic?”, fără a porni algoritmul genetic ([R-05, R-15](02-cerinte.md)). El reutilizează evaluatorul motorului prin varianta fără scriere `Peek` (§8.4) și urmează practica sistemelor interactive de orar: sugestii cu adâncime limitată de schimbări înlănțuite, căutare cu buget de timp și indicarea constrângerii responsabile pentru fiecare conflict [Müller et al., 2005; Rudová et al., 2011]. Bugetele sunt cele din cerința [N-02](02-cerinte.md) (Tabelul 6.11).

*Tabelul 6.11 — Utilizările micro-solverului.*

| Utilizare | Buget | Ieșire |
|-----------|-------|--------|
| harta de fezabilitate la mutarea prin tragere | ≤ 300 ms (percentila 95) | pentru fiecare celulă (zi, oră): verde (fezabil), galben (fezabil cu altă sală sau cost soft mai mare), roșu (conflict hard), cu cea mai bună sală și primii trei contributori la conflict |
| validarea unei propuneri scrise de un participant într-o discuție de conflict (*what-if*) | ≤ 300 ms | conflictele noi, variația costului soft, persoanele afectate |
| propuneri automate pentru un conflict | ≤ 2 s | trei variante diferite, A, B și C, cu efectele lor secundare |
| reparări la publicare | ≤ 2 s | întâi variantele care mută doar draftul facultății care publică, apoi, dacă nu există, discuții cu celelalte facultăți |
| reprogramare punctuală (de exemplu din cauza unei conferințe) | ≤ 2 s pe ocurență | A/B/C în aceeași săptămână, cu masca de un bit; altfel în săptămâna următoare, dar niciodată după sfârșitul perioadei de predare |
| reparare în masă (de exemplu un profesor indisponibil o săptămână întreagă) | job în procesul de fundal | set de propuneri, grupate pe discuții |

Dacă nu există loc pentru o reprogramare punctuală, rămân ca opțiuni înlocuirea profesorului sau ședința online.

### 14.2 Algoritmul propunerilor

Pentru propuneri, micro-solverul parcurge trei etape:

1. **Enumerarea directă:** toate plasările (zi, oră de start, sală, mască) din domeniul țintei, evaluate cu `Peek`.
2. **Lanțurile de ejecție**, dacă nu există destule plasări fără conflicte noi: pentru fiecare plasare blocată de *o singură* altă serie, se caută o mutare fezabilă a acesteia, la adâncimea 1, apoi 2. Lanțurile care ating serii ale altei facultăți sunt permise, dar **marcate**, fiindcă cer acordul acelei facultăți.
3. **Clasarea și diversificarea:** candidații se ordonează după violările hard introduse, costul soft, numărul de persoane afectate, numărul de mutări și distanța față de plasarea inițială; primele trei variante *diferite* (altă zi sau o oră mai depărtată, apoi cel puțin altă sală) devin propunerile A, B și C.

```mermaid
flowchart TD
    Q["Cererea: seria țintă,<br/>domeniul de săptămâni, bugetul"] --> L["Modelul draftului din cache"]
    L --> EN["Enumerare directă cu Peek"]
    EN --> D1{"Destule plasări<br/>fără conflicte noi?"}
    D1 -- da --> RK["Clasare: conflicte hard, cost soft,<br/>persoane afectate, mutări, distanță"]
    D1 -- nu --> CH["Lanțuri de ejecție,<br/>adâncime 1, apoi 2"]
    CH --> MK["Marchează lanțurile care ating<br/>serii ale altei facultăți"]
    MK --> RK
    RK --> DV["Diversificare: primele 3 variante diferite"]
    DV --> D2{"Bugetul a expirat?"}
    D2 -- da --> PR["Întoarce variantele găsite, marcate parțiale"]
    D2 -- nu --> OK["Întoarce propunerile A, B, C<br/>cu efectele what-if"]
    EN -.->|"buget expirat"| PR
    CH -.->|"buget expirat"| PR
```

*Figura 6.7 — Activitatea micro-solverului pentru propunerile A/B/C.*

### 14.3 Harta de fezabilitate

Harta de fezabilitate colorează, pentru seria trasă, fiecare celulă (zi, oră de start) a grilei. Calculul este factorizat: costul pe profesori, grupe și profiluri nu depinde de sală, deci se calculează o singură dată pentru fiecare (zi, start, mască), iar sala se adaugă apoi. Pentru o serie tipică (6 zile × 8 ore × 2 măști × 20 de săli), rezultă aproximativ 46 000 de operații pe cuvinte, adică sub o milisecundă — cu două ordine de mărime sub buget. Bugetul este dominat de obținerea modelului și de serializarea răspunsului, nu de calcul.

Explicația „de ce nu aici” nu cere calcul suplimentar: evaluatorul știe, pentru fiecare unitate de cost, constrângerea, resursa și numărul de săptămâni, deci primii trei contributori ai unei celule roșii se obțin din aceleași citiri.

### 14.4 Execuția în API

Ca să încapă în bugete, micro-solverul rulează **în procesul API** pentru cererile interactive, cu trei măsuri:

- **model în memorie pentru fiecare versiune draft:** hărțile de ocupare ale versiunii, plus ocuparea externă, se construiesc o dată și se țin în cache, actualizate incremental la fiecare mutare din editor; o tragere nu reconstruiește nimic. Accesul este protejat de o blocare cititori–scriitor, în care cererile micro-solverului sunt cititori (folosesc doar `Peek`);
- **limită de concurență:** un semafor global și o limită per utilizator; cererile peste limită primesc răspunsul `429` sau sunt trimise pe coada `solver` a procesului de fundal;
- **execuție separată** de fluxul de tratare a cererilor HTTP, cu un token de anulare legat de buget; la expirarea bugetului se întoarce rezultatul parțial, marcat, nu o eroare.

Rezultatul unui *what-if* este determinist pentru aceeași stare (ordinea de enumerare este fixă), se salvează împreună cu propunerea și se **reverifică la aplicare**, pe starea curentă, fiindcă orarul s-ar fi putut schimba între timp. Micro-solverul nu modifică niciodată modelul. Reparările mari rulează același cod pe coada `solver` a procesului de fundal.

## 15. Replanificarea cu perturbare minimă

### 15.1 Problema

Când un orar publicat trebuie regenerat parțial în timpul semestrului — un profesor indisponibil o lună, o sală scoasă din uz, o grupă nouă ([R-20](02-cerinte.md)) —, motorul rulează în **modul de replanificare**, nu de generare. Problema este cea de **perturbare minimă**: dată o soluție și o problemă modificată, se caută o soluție nouă, fezabilă, cât mai apropiată de cea veche [Müller et al., 2005], reparând fiecare violare în cea mai mică vecinătate posibilă [Phillips et al., 2017]. Stabilitatea primează asupra calității soft: studenții și profesorii au deja orarul, iar un orar modificat substanțial este evitat chiar dacă ar fi mai bun.

### 15.2 Distanța față de versiunea publicată

Distanța gradată a unei serii față de plasarea ei de bază $x^0_s$ este

$$
\Delta(x_s, x^0_s) = c_{\mathrm{zi}}\,[d_s \ne d^0_s] + c_{\mathrm{oră}}\,[d_s = d^0_s \wedge t_s \ne t^0_s] + c_{\mathrm{sală}}\,[r_s \ne r^0_s] + c_{\mathrm{mască}}\,[m_s \ne m^0_s],
$$

cu $c_{\mathrm{sală}} < c_{\mathrm{oră}} < c_{\mathrm{zi}}$ (implicit 1, 3 și 5; $c_{\mathrm{mască}} = 4$). Perturbarea totală este $p(x) = \sum_s \omega_s\, \Delta(x_s, x^0_s)$, cu $\omega_s = 2$ pentru seriile deja comunicate studenților și 1 altfel. Ordinea costurilor exprimă ce înseamnă „puțin schimbat” pentru un student: o altă sală la aceeași oră deranjează mai puțin decât o altă oră, iar aceasta mai puțin decât o altă zi.

### 15.3 Cele trei mecanisme

Trei mecanisme transformă algoritmul memetic într-un replanificator:

- **Scorul** devine $(h, p, s)$ (§7.1): după fezabilitate, criteriul următor este stabilitatea, nu penalizările soft obișnuite.
- **Pornirea la cald:** populația inițială este versiunea publicată, reparată constructiv acolo unde a devenit infezabilă, plus copii ale ei cu 2–5 % din genele vecinătății reamplasate; injectarea soluțiilor anterioare scade timpul până la o soluție bună [Louis, 2004].
- **Blocarea automată:** seriile din afara unei vecinătăți $U$ a violărilor — seriile în conflict, cele care ating o resursă modificată și vecinii lor până la o rază $z$ în graful de conflicte — se blochează, iar raza crește doar dacă în bugetul alocat nu s-a găsit o soluție fezabilă. Secretariatul poate debloca manual serii suplimentare înaintea unei noi rulări.

Orizontul $\Theta$ (§3.2) restrânge totul la săptămânile de la **săptămâna de aplicare** (`effective_from_week`) încolo, deci ocurențele deja ținute nu se rescriu.

```text
funcție Replanifică(instantaneu, x⁰, săptămânaDeAplicare, configurație)
  Θ ← săptămânile de la săptămânaDeAplicare la N_W
  V ← seriile cu contribuție hard nenulă în x⁰               // conflictele noi
  A ← V ∪ seriile care ating o resursă modificată
  pentru raza z ← 1 până la z_max execută
      U ← A ∪ vecinii lui A până la distanța z în graful de conflicte
      blochează toate seriile din afara lui U (cele neblocate manual)
      x̂ ← reparare constructivă a seriilor din V, pornind de la x⁰
      populația ← { x̂ } ∪ copii ale lui x̂ cu 2–5 % din U reamplasat
      rezultat ← RuleazăRulare(...) cu scorul (h, p, s) și bugetul împărțit pe raze
      dacă h(rezultat) = 0 atunci întrerupe
  raportează seriile mutate și schimbările de sală, de oră, de zi
  returnează rezultat
```

### 15.4 Invarianții și raportarea

Invarianții regimului sunt verificabili direct: genele din afara vecinătății $U$ rămân identice cu cele publicate (prin H7); ocurențele dinaintea săptămânii de aplicare nu sunt atinse (prin $\Theta$); în comparații, distanța față de versiunea publicată domină costurile soft (prin ordinea lexicografică). Diferența față de versiunea publicată se raportează explicit („N serii mutate, M schimbări de sală”), ca indicator de stabilitate. Reconcilierea între facultățile care replanifică concurent nu este treaba motorului: ea se face la publicare, prin aceeași schemă serializată ca la generare (vezi [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).

## 16. Complexitate și costuri estimate

Tabelul 6.12 rezumă complexitatea operațiilor motorului, împreună cu estimările de proiectare pentru o facultate medie ($n = 900$, durată medie de 20 de tick-uri, 5 resurse pe serie), pe un nucleu al mașinii de referință (8 vCPU dedicate). Estimările fixează așteptările, nu rezultatele.

*Tabelul 6.12 — Complexitatea și costul estimat al operațiilor.*

| Operație | Complexitate | Estimare |
|----------|--------------|---------:|
| operație pe măști (∧, ∨, ¬, popcount) | constantă | o instrucțiune |
| test de suprapunere a două plasări | constantă | câteva instrucțiuni |
| derivarea seriilor unei componente | $O(k + N_W)$ | neglijabil |
| adăugare sau eliminare pe o celulă | constantă (4 plane) | 4 operații |
| construcția stării unui individ | $O(n \bar\delta \bar\nu)$, plus profilurile | 50–100 µs |
| `Delta`, `Anulează`, `Peek` pentru o mutare simplă | $O(\delta_s \nu_s)$, plus profilurile atinse; independent de $n$ | 2–4 µs |
| crossover pe blocuri cu reinserție | $O(n \bar\delta \bar\nu)$, plus reinserția | 0,1–0,2 ms |
| LAHC pe un descendent ($k_{LS} = 200$) | $O(k_{LS} \cdot C_\Delta)$ | 0,4–0,8 ms |
| un descendent complet | dominat de LAHC | 0,6–1,1 ms |
| o generație ($\lambda = 16$) | — | 10–18 ms |
| alegerea și recompensarea banditului | $O(5)$ / constantă | neglijabil |
| migrare | $O(I \mu)$ pe epocă | neglijabil |
| preflight | liniar în serii și săli, pe fiecare săptămână | sub 1 s |
| hartă de fezabilitate | factorizată pe sală | sub 1 ms |
| memorie pe insulă | dominată de hărțile de ocupare | ≈ 22 MB |

Termenul dominant al unei epoci este căutarea locală, așa cum cere primul principiu de proiectare. Cu estimările din tabel, o insulă ar parcurge în 300 s între 17 000 și 31 000 de generații de câte 16 descendenți; scăzând căutarea pe elită, migrarea și inițializarea, estimarea prudentă este de peste 10 000 de generații pe insulă, adică peste 1,28 milioane de descendenți ($10\,000 \cdot 16 \cdot 8$) și în jur de $2{,}6 \cdot 10^8$ mutări evaluate pe cele 8 insule. Ținta de produs este cea din [N-01](02-cerinte.md): o generare completă pentru o facultate medie în cel mult 5 minute (percentila 95) pe 8 vCPU dedicate, cu 0 violări hard în cel puțin 95 % dintre rulări. Atingerea ei se verifică experimental, nu se deduce din estimări.

## 17. Trasabilitatea cerințelor

*Tabelul 6.13 — Cerințele tratate în capitol și secțiunile care le tratează.*

| Cerință | Conținut pe scurt | Secțiuni |
|---------|-------------------|----------|
| R-05, R-15 | ajustare manuală, reprogramări cu micro-solver | §8.4, §14 |
| R-07 | forța majoră | §6.3 |
| R-08, R-19 | corelarea între facultăți, profesorul comun | §5 |
| R-09, R-10, R-11 | recurența: pare/impare, module, combinații | §3 |
| R-12 | cromozomul: o genă pe serie | §4 |
| R-20 | ajustarea în timp a orarelor publicate | §15 |
| T-10 | algoritm memetic cu evaluare incrementală și insule | §8–§10 |
| T-11 | corespondența cu formatul ITC-2019 | §3.6 |
| N-01 | durata generării, progres vizibil | §12, §16 |
| N-02 | bugetele interactive | §14 |
| N-07 | mesaje în română și engleză | §13.3 |
| N-08 | reproductibilitatea | §11 |
