# 3. Stadiul cunoașterii

Capitolul prezintă ce se știe astăzi despre generarea automată a orarelor universitare și ce rezultă de aici pentru proiectarea motorului GENESIS 2.0. Pornește de la definiția problemei și de la formulările ei standard, trece în revistă familiile de metode de rezolvare (exacte, metaeuristici, hipereuristici), analizează în detaliu algoritmii genetici și limitele lor, hibridizarea memetică, paralelismul prin modelul cu insule și tehnicile de evaluare rapidă, apoi compară sistemele de orar existente și descrie metodologia acceptată de comunitate pentru evaluarea unui algoritm de orar. Ultima secțiune adună concluziile care fundamentează alegerile motorului: un algoritm genetic memetic cu evaluare incrementală, un scor lexicografic și un model paralel cu insule deterministe.

Capitolul are rol de fundamentare. Algoritmul însuși este descris în [Algoritmul de generare](06-algoritmul.md), parametrii și reglajele lui în [Parametri și reglaje](07-parametri-si-reglaje.md), iar protocolul prin care afirmațiile de mai jos se verifică pe datele universității pilot în [Testare și evaluare](13-testare-si-evaluare.md). Sursele sunt citate în formatul `[Autor, an]` sau `[Autor et al., an]`, iar lista lor completă se află în [Bibliografie](bibliografie.md).

## 1. Problema orarului universitar

### 1.1 Clasele de probleme de orar

O problemă de orar (*timetabling*) cere plasarea unor activități în timp și, de regulă, în spațiu, astfel încât resursele folosite simultan să nu intre în conflict, iar preferințele participanților să fie respectate cât mai bine. În educație, literatura distinge trei clase, a căror împărțire a rămas reperul domeniului [Schaerf, 1999; Burke și Petrovic, 2002; Ceschia et al., 2023]:

- **orarele școlare** (*school timetabling*) planifică săptămânal lecțiile unor clase de elevi cu componență fixă; fiecare lecție leagă o clasă de un profesor, iar orarul unei clase nu are voie să conțină suprapuneri și, de obicei, nici goluri [Post et al., 2014; Tan et al., 2021];
- **orarele de cursuri universitare** (*course timetabling*) plasează ședințele disciplinelor astfel încât disciplinele urmate de aceiași studenți să nu se suprapună, în sălile disponibile [Lewis, 2008; Chen et al., 2021];
- **orarele de examene** (*examination timetabling*) plasează examenele într-o sesiune astfel încât niciun student să nu aibă două examene simultan, iar examenele aceluiași student să fie cât mai distanțate [Qu et al., 2009].

În interiorul orarului de cursuri, literatura separă formulările după sursa conflictelor dintre discipline [McCollum et al., 2010; Ceschia et al., 2023]:

- **Orarul postînscriere** (*post-enrolment course timetabling*, PE-CTT): studenții se înscriu individual la discipline înainte de planificare, iar două evenimente sunt în conflict dacă au cel puțin un student comun.
- **Orarul bazat pe curriculum** (*curriculum-based course timetabling*, CB-CTT): conflictele rezultă din planurile de învățământ publicate; disciplinele aceluiași curriculum, adică ale aceleiași formații de studenți, nu se pot suprapune [Di Gaspero et al., 2007].
- **Orarul real cu repartizarea studenților**, consacrat de competiția internațională din 2019: combină plasarea în timp și în sală cu repartizarea studenților pe formații (*student sectioning*), pe un orizont de mai multe săptămâni [Müller et al., 2025].

```mermaid
flowchart TD
    ET["Orare educaționale"]
    SCH["Orare școlare<br/>clasă–profesor, săptămână-tip"]
    CRS["Orare de cursuri universitare"]
    EXM["Orare de examene"]
    PE["Postînscriere (PE-CTT)<br/>conflicte din înscrieri individuale"]
    CB["Bazat pe curriculum (CB-CTT)<br/>conflicte din planurile de învățământ"]
    RW["Orar real (ITC-2019)<br/>timp, sală, studenți, săptămâni"]
    GEN["Problema GENESIS 2.0<br/>curriculum + recurență pe săptămâni<br/>+ facultăți autonome + replanificare"]
    ET --> SCH
    ET --> CRS
    ET --> EXM
    CRS --> PE
    CRS --> CB
    CRS --> RW
    CB ==>|"modelul formațiilor"| GEN
    RW -.->|"modelul de timp"| GEN
```

*Figura 3.1 — Clasele de probleme de orar educaționale și locul problemei tratate de GENESIS 2.0. Săgeata groasă marchează formularea din care se preia modelul formațiilor, iar cea punctată pe cea din care se preia modelul de timp.*

### 1.2 Complexitatea

Dificultatea problemei a fost demonstrată formal de timpuriu. Problema de bază a orarului clasă–profesor devine NP-completă de îndată ce profesorii au indisponibilități [Even et al., 1976], iar proiectarea orarului (*timetable design*) figurează în catalogul clasic al problemelor NP-complete [Garey și Johnson, 1979]. Fără indisponibilități, aceeași problemă este polinomială, fiind echivalentă cu colorarea muchiilor unui multigraf bipartit [de Werra, 1985].

Legătura cu colorarea grafurilor explică intuitiv dificultatea. În **graful de conflicte** fiecare ședință este un nod, iar două ședințe care nu se pot suprapune (aceeași formație, același profesor) sunt unite printr-o muchie. O atribuire a intervalelor orare fără conflicte este exact o colorare proprie a acestui graf, intervalele jucând rolul culorilor; cum colorarea cu $k \ge 3$ culori este NP-completă, la fel este și găsirea unui orar fezabil [Garey și Johnson, 1979; Schaerf, 1999].

În problema tratată de GENESIS 2.0 apare o complicație suplimentară. Activitățile nu se repetă identic în fiecare săptămână: unele se țin la două săptămâni, altele doar într-un modul de șapte săptămâni. Două activități cu o resursă comună sunt în conflict numai dacă se țin și în cel puțin o săptămână comună; un laborator în săptămânile impare și altul în săptămânile pare, pentru aceeași grupă, pot ocupa același interval. Muchiile grafului de conflicte depind deci de alegerea săptămânilor, care este ea însăși o decizie a algoritmului. Graful nu se poate fixa înainte de rezolvare, ceea ce face dificilă aplicarea directă a euristicilor clasice de colorare și justifică evaluarea pe hărți de ocupare (secțiunea 6).

Din NP-completitudine decurg trei consecințe practice. Nu este de așteptat un algoritm care să găsească în timp polinomial un orar fezabil pentru orice instanță, deci metodele exacte sunt aplicabile doar pe instanțe mici sau cu resurse mari. Fezabilitatea poate eșua fie pentru că instanța nu are soluție, fie pentru că metoda nu a găsit-o în bugetul de timp, ceea ce cere un diagnostic înainte de generare: o mulțime de ședințe care se exclud reciproc două câte două cere tot atâtea intervale distincte, iar o grupă cu mai multe ore decât fereastra ei disponibilă este sigur infezabilă. În fine, atunci când infezabilitatea provine din date care nu se pot schimba, instituția are nevoie de un mecanism formal de excepție, pe care GENESIS 2.0 îl numește forță majoră (R-07).

### 1.3 Formulările standard și competițiile internaționale

Competițiile internaționale de orare (*International Timetabling Competition*, ITC) au fixat formulările standard ale domeniului și au făcut comparabile metodele publicate. Tabelul 3.1 le sintetizează.

*Tabelul 3.1 — Competițiile internaționale de orare.*

| Competiție | Formulare | Instanțe | Câștigător (metodă) |
|---|---|---|---|
| ITC-2002 | PE-CTT, o săptămână-tip cu 45 de intervale (5 zile × 9) | 20, artificiale, construite să admită cost zero | călire simulată în trei faze [Kostuch, 2005] |
| ITC-2007, secțiunea 1 | examene | 12, din universități britanice | solver bazat pe constrângeri cu căutare locală [Müller, 2009] |
| ITC-2007, secțiunea 2 | PE-CTT cu precedențe și indisponibilități | 24 | programare cu constrângeri + căutare locală [Cambazard et al., 2012] |
| ITC-2007, secțiunea 3 | CB-CTT | 21, de la Universitatea din Udine | solver bazat pe constrângeri cu căutare locală [Müller, 2009] |
| ITC-2011 | orare școlare, format XML generic XHSTT | instanțe din mai multe țări [Post et al., 2014] | — |
| ITC-2019 | orar real, cu săptămâni, timp de deplasare și repartizarea studenților | 30, din 10 universități | mateuristică bazată pe programare liniară în numere întregi [Mikkelsen și Holm, 2022] |
| ITC-2021 | orare sportive | artificiale, generate pe un spațiu de trăsături | — [Van Bulck și Goossens, 2023] |

Surse: [Rossi-Doria et al., 2003; McCollum et al., 2010; Ceschia et al., 2023; Müller et al., 2025].

**CB-CTT** a devenit, prin formatul extins `.ectt`, validatorul și arhiva de rezultate întreținute după competiție, limba comună a comunității [Bonutti et al., 2012; Bettinelli et al., 2015]. O instanță conține zilele și perioadele pe zi, disciplinele (cu profesor, număr de ședințe săptămânale, număr de studenți și număr minim de zile de răspândire), sălile cu capacitate, curricula și indisponibilitățile. Constrângerile soft sunt patru: depășirea capacității sălii, răspândirea sub numărul minim de zile, ședințele izolate în ziua unui curriculum și schimbările de sală ale aceleiași discipline.

**ITC-2019** a adus pentru prima dată date reale, exportate din sistemul UniTime al mai multor universități [Müller et al., 2018; Müller et al., 2025]. Structura este ierarhică: un curs are configurații alternative, o configurație are subpărți (prelegere, seminar, laborator), iar o subparte are clase. Pentru fiecare clasă se dau sălile admise și timpii admiși, fiecare cu o penalizare; un timp este format din zile (șir de biți pe zilele săptămânii), intervalul de start și lungimea în sloturi de 5 minute și **săptămânile** (șir de biți pe săptămânile semestrului). Două clase se suprapun dacă au o zi comună, o săptămână comună și intervale care se intersectează. Relațiile dintre clase sunt exprimate prin nouăsprezece tipuri de constrângeri de distribuție, obligatorii sau penalizate. Instanțele au între 13 și 21 de săptămâni; o facultate are în jur de 500 de clase, iar o universitate întreagă ajunge la circa 9 000.

Două observații ale organizatorilor ITC-2019 au importanță directă pentru GENESIS 2.0: competiția nu a avut limită de timp, iar abordarea câștigătoare a folosit până la 756 GB de memorie; metaeuristicile se descurcă bine la optimizare, dar mai greu la satisfacerea constrângerilor hard pe instanțele mari [Müller et al., 2025].

### 1.4 Locul problemei GENESIS 2.0

Problema tratată de GENESIS 2.0 este un orar de cursuri bazat pe curriculum. Studenții sunt repartizați înainte de planificare în formații stabile (an, serie, grupă, semigrupă), iar conflictele rezultă din apartenența la aceste formații, nu din înscrieri individuale. Față de CB-CTT, problema are trei extensii: modelul de timp lucrează pe săptămâni, ca în ITC-2019, pentru că activitățile nu se repetă uniform (R-09, R-10, R-11); planificarea este împărțită între facultăți care decid autonom, dar împart profesori și săli (R-06, R-08, R-19); orarul publicat se replanifică pe parcursul semestrului, cu cât mai puține schimbări (R-14, R-20). Tabelul 3.2 compară cele trei formulări.

*Tabelul 3.2 — CB-CTT, ITC-2019 și problema GENESIS 2.0.*

| Dimensiune | CB-CTT | ITC-2019 | GENESIS 2.0 |
|---|---|---|---|
| Sursa conflictelor | curricula | studenți individuali, cu repartizare | formații fixe |
| Modelul de timp | zile × perioade, o săptămână-tip | zile × sloturi de 5 min × săptămâni | zile × diviziuni de 5 min × săptămâni |
| Recurența | identică în fiecare săptămână | șir de biți pe fiecare timp admis | mască de săptămâni pe fiecare serie de întâlniri |
| Durata activităților | o perioadă | variabilă | variabilă |
| Sălile | capacitate | capacitate, indisponibilități, timp de deplasare | capacitate, tip, dotări, clădire, politică de rezervare |
| Unitățile de decizie | una | una; instanța se rezolvă monolitic | mai multe facultăți autonome, cu resurse partajate |
| Ocuparea externă | — | doar prin clase fixate | orarele publicate ale celorlalte facultăți (hard) și ciornele lor (soft) |
| Replanificarea | — | — | perturbare minimă față de orarul publicat |
| Funcția obiectiv | sumă ponderată | sumă ponderată | lexicografică: hard, apoi perturbare, apoi soft |

Comparația are o consecință metodologică: nicio formulare standard nu modelează problema în întregime. Evaluarea folosește, de aceea, instanțele reale ale universității pilot pentru problema completă, iar ITC-2019 și CB-CTT pentru comparabilitatea cu literatura, pe subproblemele comune (secțiunea 8). Pentru a face posibilă această comparație, platforma exportă și importă probleme în formatul ITC-2019 și importă instanțe `.ectt` (T-11).

## 2. Metodele de rezolvare

Figura 3.2 prezintă taxonomia folosită în restul capitolului. Metodele exacte garantează optimalitatea, dar cu cost exponențial în cel mai rău caz; metaeuristicile renunță la garanție în schimbul unor soluții bune în timp limitat și se împart în metode pe traiectorie (o singură soluție curentă) și metode populaționale; hipereuristicile caută în spațiul euristicilor, nu direct în cel al soluțiilor. Hibridizarea, marcată cu linii punctate, este în problemele de orar regula, nu excepția.

```mermaid
flowchart TD
    R["Metode pentru orarul universitar"]
    R --> E["Metode exacte"]
    R --> M["Metaeuristici"]
    R --> H["Hipereuristici"]
    R --> X["Mateuristici și hibrizi exacți"]
    E --> E1["Programare liniară în numere întregi"]
    E --> E2["Programare cu constrângeri"]
    E --> E3["SAT, MaxSAT, SMT"]
    M --> T["Pe traiectorie"]
    M --> P["Populaționale"]
    T --> T1["Călire simulată"]
    T --> T2["Căutare tabu"]
    T --> T3["Late acceptance, great deluge"]
    T --> T4["ILS, VNS, ALNS"]
    P --> P1["Algoritmi genetici"]
    P --> P2["Algoritmi memetici"]
    P --> P3["Colonii de furnici"]
    P --> P4["Modele paralele: master–slave, insule, celular"]
    P1 -.->|"căutare locală pe descendenți"| P2
    T -.->|"rafinare"| P2
    H --> H1["De selecție"]
    H --> H2["De generare"]
    X --> X1["Fix-and-optimize"]
    X --> X2["Construcție prin constrângeri + căutare locală"]
    E1 -.-> X1
    E2 -.-> X2
```

*Figura 3.2 — Taxonomia metodelor de rezolvare a problemei orarului universitar.*

### 2.1 Metode exacte

Metodele exacte formulează orarul ca problemă de satisfacere sau de optimizare cu garanție de optimalitate: programare liniară în numere întregi (*integer linear programming*, ILP, sau *mixed-integer programming*, MIP), programare cu constrângeri (*constraint programming*, CP) și codificări în logică propozițională (SAT, MaxSAT) sau în teorii mai bogate (*satisfiability modulo theories*, SMT). Avantajul comun este că produc și margini inferioare, deci pot certifica distanța față de optim; dezavantajul comun este creșterea abruptă a memoriei și a timpului cu dimensiunea instanței.

**Programarea în numere întregi.** Formularea clasică folosește variabile binare care indică dacă un eveniment ocupă un interval și o sală. Formularea MIP bazată pe graf pentru ITC-2019 ajunge, pe cea mai mare instanță a competiției, la ordinul zecilor de milioane de variabile [Holm et al., 2022]. Pe această formulare s-a construit mateuristica paralelizată care a câștigat ITC-2019: două metode de soluții inițiale, o fază *fix-and-optimize* care reoptimizează succesiv subprobleme, un MIP complet pentru margini inferioare și partajarea soluțiilor între fire [Mikkelsen și Holm, 2022]; locul al doilea a revenit tot unei abordări MIP [Rappos et al., 2022]. Pe CB-CTT, aproape toate instanțele au fost rezolvate la optim prin metode exacte și de descompunere, dar cu timpi mult peste limita competiției [Ceschia et al., 2023]. ILP-ul este competitiv în replanificare, unde instanța efectivă este mică: o violare apărută după schimbări se repară în cea mai mică vecinătate posibilă a orarului existent [Phillips et al., 2017], iar schimbările de personal de ultim moment se tratează printr-un model care penalizează fiecare modificare, rezolvat în câteva secunde pentru un departament [Kotas et al., 2020].

**Programarea cu constrângeri.** CP-ul pur este rar folosit ca metodă de optimizare a orarelor, dar apare constant ca motor de fezabilitate în hibrizi. Cel mai influent solver bazat pe constrângeri din domeniu folosește căutarea înainte iterativă (*iterative forward search*): construiește soluția variabilă cu variabilă și, la conflict, anulează atribuirea variabilelor conflictuale în loc să revină în arbore, cu alegerea valorilor ghidată de statistici ale conflictelor; faza de optimizare continuă cu urcarea pe pantă și cu *great deluge*. Solverul a câștigat două dintre cele trei secțiuni ale ITC-2007 [Müller, 2009] și susține totodată rezolvarea problemei de perturbare minimă [Müller et al., 2005] și orarul interactiv [Müller și Barták, 2001]. Pentru orarele școlare, explicațiile produse de CP pot arăta de ce o problemă este supraconstrânsă, prezentarea lor către utilizator rămânând o problemă deschisă [Cambazard et al., 2005].

**SAT, MaxSAT și SMT.** Formulările booleene au fost aplicate și pe CB-CTT [Asín Achá și Nieuwenhuis, 2014]. Pentru GENESIS 2.0 contează mai ales reprezentarea pe care o impun: orarele școlare se pot modela integral cu vectori de biți, cu constrângerile exprimate prin operații logice și deplasări, iar cardinalitățile se calculează cu instrucțiunea hardware de numărare a biților (*popcount*) [Demirović și Musliu, 2017]. Este precedentul cel mai apropiat de masca de săptămâni pe 64 de biți a platformei, cu diferența că acolo vectorul indexează intervalele unei săptămâni-tip, nu săptămânile semestrului.

**Limite pentru GENESIS 2.0.** Metodele exacte au trei limite practice în contextul platformei: depind, pentru instanțe mari, de un solver comercial și de memorie de ordinul sutelor de gigaocteți; nu oferă un răspuns în sute de milisecunde la o modificare punctuală (N-02) decât pe subprobleme foarte mici; iar ocuparea externă se schimbă pe măsură ce facultățile publică, deci modelul ar trebui reconstruit frecvent. Ele rămân utile în două roluri: margini inferioare pe instanțe mici, pentru a măsura distanța față de optim a motorului euristic, și sursă de inspirație pentru reparările minime ale replanificării.

### 2.2 Metaeuristici pe traiectorie

Metaeuristicile pe traiectorie mențin o singură soluție curentă și o modifică prin mutări dintr-o **vecinătate**, cu o regulă de acceptare care permite, controlat, și deteriorări, pentru a ieși din optimele locale. În problemele de orar ele dețin cele mai multe rezultate de vârf obținute sub limită de timp, iar calitatea lor depinde decisiv de două alegeri: structura vecinătății și calibrarea regulii de acceptare.

**Călirea simulată** (*simulated annealing*, SA) acceptă o deteriorare $\Delta > 0$ cu probabilitatea $e^{-\Delta/T}$, temperatura $T$ scăzând după un program de răcire [Kirkpatrick et al., 1983]. Aplicarea la orare este timpurie [Abramson, 1991], iar pe examene s-a arătat că alegerea vecinătății este decizia cea mai importantă și că vecinătățile bazate pe lanțuri Kempe sunt cele mai eficiente [Thompson și Dowsland, 1996; Thompson și Dowsland, 1998]. Câștigătorul ITC-2002 a fost un SA în trei faze: construcție, fezabilitate, optimizarea constrângerilor soft [Kostuch, 2005]. Rezultatele recente arată că un SA bine reglat rămâne la nivelul celor mai bune rezultate cunoscute: pe CB-CTT, cu vecinătăți de mutare și de schimb și cu parametri preziși din trăsăturile instanței [Bellio et al., 2016]; pe PE-CTT, cu reîncălzire și învățare [Goh et al., 2017; Goh et al., 2019]; pe ITC-2019, în două faze și cu penalizare graduală a constrângerilor hard greu de satisfăcut, cu soluții fezabile pe toate instanțele [Sylejmani et al., 2023]. Cea mai recentă revizuire pe CB-CTT obține cel mai bun rang mediu într-un buget de 192 s, deși testul statistic Friedman nu găsește diferențe semnificative între cele mai bune metode [Ceschia et al., 2026]. Observația are greutate metodologică: la vârf, diferențele dintre metode sunt mici în raport cu variabilitatea dintre rulări.

**Căutarea tabu** (*tabu search*, TS) alege la fiecare pas cea mai bună mutare nerestricționată și interzice temporar inversarea mutărilor recente [Glover, 1986]. Pe CB-CTT, un tabu adaptiv în trei faze, cu vecinătate de lanțuri Kempe duble, a depășit metodele de referință ale momentului [Lü și Hao, 2010]; pe PE-CTT, cele mai bune rezultate cunoscute provin dintr-o căutare tabu cu vecinătate compozită [Nagata, 2018] și din SA-urile amintite, toate rezultatele de vârf pe această formulare fiind obținute de căutări locale [Ceschia et al., 2023].

**Late acceptance și great deluge.** *Great deluge* (GD) acceptă orice soluție sub un „nivel” care coboară treptat [Dueck, 1993]; este componenta de optimizare a solverului câștigător din ITC-2007 [Müller, 2009] și a fost extinsă cu operatori evolutivi [Landa-Silva și Obit, 2009] sau cu un mecanism care stabilește rata de coborâre a nivelului [Abdullah et al., 2012]. *Late acceptance hill climbing* (LAHC) acceptă o mutare dacă soluția candidată nu este mai slabă decât cea de acum $L$ iterații [Burke și Bykov, 2017]. Autorii raportează o performanță medie mai bună decât SA și GD, mai ales pe instanțe mari, și subliniază că regula este **invariantă la scalarea funcției de cost**. Pentru GENESIS 2.0 această proprietate este decisivă: LAHC compară doar costuri între ele, deci se aplică direct unui scor lexicografic (hard, soft), pe care o temperatură de tip SA nu îl poate trata fără o agregare scalară.

**ILS, VNS și vecinătăți mari.** Căutarea locală iterată (*iterated local search*, ILS) alternează perturbări cu intensificări; cu SA ca intensificare, obține soluții fezabile pe 58 din 60 de instanțe „grele”, mai multe decât un algoritm genetic de grupare și decât un algoritm memetic [Song et al., 2018]. Căutarea în vecinătăți variabile (*variable neighborhood search*, VNS) schimbă sistematic vecinătatea la stagnare [Mladenović și Hansen, 1997]. Căutarea adaptivă în vecinătăți mari (*adaptive large neighborhood search*, ALNS) distruge și reconstruiește porțiuni ale soluției, cu operatori aleși după performanța recentă; integrată într-un cadru SA, a produs cinci noi rezultate de referință pe CB-CTT [Kiefer et al., 2017]. Un algoritm ale cărui faze se dimensionează automat după timpul disponibil [Lewis, 2012] ilustrează o proprietate utilă atunci când bugetul este fixat de utilizator.

Concluzia comparației sistematice a cinci metaeuristici cu aceeași reprezentare și aceeași căutare locală, fără un câștigător pe toate instanțele [Rossi-Doria et al., 2003], rămâne valabilă: la vârf, metoda contează mai puțin decât vecinătatea, evaluarea rapidă și reglarea. Metodele pe traiectorie au, pentru o platformă ca GENESIS 2.0, două limite: o singură traiectorie se paralelizează doar prin rulări independente și nu oferă diversitatea unei populații din care să se propună alternative. De aceea, motorul le folosește în două feluri: ca procedură de căutare locală în interiorul algoritmului memetic și ca termen de comparație obligatoriu, sub forma unui SA care rulează pe același evaluator.

### 2.3 Hipereuristici și selecția adaptivă a operatorilor

O **hipereuristică** selectează sau generează euristici de nivel jos, căutând în spațiul euristicilor și nu direct în cel al soluțiilor [Burke et al., 2013]. Primul exemplu pe orare este o hipereuristică tabu în care euristicile concurează prin scoruri de tip învățare prin întărire [Burke et al., 2003]. Cadrul HyFlex separă strategia de nivel înalt de domeniu, expunând doar aplicarea euristicilor și valoarea obiectivului [Burke et al., 2011; Ochoa et al., 2012]; competiția construită pe el a fost câștigată de o hipereuristică cu selecție adaptivă și acceptare prin prag adaptiv [Mısır et al., 2012]. Un algoritm genetic poate fi el însuși strategia de nivel înalt [Pillay, 2012]; pe un liceu real, o hipereuristică de selecție cu GA obține 100 % rulări fezabile, față de 67 % pentru un GA clasic [Raghavjee și Pillay, 2015]. Sinteza despre orarele școlare temperează însă concluzia: hipereuristicile testate au rămas inferioare unui hibrid SA bine reglat [Tan et al., 2021]. Hipereuristicile aduc deci robustețe între instanțe diferite, nu calitate maximă pe o formulare fixă.

**Reglarea și controlul parametrilor.** Literatura distinge **reglarea** parametrilor înainte de rulare de **controlul** lor în timpul rulării, acesta din urmă determinist, adaptiv sau autoadaptiv [Eiben et al., 1999]. Pentru reglarea offline se folosesc configuratoare automate: curse iterate (irace) [López-Ibáñez et al., 2016], căutare locală în spațiul configurațiilor [Hutter et al., 2009] sau optimizare secvențială bazată pe modele [Hutter et al., 2011]; parametrii reglați descriu comportamentul algoritmului și trebuie raportați ca parte a metodei [Eiben și Smit, 2011].

**Selecția adaptivă a operatorilor** tratează alegerea mutației sau a vecinătății ca pe o problemă de **bandit cu mai multe brațe** (*multi-armed bandit*): fiecare operator este un braț, recompensa este îmbunătățirea produsă, iar strategia echilibrează exploatarea operatorului cel mai bun până acum cu explorarea celorlalți. Regula UCB (*upper confidence bound*) alege brațul cu cea mai mare valoare $\bar r_i + c\sqrt{\ln N / n_i}$, unde $\bar r_i$ este recompensa medie a operatorului $i$, $n_i$ numărul de aplicări și $N$ numărul total de alegeri [Auer et al., 2002]. O variantă dinamică repornește statisticile la schimbarea de regim a căutării [Da Costa et al., 2008]. Ideea apare, sub alte nume, chiar în metodele câștigătoare pe orare: ALNS-ul adaptează probabilitățile operatorilor după performanță [Kiefer et al., 2017], iar algoritmul memetic cu cele mai bune rezultate pe CB-CTT selectează vecinătățile după succesul istoric [Abdullah și Turabieh, 2012].

Pentru GENESIS 2.0, concluzia este că o hipereuristică completă nu se justifică, deoarece instanțele aparțin unei singure formulări, dar mecanismul ei central, selecția adaptivă a operatorilor printr-un bandit, se aplică direct celor câteva mutații specifice ale motorului (secțiunea 9).

## 3. Algoritmii genetici pe orare

### 3.1 Principiu și primele aplicații

Un algoritm genetic (*genetic algorithm*, GA) menține o **populație** de soluții candidate, codificate ca **cromozomi**, și o face să evolueze prin selecție favorabilă indivizilor buni, recombinare (*crossover*) și mutație; descendenții înlocuiesc total sau parțial populația [Holland, 1975; Goldberg, 1989]. Variantele se disting prin schema de înlocuire (generațională sau *steady-state*, în care doar câțiva descendenți intră la fiecare pas), prin presiunea de selecție (turneu, rang, ruletă) [Goldberg și Deb, 1991] și prin modul de tratare a constrângerilor.

În problemele de orar, GA-urile apar devreme: un GA cu reprezentare matricială profesori × ore pentru un liceu [Colorni et al., 1991], comparat ulterior, în variantă cu căutare locală, cu SA și cu căutarea tabu [Colorni et al., 1998]; un GA rapid pentru examene [Corne et al., 1994]; un prototip universitar pentru examene [Burke et al., 1994] și o încercare de orar pentru o universitate întreagă cu un algoritm evolutiv [Paechter et al., 1998]. Sintezele dedicate GA-urilor pentru orarele universitare [Flores Pichardo, 2011; Jat, 2012] și studiile ulterioare oferă astăzi o imagine clară asupra a ceea ce funcționează și ce nu.

### 3.2 Reprezentări

Tabelul 3.3 compară cele patru familii de codificări întâlnite.

*Tabelul 3.3 — Reprezentări ale soluției folosite de algoritmii genetici pentru orare.*

| Codificare | Gena | Avantaje | Limite raportate | Surse |
|---|---|---|---|---|
| Directă | eveniment → (interval, sală) | simplă, mutații locale, blocări naturale | multe conflicte; eșecuri pe instanțe moderat constrânse | [Corne et al., 1994; Ross et al., 1998; Yang și Jat, 2011] |
| Matricială | celula (resursă, interval) → eveniment | o dimensiune fără conflicte prin construcție | cealaltă dimensiune rămâne de verificat | [Colorni et al., 1998; Abdelhalim și El Khayat, 2016] |
| Indirectă (permutare + decodor) | ordinea de plasare | fezabilitate garantată de decodor | peisaj de căutare plat, evaluare costisitoare | [Paechter et al., 1998; Aickelin și Dowsland, 2004] |
| De grupare | interval = grup de evenimente | păstrează blocurile fără conflicte | recombinare distructivă pe instanțe mari | [Lewis și Paechter, 2005; Lewis și Paechter, 2007] |

Codificarea directă cu gene independente generează multe conflicte: GA-urile cu această codificare rezolvă problemele slab și puternic constrânse, dar eșuează eratic pe cele moderat constrânse, unde chiar o colorare euristică simplă după gradul de saturație [Brélaz, 1979] este competitivă [Ross et al., 1998]. Cele mai bune rezultate ale GA-urilor pe PE-CTT le-a obținut însă tot codificarea directă, cu o modificare esențială: **domeniul de valori al fiecărei gene este restrâns prin construcție** la intervalele permise și la sălile potrivite, iar alocarea sălilor este delegată unui algoritm de cuplaj [Jat și Yang, 2011; Yang și Jat, 2011]. Gena motorului GENESIS 2.0 (zi, moment de start, sală, variantă de mască de săptămâni), extrasă dintr-un domeniu precalculat, aparține acestei familii.

### 3.3 Operatori

Operatorii de recombinare competitivi pe orare sunt **structurali**: pe rânduri, preluând din fiecare părinte resursele cu cel mai bun cost local [Colorni et al., 1998]; pe intervale, cu reatribuirea sălilor prin cuplaj [Yang și Jat, 2011]; pe zile, cu eliminarea ulterioară a duplicatelor [Leite et al., 2012]; la nivel de genă, preluând pentru fiecare eveniment alocarea din părintele cu penalizarea locală mai mică [Jat și Yang, 2011]; sau euristici, construind copilul din plasările ambilor părinți [Burke et al., 1996]. Recombinarea de grupare injectează intervale întregi, elimină duplicatele și reinserează evenimentele rămase cu o euristică de construcție [Lewis și Paechter, 2007]. Recombinarea uniformă apare cu rezultate bune doar urmată de căutare locală intensivă pe fiecare descendent [Jat și Yang, 2008]; singură, ca și recombinarea cu $n$ puncte pe vectorul de gene, nu are rezultate competitive raportate în literatura recentă.

Mutațiile eficiente sunt **direcționate pe conflicte**: mutarea unui eveniment, schimbul a două, permutarea a trei. Pentru rata de mutație, recomandarea clasică $1/L$ (cu $L$ lungimea cromozomului) este optimă pe peisaje simple, dar suboptimă pe peisaje cu „salturi”, unde distribuțiile de rate cu coadă grea dau rezultate mult mai bune [Doerr et al., 2017]; situația este frecventă pe orare, unde fezabilitatea cere adesea mutarea coordonată a două-trei evenimente. GA-urile cu rezultate pe instanțele publice folosesc înlocuire *steady-state*, populații de ordinul a 50 de indivizi și turneu de 2 [Jat și Yang, 2008; Yang și Jat, 2011]; regula empirică a unei populații proporționale cu lungimea cromozomului [Alander, 1992] nu este realistă pentru cromozomi cu mii de gene. Inițializarea euristică (cel mai constrâns întâi) ridică substanțial calitatea inițială, dar omogenizează populația [Burke et al., 1998]. Criteriile de oprire folosite în practică sunt stagnarea și bugetul de timp [Ghoreishi et al., 2017].

### 3.4 Tratarea constrângerilor

Constrângerile **hard** (obligatorii: fără suprapuneri de formație, profesor sau sală, capacitate, disponibilitate) și **soft** (preferințe: ferestre, echilibrul zilelor, preferințele profesorilor) trebuie combinate într-un criteriu de selecție. Tabelul 3.4 compară strategiile.

*Tabelul 3.4 — Strategii de tratare a constrângerilor în algoritmii evolutivi pentru orare.*

| Strategie | Principiu | Avantaje | Limite | Surse |
|---|---|---|---|---|
| Penalizare statică | $f = W \cdot h + s$ | simplă | calibrare fragilă; platouri | [Runarsson și Yao, 2000; Coello Coello, 2002] |
| Reguli de fezabilitate (lexicografic) | perechea $(h, s)$ comparată ordonat | fără parametri; nu poate fi „trișată” | cere gradul violării, nu un indicator 0/1 | [Deb, 2000] |
| Clasare stocastică | comparare după obiectiv cu o probabilitate fixată | explorează regiunea infezabilă | un parametru suplimentar | [Runarsson și Yao, 2000] |
| Reparare / căutare locală | operator urmat de corectare | fezabilitate rapidă | cost de evaluare | [Burke et al., 1996; Jat și Yang, 2008] |
| Decodor | genotip indirect → orar fezabil | fezabilitate garantată | spațiu restrâns de decodor | [Paechter et al., 1998; Aickelin și Dowsland, 2004] |
| Domenii prin construcție | doar valori permise | elimină constrângerile unare | nu acoperă constrângerile între evenimente | [Jat și Yang, 2011; Lewis și Paechter, 2007] |
| Ponderi adaptive | ponderile se modifică în rulare | ghidaj spre constrângerile blocate | pot fi „trișate” dacă intră în selecție | [Eiben et al., 1999] |
| Respingerea infezabililor | descendenții infezabili sunt eliminați | trivială | cea mai slabă în spații puternic constrânse | [Coello Coello, 2002] |

**Penalizarea ponderată statică**, în care violările hard intră în funcția de adecvare (*fitness*) înmulțite cu o constantă mare, este cea mai răspândită, dar echilibrul este greu de calibrat: un factor prea mic lasă căutarea să rătăcească în regiunea infezabilă, unul prea mare o împinge prematur în regiunea fezabilă și o împiedică să traverseze zone infezabile dintre optime disjuncte [Runarsson și Yao, 2000; Coello Coello, 2002]. Penalizările trebuie să reflecte distanța până la fezabilitate, nu doar numărul de constrângeri violate [Michalewicz și Schoenauer, 1996]. **Regulile de fezabilitate** elimină ponderile: o soluție fezabilă bate una infezabilă, două fezabile se compară după obiectiv, două infezabile după mărimea violării [Deb, 2000]. Comparația este lexicografică și echivalentă cu „distanța până la fezabilitate” prin care ITC-2007 clasa soluțiile [McCollum et al., 2010]. **Ponderile adaptive** au un risc specific: evoluția poate scădea ponderile în loc să satisfacă constrângerile [Eiben et al., 1999]; ponderile configurate de utilizator rămân însă utile pentru constrângerile soft, ca instrument de ajustare a priorităților [Beligiannis et al., 2008]. Sinteza metaeuristicilor pentru orare împarte, după acest criteriu, metodele în metode cu o singură etapă (sumă ponderată), cu două etape (întâi fezabilitate, apoi soft) și metode care relaxează temporar constrângerile [Lewis, 2008].

### 3.5 Limitele algoritmului genetic pur

Trei rezultate empirice delimitează locul GA-ului pur pe orare:

1. **Codificarea directă eșuează pe instanțe moderat constrânse**, unde euristici simple de colorare sunt competitive [Ross et al., 1998].
2. **Avantajul nu vine din schema populațională în sine.** La reprezentare și căutare locală identice, nicio metaeuristică nu este cea mai bună pe toate instanțele [Rossi-Doria et al., 2003].
3. **Pe instanțe mari, recombinarea devine o macromutație distructivă.** Pe 20 de instanțe mari, un GA de grupare obține o distanță medie până la fezabilitate de 81,0, față de 62,2 pentru o căutare euristică simplă fără populație, cu diferențe semnificative statistic pe toate seturile; beneficiul recombinării apare abia după aproximativ 500 s [Lewis și Paechter, 2007; Lewis, f.a.].

La acestea se adaugă constatarea din competiții: niciun algoritm genetic pur nu a câștigat vreuna dintre edițiile ITC pentru orare universitare; câștigătorii au fost SA, solvere bazate pe constrângeri cu căutare locală și mateuristici MIP (Tabelul 3.1). Formulările multiobiectiv au sens doar când există un criteriu necomensurabil cu penalizarea soft, cum sunt robustețea la perturbări [Akkan și Gülcü, 2018] sau echitatea între cadrele didactice [Mühlenthaler și Wanka, 2016], nu ca înlocuitor al sumei constrângerilor soft obișnuite.

Studiile de caz cu GA-uri în instituții reale confirmă tabloul (secțiunea 7.2): succesele documentate solid sunt hibride, iar GA-urile simple raportate ca fezabile privesc instanțe mici sau timpi de ordinul orelor.

## 4. Hibridizarea memetică

### 4.1 Principiu: lamarckian și baldwinian

Un **algoritm memetic** (*memetic algorithm*, MA) combină căutarea populațională cu o căutare locală aplicată indivizilor [Moscato, 1989]; taxonomia actuală a calculului memetic acoperă coordonarea mai multor căutări locale, adaptarea frecvenței lor și memele autoadaptive [Neri și Cotta, 2012]. Două variante se disting după soarta rezultatului căutării locale. În varianta **lamarckiană**, genotipul individului este rescris cu soluția îmbunătățită, deci progresul local se moștenește. În varianta **baldwiniană**, doar valoarea de adecvare este înlocuită cu cea a soluției îmbunătățite, iar genotipul rămâne neschimbat; populația păstrează mai multă diversitate, cu prețul unei convergențe mai lente [Whitley et al., 1994; Turney, 1996].

În problemele de orar, varianta lamarckiană este aproape universală în metodele competitive [Burke et al., 1996; Alkan și Özcan, 2003; Jat și Yang, 2008; Abdullah și Turabieh, 2012]. Sinteza despre proiectarea algoritmilor memetici pentru planificare și orare insistă asupra a trei lecții: căutarea locală trebuie să fie specifică problemei, echilibrul dintre intensificare și diversificare decide performanța, iar costul evaluării domină timpul de rulare [Burke și Landa Silva, 2005], ceea ce face evaluarea incrementală esențială în practică [Di Gaspero și Schaerf, 2003].

### 4.2 Vecinătăți: mutare, schimb, lanțuri Kempe și lanțuri de ejecție

Calitatea unui MA pentru orare este determinată de vecinătățile căutării locale:

- **Mutarea** unui eveniment în alt interval sau în altă sală și **schimbul** a două evenimente, de obicei de aceeași durată, sunt vecinătățile elementare [Jat și Yang, 2008; Bellio et al., 2016].
- **Lanțul Kempe** pornește de la două intervale și mută între ele componenta conexă a grafului de conflicte care conține un eveniment dat, astfel încât mutarea nu creează conflicte noi între evenimentele implicate [Thompson și Dowsland, 1996]. Este considerat vecinătatea cea mai eficientă [Thompson și Dowsland, 1998]; ierarhia vecinătăților (mutare simplă, potrivire maximă pentru săli, lanț Kempe, lanțuri duble și multiple) arată că fracția mutărilor care păstrează fezabilitatea crește de-a lungul ierarhiei, cu câștiguri marginale după lanțul Kempe simplu [Lewis și Thompson, 2015].
- **Lanțul de ejecție** mută un element care „ejectează” elementele cu care intră în conflict, reinserate la rândul lor [Glover, 1996]; generalizat la lanțuri polimorfe, în care pașii pot fi reparații de tipuri diferite, el servește la repararea locală a orarelor școlare [Kingston, 2016]. O colonie de furnici pentru orare pierde semnificativ din calitate fără lanțuri de ejecție [Nothegger et al., 2012], ceea ce confirmă indirect importanța acestei vecinătăți.

### 4.3 Rezultate raportate

Tabelul 3.5 rezumă rezultatele principale.

*Tabelul 3.5 — Algoritmi memetici și hibrizi evolutivi pentru orare.*

| Lucrare | Instanțe | Căutare locală | Rezultat raportat |
|---|---|---|---|
| [Burke et al., 1996] | examene | urcare pe pantă după fiecare operator | MA superior GA-ului fără căutare locală |
| [Burke și Newall, 1999] | examene | MA pe grupuri de examene rezolvate succesiv | timp mult redus, calitate comparabilă sau mai bună |
| [Alkan și Özcan, 2003] | date reale | urcare pe pantă ierarhică, direcționată pe violări | fără căutare locală: nicio soluție fezabilă; cu ea: fezabil |
| [Jat și Yang, 2008] | 11 instanțe publice | două căutări locale, întâi hard, apoi soft | superior pe instanțele medii; eșec pe instanța mare |
| [Abdullah et al., 2007] | instanțe publice | mutație + căutare locală, fără recombinare | cele mai bune ale momentului, cu circa 10 h de calcul |
| [Abdullah și Turabieh, 2012] | CB-CTT | tabu la nivelul vecinătăților | codeținător al rezultatelor de referință sub limita competiției |
| [Landa-Silva și Obit, 2009] | instanțe publice | great deluge neliniar + mutație | rezultate foarte bune |
| [Song et al., 2018] (fără populație) | 60 de instanțe „grele” | ILS cu SA | 58/60 fezabile, peste un MA și un GA de grupare |

Testul contrafactual cel mai clar vine din date reale: fără căutare locală, niciuna dintre cele mai bune șapte combinații de operatori nu găsește o soluție fezabilă (rămân în jur de 38 de violări), în timp ce GA-ul cu urcare pe pantă direcționată pe violări (pe tip de constrângere, pe bloc de gene, pe genă) obține cele mai bune rezultate; tot acolo, interzicerea duplicatelor la înlocuire se dovedește cea mai eficientă măsură de diversitate [Alkan și Özcan, 2003]. Cel mai puternic rezultat al familiei aparține unui MA cu tabu în care descendenții sunt îmbunătățiți printr-un set de vecinătăți, cu o listă tabu care penalizează vecinătățile neproductive; potrivit sintezei din 2023, aproape toate cele mai bune rezultate pe CB-CTT obținute sub limita de timp a competiției provin din această metodă și din ALNS [Abdullah și Turabieh, 2012; Ceschia et al., 2023]. Hibrizii recenți confirmă tendința, cu dovezi mai slabe: un GA paralel cu căutare locală și reprezentare care nu violează constrângerile hard [Rezaeipanah et al., 2021]; pe examene, reglarea automată preferă căutarea locală intensivă, iar reprezentări diferite dau rezultate similare [Aslan, 2023]. În domenii adiacente, algoritmii genetici competitivi sunt tot hibrizi: planificarea asistentelor medicale [Aickelin și Dowsland, 2004], atelierul flexibil [Pezzella et al., 2008], ligile sportive [Schönberger et al., 2004], sălile de operație [Fei et al., 2010].

### 4.4 De ce forma memetică este forma competitivă a GA-ului

Literatura indică o concluzie convergentă, dar cu domeniu limitat. În forma memetică, cu căutare locală lamarckiană aplicată tuturor descendenților (nu doar elitei), cu vecinătăți specifice direcționate pe violări, cu inițializare constructivă și cu comparare lexicografică hard-înainte-de-soft, GA-urile au obținut rezultate de referință pe CB-CTT sub limita de timp a competiției [Abdullah și Turabieh, 2012; Ceschia et al., 2023]. Pe PE-CTT și pe ITC-2019, vârful îl dețin căutările locale și mateuristicile MIP.

Argumentul are și o parte incomodă, pe care proiectarea GENESIS 2.0 și-o asumă explicit: pe instanțele mari, o căutare locală bună fără populație este adesea la fel de bună sau mai bună [Lewis și Paechter, 2007; Song et al., 2018]. Valoarea adăugată a populației nu este deci calitatea în sine, ci **diversitatea, paralelismul natural și posibilitatea de a propune alternative distincte**. De aici decurg trei consecințe de proiectare:

- bugetul de timp trebuie dominat de căutarea locală, nu de recombinare;
- operatorii de mutație trebuie să fie și vecinătățile căutării locale, evaluați de același cod;
- contribuția reală a recombinării și a insulelor peste căutarea locală singură se măsoară prin ablație, nu se presupune (secțiunea 8.3).

## 5. Paralelismul și modelul cu insule

### 5.1 Modele de algoritmi evolutivi paraleli

Taxonomia clasică a algoritmilor genetici paraleli [Cantú-Paz și Goldberg, 2000; Cantú-Paz, 2001; Alba și Tomassini, 2002; Gong et al., 2015; Harada și Alba, 2021] distinge trei modele de bază:

- **Master–slave** (paralelism global): o singură populație, doar evaluarea se distribuie; semantica rămâne identică cu a GA-ului secvențial, iar eficiența este limitată de raportul dintre timpul de evaluare și cel de comunicare [Cantú-Paz, 2001].
- **Insule** (*coarse-grained*): mai multe subpopulații (deme) evoluează independent și schimbă periodic indivizi, după o topologie, un interval și o politică de migrare [Whitley et al., 1999; Luque și Alba, 2011].
- **Celular** (*fine-grained*): fiecare individ ocupă o celulă a unei grile toroidale și se recombină doar cu vecinii; difuzia lentă a genelor menține diversitatea [Tomassini, 2005].

```mermaid
flowchart LR
    subgraph MS["Master–slave"]
        direction TB
        M0["Master: selecție, recombinare, mutație"]
        W1["Evaluator 1"]
        W2["Evaluator 2"]
        W3["Evaluator k"]
        M0 -->|"indivizi"| W1
        M0 -->|"indivizi"| W2
        M0 -->|"indivizi"| W3
        W1 -.->|"cost"| M0
        W2 -.->|"cost"| M0
        W3 -.->|"cost"| M0
    end
    subgraph IS["Insule pe inel"]
        direction TB
        I1["Insula 1"] -->|"migranți"| I2["Insula 2"]
        I2 -->|"migranți"| I3["Insula 3"]
        I3 -->|"migranți"| I4["Insula 4"]
        I4 -->|"migranți"| I1
    end
    subgraph CE["Celular (grilă toroidală)"]
        direction TB
        C1["c11"] --- C2["c12"]
        C2 --- C3["c13"]
        C4["c21"] --- C5["c22"]
        C5 --- C6["c23"]
        C1 --- C4
        C2 --- C5
        C3 --- C6
    end
```

*Figura 3.3 — Modelele de paralelism ale algoritmilor evolutivi: evaluare distribuită, insule cu migrare pe inel și modelul celular.*

Insulele nu sunt doar o optimizare de viteză, ci **un alt algoritm**. Accelerarea unui algoritm paralel are sens doar împreună cu tipul ei: accelerarea „puternică” îl compară cu cel mai bun algoritm secvențial cunoscut, cea „slabă” cu el însuși; accelerarea supraliniară poate apărea chiar în comparația cu el însuși, din cauze de implementare sau fizice, de exemplu pentru că datele fiecărei insule încap în memoria *cache* a propriului nucleu [Alba, 2002]. Rezultatele teoretice arată că, la calitate țintă fixă, demele pot fi mai mici decât populația unică echivalentă, dar sub o dimensiune critică pierd blocurile constructive [Cantú-Paz și Goldberg, 2000]; că accelerarea posibilă crește cu densitatea topologiei, chiar și inelul oferind un câștig semnificativ [Lässig și Sudholt, 2014]; că rulările multiple izolate câștigă rar față de o singură rulare mare, migrarea fiind cea care aduce avantajul [Cantú-Paz și Goldberg, 2003]; și că insulele avantajează problemele parțial separabile [Whitley et al., 1999]. Orarul este, în mare măsură, o astfel de problemă: grupele și profesorii formează subprobleme slab cuplate.

### 5.2 Migrarea

Un studiu sistematic arată că **intervalul de migrare contează mult mai mult decât numărul de migranți**: intervalele foarte scurte omogenizează insulele, un singur migrant este adesea suficient, iar multe configurații de insule bat atât populația unică, cât și insulele complet izolate [Skolicki și De Jong, 2005]. Migrarea poate fi **sincronă**, cu toate insulele oprite la o barieră, sau **asincronă**; varianta asincronă dă în general timpi mai buni la aceeași calitate pe clustere [Alba și Troya, 2001], dar pierde reproductibilitatea. Tendințele recente sunt mutarea de pe clustere pe procesoare multinucleu, GPU și cloud, migrarea adaptivă și insulele eterogene [Alba et al., 2013; Harada și Alba, 2021].

### 5.3 Rezultate pe orare și pe GPU

Pentru orare, literatura este subțire, dar coerentă. Modelele cu insule asincrone ies mai ușor din optimele locale și reduc violările față de varianta cu o singură populație [Gozali et al., 2014; Gozali și Fujimura, 2018]; un model *coarse-grained* este raportat de circa două ori mai rapid decât paralelizarea operatorilor pe fire [Berisha et al., 2017]; la număr egal de evaluări, o variantă paralelă bine proiectată îmbunătățește calitatea pe ITC-2007 [Soria-Alcaraz et al., 2015]; o colonie de furnici cu căutare locală pe fiecare fir câștigă clar cu 4–8 fire față de 2 [Nothegger et al., 2012]. Nicio sursă nu oferă valori universale pentru parametri, iar câștigul principal raportat este **robustețea** (ieșirea din platourile cu violări hard reziduale), nu calitatea în sine.

Pe GPU, accelerările raportate sunt de până la 26× pe examene [Kolonias et al., 2014] și mari pe probleme cu evaluare regulată [Pospíchal et al., 2010; Jaroš, 2012], dar presupun populații de ordinul miilor, evaluare uniformă fără ramificații divergente și expertiză dedicată [Cheng și Gen, 2019]; în planificarea atelierelor domină modelele cu insule și master–slave, GPU-ul fiind folosit mai ales pentru evaluare [Luo și El Baz, 2018].

### 5.4 Determinism și reproductibilitate

Paralelismul ridică o problemă pe care literatura algoritmică o tratează rar, dar pe care un produs nu o poate ignora: aceeași rulare trebuie să poată fi repetată identic (N-08). Reproductibilitatea în calculul evolutiv cere publicarea codului, a semințelor generatorului de numere aleatoare (*seed*) și a configurației experimentale [López-Ibáñez et al., 2021]; pentru un algoritm paralel se adaugă cerința ca rezultatul să nu depindă de felul în care sistemul de operare planifică firele de execuție. De aici decurg trei condiții tehnice:

1. câte un generator pseudoaleator separat pentru fiecare insulă, însămânțat determinist din seedul rulării; generatorii din familia xoshiro sunt rapizi, au stare mică, iar funcțiile lor de salt dau fluxuri garantat disjuncte [Blackman și Vigna, 2021];
2. consumul de numere aleatoare doar în firul insulei, într-o ordine fixă;
3. migrarea sincronă, pe barieră.

Bibliotecile generale nu oferă aceste garanții: GeneticSharp, de exemplu, paralelizează operatorii colectând rezultatele într-o colecție concurentă neordonată și nu are model cu insule [Giacomelli, f.a.]. Tabelul 3.6 compară modelele din perspectiva unui server de calcul cu aproximativ 8 procesoare virtuale (vCPU), cum este cel vizat de cerința N-01.

*Tabelul 3.6 — Modelele de paralelism evaluate pentru un server de calcul cu aproximativ 8 vCPU.*

| Model | Efect asupra algoritmului | Diversitate | Determinism | Potrivire pentru GENESIS 2.0 |
|---|---|---|---|---|
| Master–slave | identic cu GA-ul secvențial | neschimbată | da, dacă evaluarea este pură | câștig mic când evaluarea este deja incrementală |
| Insule sincrone | alt algoritm; migrare pe barieră | ridicată, controlată de interval | da | **modelul ales**, cu insule logice fixe |
| Insule asincrone | timpi mai buni pe clustere | ridicată | nu | doar ca mod explicit nereproductibil |
| Celular | difuzie lentă, nișare naturală | foarte ridicată | da | cost de sincronizare mare pe puține fire |
| GPU | accelerare mare la populații uriașe | variabilă | dificil | nejustificat: evaluare neregulată, fără GPU pe server |

## 6. Evaluarea incrementală și scorul lexicografic

### 6.1 Evaluarea incrementală ca practică standard

Într-un GA canonic, fiecare individ este reevaluat integral la fiecare generație, iar o reparare „inteligentă” implementată naiv verifică perechile de evenimente, cu cost pătratic. Cadrele mature de căutare locală tratează problema ca rezolvată prin **evaluare incrementală** (*delta evaluation*): costul unei mutări se calculează din diferența față de starea curentă, reevaluând doar constrângerile atinse de genele modificate. În EasyLocal++, fiecare componentă de cost are o variantă incrementală evaluată pentru o mutare [Di Gaspero și Schaerf, 2003], abstracție pe care retrospectiva de 25 de ani a cadrului o confirmă ca persistentă [Ceschia et al., 2024]. KHE menține costul soluției curente actualizat continuu printr-o rețea de monitoare atașate evenimentelor și resurselor [Kingston, 2025], ceea ce face posibile lanțurile de ejecție cu multe încercări pe secundă [Kingston, 2016]. Timefold calculează scorul incremental și numește viteza de evaluare a mutărilor metrica principală de performanță a unui model, câștigul incrementalității crescând cu dimensiunea problemei [Timefold BV, f.a.-d; Timefold BV, f.a.-e]. Accelerarea nu este un factor fix: se trece de la $O(n^2)$ pentru reevaluarea completă la $O(k)$ pe mutare, unde $k$ este numărul de constrângeri atinse, motiv pentru care nicio sursă nu raportează un factor universal.

### 6.2 Hărți de ocupare și vectori de biți

Structura de date care face posibilă evaluarea incrementală pe orare este **harta de ocupare** resursă × timp, întreținută la fiecare mutare. Reprezentarea pe biți are precedent direct: numărul de biți comuni ai doi vectori de ocupare, obținut cu *popcount*, este chiar costul constrângerilor de neconflict [Demirović și Musliu, 2017]. UniTime reprezintă recurența prin tipare de date calendaristice, cu tipuri pentru săptămânile alternante [UniTime, f.a.-a], iar formatul ITC-2019 codifică săptămânile unei clase ca șir de biți [Müller et al., 2018]. Două clase se suprapun dacă au o zi comună, o săptămână comună și intervale care se intersectează: aceeași regulă pe care GENESIS 2.0 o calculează ca intersecție a două măști de săptămâni pe 64 de biți, urmată de numărarea biților comuni. Corespondența dintre masca de săptămâni și atributul `weeks` din ITC-2019 este directă și păstrează suprapunerile, ceea ce face posibil exportul instanțelor platformei în formatul competiției.

### 6.3 Scoruri lexicografice și explicabilitate

Cadrele mature compară soluțiile **lexicografic**. Timefold definește scoruri pe niveluri (hard, soft; sau hard, mediu, soft), un punct hard dominând orice cantitate soft, iar soluția este fezabilă doar la nivel hard zero [Timefold BV, f.a.-d]. Documentația avertizează asupra „capcanei de scor”: o constrângere care penalizează identic situații diferite („lipsesc locuri” în loc de „lipsesc 12 locuri”) creează platouri pe care căutarea nu le poate traversa, remediul fiind exprimarea **gradului** violării [Timefold BV, f.a.-e]. Această practică industrială și regulile de fezabilitate din calculul evolutiv [Deb, 2000] converg spre același comparator.

Un efect secundar valoros al evaluatorului incremental este **explicabilitatea**: analiza scorului pe constrângere și pe entitate, cu justificări și diferențe între două analize [Timefold BV, f.a.-g], prezentată de sus în jos (impactul fiecărei constrângeri) și de jos în sus (hartă termică a entităților implicate) [Timefold BV, f.a.-h]. Revizuirea sistematică a metodelor de vizualizare pentru orare găsește tabele, grafuri de conflicte și coordonate paralele, dar nu hărți termice [Alencar et al., 2019]; practica industrială este aici înaintea celei academice. Tabelul 3.7 rezumă tehnicile.

*Tabelul 3.7 — Tehnici de evaluare rapidă.*

| Tehnică | Cost pe evaluare | Unde este folosită | Observații |
|---|---|---|---|
| Reevaluare completă cu verificare pe perechi | $O(n^2)$ | GA-ul canonic | referință; nu scalează |
| Hartă de ocupare reconstruită pentru fiecare individ | $O(n)$ | metaeuristici cu matrice precalculate [Lewis și Thompson, 2015] | liniară în numărul de evenimente |
| Evaluare incrementală a unei mutări | $O(k)$, $k \ll n$ | EasyLocal++, Timefold | câștig crescător cu dimensiunea |
| Rețea de monitoare | $O(k)$ amortizat | KHE [Kingston, 2025] | susține lanțuri de ejecție rapide |
| Vectori de biți + intersecție + *popcount* | constant pe cuvânt de 64 de biți | [Demirović și Musliu, 2017]; formatul ITC-2019 | severitatea = numărul de biți comuni |
| Scor lexicografic pe niveluri | constant la comparare | Timefold; [Deb, 2000] | cere gradul violării |

### 6.4 Replanificarea și perturbarea minimă

Un orar publicat nu rămâne neschimbat: un profesor devine indisponibil, o sală iese din uz, apare o zi liberă (R-14, R-20). Problema devine una de **replanificare**: orarul trebuie reparat, iar soluția nouă trebuie să fie cât mai apropiată de cea veche. Literatura o formalizează ca **problemă de perturbare minimă** (*minimal perturbation problem*): dată o soluție inițială și o problemă modificată, se caută o soluție fezabilă a problemei noi care minimizează distanța față de cea inițială [Müller et al., 2005; Rudová et al., 2011]. Variantele exacte reduc numărul de evenimente mutate [Phillips et al., 2017; Kotas et al., 2020], iar abordarea proactivă construiește de la început orare robuste la perturbări [Akkan și Gülcü, 2018]. Sistemele interactive răspund la întrebarea punctuală „unde pot muta această ședință fără să stric nimic?” printr-o căutare locală de adâncime mică, cu un mod *what-if* în care efectul mutării se arată înainte de aplicare [Müller și Barták, 2001; UniTime, f.a.-b], iar repararea prin lanțuri de ejecție păstrează restul orarului neschimbat [Kingston, 2016]. În GENESIS 2.0, perturbarea devine al doilea nivel al scorului lexicografic în modul de replanificare (hard, apoi perturbare, apoi soft), iar întrebarea punctuală este rolul micro-solverului (R-15, N-02).

## 7. Implementări reale

### 7.1 Sisteme software de orar

Sistemele de orar cu utilizare reală se împart în solvere generice cu model de date bogat și reparare interactivă, aplicații dedicate și produse comerciale ale căror algoritmi nu sunt divulgați.

**UniTime** este sistemul universitar deschis de referință; motorul său combină căutarea înainte iterativă, statisticile de conflict, urcarea pe pantă și *great deluge* [Müller, 2009; UniTime, f.a.-c]. La universitatea Purdue, problema este împărțită în probleme centrale (săli mari, partajate) și departamentale, fiecare rezolvată separat de propriul responsabil, care își angajează soluția; soluțiile deja angajate ale celorlalte sunt tratate drept constrângeri fixe [Murray et al., 2007; Rudová et al., 2011]. Recurența este exprimată prin tipare de date [UniTime, f.a.-a], replanificarea prin problema de perturbare minimă [Müller et al., 2005], iar repararea interactivă printr-un ecran de sugestii cu limită de timp de câteva secunde, un tabel al conflictelor care numește constrângerea responsabilă și aplicare doar la confirmare [UniTime, f.a.-b]. Coordonarea dintre departamente rămâne însă secvențială; în documentația consultată nu apare un flux formal de negociere a conflictelor între ele.

**Timefold Solver**, succesorul lui OptaPlanner [OptaPlanner (Apache KIE), f.a.], este o bibliotecă Java de optimizare cu faze de construcție și căutare locală (LAHC, tabu, SA, GD, coborâre în vecinătăți variabile), scoruri lexicografice pe niveluri și explicații pe constrângere; ediția Community este deschisă [Timefold BV, f.a.-a; Timefold BV, f.a.-b]. Orarul școlar apare doar ca exemplu demonstrativ simplificat [Timefold BV, f.a.-c; Timefold BV, f.a.-f], deci recurența, facultățile și fluxul de lucru rămân de modelat de utilizator.

**FET** este o aplicație liberă, documentată doar ca „algoritm euristic rapid”, cu orare complicate generate în 5–20 de minute și cele extrem de dificile în ore [Lalescu și Dirr, 2026; manpages.org, f.a.]. **KHE** este o bibliotecă pentru orare școlare bazată pe potriviri bipartite, lanțuri de ejecție polimorfe și monitoare de cost [Kingston, 2025]. **EasyLocal++** este un cadru pentru proiectarea algoritmilor de căutare locală, fără un model de orar [Di Gaspero și Schaerf, 2003; Ceschia et al., 2024]. Dintre produsele comerciale, Bullet Timetabler își descrie motorul doar ca „algoritmi exclusivi de optimizare combinatorie” [Bullet Solutions, f.a.-a; Bullet Solutions, f.a.-b]. Un sistem universitar mai vechi integrează orarul cursurilor cu înscrierea studenților într-un flux pe etape [Carter, 2001]. **Niciunul dintre aceste sisteme nu documentează un algoritm genetic ca motor principal.**

*Tabelul 3.8 — Comparația sistemelor existente pe criteriile relevante pentru GENESIS 2.0.*

| Sistem | Motor documentat | Mai multe facultăți, resurse partajate | Recurență pe săptămâni | Colaborare la conflicte | Replanificare, reparare | Deschidere | Web |
|---|---|---|---|---|---|---|---|
| UniTime | căutare înainte iterativă + statistici de conflict + HC + GD | da, secvențial: soluțiile angajate devin fixe | da, tipare de date | conflicte explicate; fără flux de negociere documentat | perturbare minimă; sugestii *what-if* | deschis | da |
| Timefold Solver | construcție + LAHC / tabu / SA / GD / VND | de modelat | de modelat | explicații pe constrângere | prin model | deschis (Community) | bibliotecă |
| FET | euristică nedetaliată | nedocumentat | nedocumentat | nu | nedocumentat | liber | nu (aplicație locală) |
| KHE | potriviri bipartite + lanțuri de ejecție | nu (licee) | nu | nu | reparare locală | deschis | bibliotecă |
| EasyLocal++ | cadru de căutare locală | — | — | — | — | cadru de cercetare | bibliotecă |
| Bullet Timetabler | nedivulgat | nedocumentat | nedocumentat | nedocumentat | nedocumentat | proprietar | nedocumentat |
| **GENESIS 2.0** | GA memetic cu evaluare incrementală | da, concurent: ocupare externă, registru de angajamente, publicare verificată | da, măști de săptămâni pe 64 de biți | threaduri de conflict, propuneri validate, forță majoră | micro-solver ≤ 300 ms; scor cu perturbare | deschis (MIT; documentația CC BY 4.0) | da |

### 7.2 Studii de caz cu algoritmi genetici în instituții

Studiile de caz cu GA-uri în instituții sunt numeroase, dar slab documentate cantitativ. Printre cele mai solide se numără un GA hibrid pentru laboratoare, folosit efectiv la o facultate de inginerie electrică și calculatoare [Bratković et al., 2009], și un algoritm evolutiv pentru licee italiene, cu prima soluție fezabilă după aproximativ 40 de minute și o soluție acceptată de consiliul școlii fără ajustări după 5,5 ore [Di Stefano și Tettamanzi, 2001]; la acestea se adaugă licee grecești [Beligiannis et al., 2008; Beligiannis et al., 2009]. Studiile recente raportează zero conflicte pe 634 de cursuri, dar cu circa cinci ore de calcul [Respati și Ramadhani, 2025]; o reducere de aproximativ 54 % a violărilor față de orarul manual cu un GA inițializat prin căutare tabu [Wong et al., 2022]; penalizări soft cu 56–66 % mai mici decât în orarul manual, dar doar 3 din 12 instanțe ITC-2007 rezolvate fără evenimente nealocate [Hamdan et al., 2026]; zero violări hard în câteva minute pe o facultate mică [Al-Fitouri et al., 2025]; orare fezabile în câteva ore față de săptămâni de lucru manual [Baltazary, 2014].

Trei constatări se desprind. Raportarea este slabă: puține lucrări dau simultan dimensiunea instanței, timpul de rulare și comparația cu orarul manual. Succesele raportate solid sunt hibride: GA cu căutare locală, cu inițializare metaeuristică sau cu operatori care păstrează fezabilitatea. Timpul de calcul rămâne problema nerezolvată a GA-urilor naive.

### 7.3 Orarul distribuit

O linie separată de lucrări tratează explicit orarul ca problemă distribuită. Problemele de orar distribuit (*distributed timetabling problems*) descriu unități organizaționale care își construiesc fiecare orarul propriului personal, sub constrângeri globale care le leagă; rețelele de constrângeri binare, cadrul obișnuit al satisfacerii distribuite a constrângerilor [Yokoo et al., 1998], exprimă greu constrângerile care implică mai mulți agenți, de aceea se introduce un agent central care coordonează căutarea [Meisels și Kaplansky, 2003]. Direcția continuă prin negociere între agenții de planificare [Kaplansky și Meisels, 2007], iar pentru orarul universitar a fost propusă arhitectura unui sistem multiagent, la nivel preliminar [Oprea, 2007].

GENESIS 2.0 face două alegeri diferite. Coordonarea nu este delegată unui agent central și nici unei negocieri automate: facultățile generează independent, fiecare pe propriul instantaneu al datelor (*snapshot*), cu ocuparea celorlalte facultăți ca ocupare externă, iar coerența globală este garantată de un invariant al bazei de date comune, verificat la publicare (vezi [Modelul de date](05-modelul-de-date.md) și [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)). Conflictele care rămân nu sunt negociate de agenți software, ci rezolvate printr-un flux uman cu propuneri validate automat, pentru că decizia asupra orarului unei facultăți aparține secretariatului ei.

### 7.4 Lecții de adopție

Critica clasică a domeniului este că cercetarea s-a concentrat pe instanțe de referință simplificate, în timp ce instituțiile au nevoie de modele de date complete, de fluxuri pe etape (planificare, construcție, publicare, modificări) și de acceptarea umană a rezultatului [McCollum, 2007]; competițiile ITC-2007 și ITC-2019 au fost, explicit, reacții la această critică. Chiar și modelul bazat pe curriculum se dovedește insuficient pe date reale, unde apar opționale și secțiuni alternative [Müller și Rudová, 2016]. Experiența practică arată că utilizatorii resping o regenerare care rearanjează tot orarul publicat, deci stabilitatea este o cerință de producție [Rudová et al., 2011], și că sistemul trebuie să răspundă la întrebări de tipul „dacă mut X, ce se strică?” [Kingston, 2016]. Preferințele cadrelor didactice trebuie limitate sau ponderate, altfel toți cer aceleași intervale; gradul de satisfacere a preferințelor pe cadru didactic este un indicator util de echitate [Mühlenthaler și Wanka, 2016]. În fine, secretariatele acceptă minute sau chiar ore de calcul pentru o generare completă, dar cer răspuns instantaneu la modificări; acest lucru justifică cele două regimuri ale platformei: generarea completă în fundal și micro-solverul interactiv.

## 8. Metodologia de evaluare și benchmark-urile

### 8.1 Seturi de instanțe de referință

Tabelul 3.9 prezintă seturile publice de instanțe și potrivirea lor cu problema GENESIS 2.0.

*Tabelul 3.9 — Seturi publice de instanțe și relevanța lor pentru GENESIS 2.0.*

| Set | Ce modelează | Dimensiune | Potrivire |
|---|---|---|---|
| ITC-2002 / ITC-2007 secțiunea 2 (PE-CTT) | înscrieri individuale, o săptămână-tip | 20, respectiv 24 de instanțe | scăzută: fără profesori expliciți, fără recurență |
| Instanțele „grele” de fezabilitate | format ITC-2002, mai dificile | 60 de instanțe [Lewis, f.a.] | scăzută, dar utilă pentru repararea conflictelor hard |
| ITC-2007 secțiunea 3 (CB-CTT) | curricula ≈ formații fixe | 21 de instanțe [Di Gaspero et al., 2007; Bonutti et al., 2012] | medie-ridicată: lipsesc săptămânile și tipurile de sală |
| ITC-2019 | orar real cu săptămâni, timp de deplasare, repartizarea studenților | 30 de instanțe din 10 universități [Müller et al., 2025; ITC-2019, f.a.] | ridicată: singurul set cu recurență pe săptămâni |
| XHSTT (ITC-2011) | orare școlare, format XML generic | instanțe din mai multe țări [Post et al., 2014] | scăzută ca model (fără săptămâni) |
| Toronto și ITC-2007 secțiunea 1 | examene | 13, respectiv 12 instanțe [Qu, f.a.] | nulă pentru orarul de cursuri |
| ITC-2021 | sport | artificiale [Van Bulck și Goossens, 2023] | nulă ca problemă; utilă metodologic pentru generarea instanțelor pe un spațiu de trăsături |

Singurul benchmark public cu recurență pe săptămâni este ITC-2019. Diferența principală față de GENESIS 2.0 este repartizarea studenților: în GENESIS formațiile sunt fixe, deci o instanță ITC-2019 se poate folosi după înghețarea repartizării, cu prețul comparabilității doar pe componentele de timp, sală și distribuție. CB-CTT rămâne cel mai ieftin mod de comparație cu peste cincisprezece ani de rezultate publicate, prin importul instanțelor cu o mască de săptămâni completă. Metodologia generării de instanțe artificiale pe un spațiu de trăsături [Van Bulck și Goossens, 2023] este modelul pentru un set sintetic multifacultate, în care variază numărul de facultăți, proporția profesorilor partajați, gradul de ocupare a sălilor și proporția activităților la două săptămâni sau pe module.

### 8.2 Protocolul experimental pentru algoritmi stocastici

Comunitatea a convenit asupra unui protocol minim pentru compararea algoritmilor de optimizare stocastici [Bartz-Beielstein et al., 2020; Kendall et al., 2016; Ceschia et al., 2023]:

- **Rulări independente.** Practica pe orare este de 30–31 de rulări independente pentru fiecare pereche (algoritm, instanță), cu semințele raportate.
- **Buget echitabil.** Compararea pe timp real între mașini diferite este principala sursă de rezultate nereproductibile. Se folosesc un buget de timp pe o mașină declarată, un buget independent de hardware (evaluări sau unități de lucru) ori ambele; pentru algoritmii paraleli se raportează și timpul total de procesor, nu doar timpul real.
- **Ce se raportează.** Cea mai bună valoare, media, mediana și abaterea standard; procentul de rulări care ating zero violări hard; timpul până la prima soluție fezabilă; curbe de convergență cu benzi de dispersie; distribuția timpului până la o țintă (*time-to-target plots*) [Aiex et al., 2007]; profiluri de performanță în stilul platformei COCO [Hansen et al., 2021].
- **Teste statistice neparametrice.** Wilcoxon pentru perechi pe mai multe instanțe; Friedman, cu extensia Iman–Davenport, urmat de proceduri post-hoc de tip Holm pentru mai mulți algoritmi [Derrac et al., 2011; Demšar, 2006; Iman și Davenport, 1980; Holm, 1979]; mărimi de efect Vargha–Delaney $\hat A_{12}$, interpretabile ca probabilitatea ca un algoritm să îl bată pe celălalt [Vargha și Delaney, 2000].
- **Reglare separată.** Parametrii se reglează pe un set de antrenare separat de setul de evaluare, cu un configurator automat precum irace [López-Ibáñez et al., 2016].

### 8.3 Ablația pe componente și capcanele frecvente

Politicile editoriale ale revistelor de profil cer descompunerea metodei în componente, cu contribuția fiecăreia măsurată, justificarea unei metode dedicate față de un solver general și comparația cu metode diferite, nu doar între variante ale aceleiași metode [Journal of Heuristics, f.a.]. Instrumentul potrivit este **scara de ablații**: se pornește de la un GA canonic de referință și se adaugă, pe rând, câte o componentă (genă cu domenii precalculate, evaluare incrementală, comparator lexicografic, recombinare pe blocuri, mutații specifice, căutare locală memetică, insule, ocupare externă), raportând la fiecare treaptă diferența, semnificația statistică și mărimea efectului. Ablația inversă, care scoate câte o componentă din configurația completă, detectează interacțiunile.

Capcanele frecvente sunt bine documentate: compararea cu rezultate obținute pe alt hardware fără calibrare; raportarea celei mai bune rulări sau a mediei fără dispersie; omiterea rulărilor eșuate; reglarea pe instanțele de test; raportarea timpului real pentru algoritmi paraleli fără timpul de procesor; evaluarea exclusiv pe instanțe proprii; versiunile divergente ale instanțelor publice [Ceschia et al., 2023]; și metaforele care țin locul mecanismelor [Sörensen, 2015]. Reproductibilitatea cere, în plus, publicarea codului, a instanțelor și a configurațiilor [López-Ibáñez et al., 2021].

Protocolul concret prin care GENESIS 2.0 aplică aceste reguli este descris în [Testare și evaluare](13-testare-si-evaluare.md).

## 9. Concluzii: fundamentarea alegerilor GENESIS 2.0

### 9.1 Ce rezultă din literatură

Analiza conduce la următoarele concluzii:

- **Metodele exacte** dau optimalitate și margini inferioare, iar o mateuristică MIP a câștigat ITC-2019, dar resursele lor de memorie și de timp sunt incompatibile cu un server de 8 vCPU și cu răspunsurile interactive. Rămân utile pentru margini inferioare pe instanțe mici și pentru reparări minime.
- **Căutările locale bine reglate** (SA, tabu, LAHC, ALNS) dețin rezultatele de referință sub limită de timp; LAHC are proprietatea, decisivă pentru un scor lexicografic, de a fi invariantă la scara costului.
- **GA-ul pur nu este competitiv** pe orare: codificarea directă eșuează pe instanțe moderat constrânse, recombinarea clasică devine macromutație pe instanțe mari, iar penalizarea ponderată statică este fragilă. Funcționează codificarea directă cu domenii restrânse prin construcție, operatorii structurali și compararea lexicografică.
- **Forma memetică este forma în care GA-ul a obținut rezultate de referință** (pe CB-CTT): căutare locală lamarckiană pe toți descendenții, cu vecinătăți specifice. Contribuția populației peste căutarea locală trebuie măsurată, nu presupusă.
- **Selecția adaptivă a operatorilor** prin bandiți este mecanismul hipereuristic transferabil direct în motor.
- **Insulele sincrone** aduc robustețe și paralelism, nu calitate în sine, și sunt singurul model compatibil cu reproductibilitatea cerută; GPU-ul nu se justifică.
- **Evaluarea incrementală** este precondiția întregului motor, nu o optimizare: toate cadrele mature o folosesc, iar vectorii de biți și scorul lexicografic au precedent direct.
- **ITC-2019** este singurul benchmark public cu recurență pe săptămâni și termenul de comparație standard, completat de CB-CTT.
- **Sistemele existente** nu combină planificarea concurentă a unor facultăți autonome pe resurse comune cu garanția împotriva dublei rezervări impusă de baza de date și cu un flux formal de rezolvare a conflictelor.

### 9.2 Alegerile motorului și fundamentarea lor

Tabelul 3.10 pune în corespondență alegerile de proiectare ale motorului cu dovezile din literatură. Descrierea completă a fiecărei alegeri se află în [Algoritmul de generare](06-algoritmul.md).

*Tabelul 3.10 — Alegerile motorului GENESIS 2.0 și fundamentarea lor.*

| Alegere | Ce se preia din literatură | Secțiunea |
|---|---|---|
| Algoritm genetic **memetic**, cu căutare locală lamarckiană pe fiecare descendent | singura formă în care GA-ul are rezultate de referință pe orare; fără căutare locală, GA-ul nu găsește soluții fezabile pe date reale | 3.5, 4 |
| Căutare locală de tip **LAHC** | performanță la nivelul SA; invarianță la scara costului, deci compatibilitate cu scorul lexicografic | 2.2 |
| Căutare lungă pe elită cu **lanțuri Kempe și de ejecție** | cele mai eficiente vecinătăți pe orare; repararea locală păstrează restul orarului | 4.2 |
| Genă (zi, start, sală, variantă de mască) cu **domeniu precalculat** | codificarea directă cu domenii restrânse prin construcție are cele mai bune rezultate GA | 3.2 |
| **Scor lexicografic** (hard, soft), respectiv (hard, perturbare, soft) la replanificare, cu gradul violării | regulile de fezabilitate; practica scorurilor pe niveluri; evitarea platourilor; perturbarea minimă | 3.4, 6.3, 6.4 |
| Recombinare **pe blocuri** cu reinserție constructivă | operatorii structurali sunt cei competitivi; recombinarea cu $n$ puncte nu este | 3.3 |
| Mutații specifice alese adaptiv printr-un **bandit UCB** | selecția adaptivă a operatorilor, prezentă în metodele câștigătoare | 2.3 |
| Înlocuire *steady-state* **fără duplicate**, inițializare constructivă | cea mai eficientă măsură de diversitate; inițializarea euristică ridică calitatea | 3.3, 4.3 |
| **Evaluator incremental comun** pe hărți de ocupare cu măști de săptămâni, folosit de GA, de căutarea locală și de micro-solver | standardul cadrelor mature; precedentul vectorilor de biți și al formatului ITC-2019 | 6.1, 6.2 |
| **Insule** logice fixe, cu migrare sincronă rară și generator pseudoaleator separat pe insulă | robustețe; intervalul de migrare contează mai mult decât numărul de migranți; reproductibilitate | 5 |
| Comparație cu **SA pe același evaluator** și **scară de ablații** | la vârf, metoda contează mai puțin decât vecinătatea și evaluarea; politicile editoriale cer ablații | 2.2, 8.3 |

Cifrele-țintă care decurg de aici sunt cerințe ale platformei, nu rezultate: zero violări hard în cel puțin 95 % din rulări, în cel mult 5 minute pe 8 vCPU pentru o facultate medie (N-01); o verificare *what-if* în cel mult 300 ms (N-02, R-15); o rulare repetabilă identic din seed și din instantaneul problemei (N-08). Valorile implicite ale parametrilor și reglarea lor sunt tratate în [Parametri și reglaje](07-parametri-si-reglaje.md).

```mermaid
flowchart LR
    L1["GA pur necompetitiv pe orare"] --> D1["GA memetic: căutare locală pe fiecare descendent"]
    L2["Penalizarea statică este fragilă"] --> D2["Scor lexicografic cu gradul violării"]
    L3["Costul evaluării domină timpul"] --> D3["Evaluator incremental comun pe măști de săptămâni"]
    L4["Insulele aduc robustețe, asincronia rupe reproductibilitatea"] --> D4["Insule sincrone, generator separat pe insulă"]
    L5["Selecția adaptivă apare în metodele câștigătoare"] --> D5["Bandit UCB pentru operatori"]
    D1 --> M["Motorul GENESIS 2.0"]
    D2 --> M
    D3 --> M
    D4 --> M
    D5 --> M
```

*Figura 3.4 — De la constatările literaturii la alegerile motorului.*

### 9.3 Lacunele pe care le tratează GENESIS 2.0

Sinteza evidențiază lacunele în care se situează platforma. Ele nu privesc algoritmul genetic ca atare (literatura GA pentru orare începe cu peste trei decenii în urmă [Colorni et al., 1991]), ci modelul problemei, coordonarea între facultăți, ingineria motorului și calitatea evaluării:

1. **Recurența neuniformă.** CB-CTT, PE-CTT și XHSTT presupun o săptămână-tip; ITC-2019 și UniTime au săptămâni, dar literatura nu oferă o regulă de derivare a seriilor din planul de învățământ care să acopere uniform paritatea, modulele comprimate și reprogramările punctuale. GENESIS 2.0 propune un model unificat al recurenței prin măști de săptămâni.
2. **Planificarea concurentă multifacultate.** Descompunerea pe unități organizaționale este documentată ca secvențială, cu soluțiile deja angajate ale celorlalte unități fixe [Rudová et al., 2011], sau coordonată printr-un agent central ori prin negociere [Meisels și Kaplansky, 2003; Kaplansky și Meisels, 2007]. Nicio lucrare analizată nu tratează facultăți autonome care generează concurent, cu orarele nepublicate ale celorlalte ca ocupare soft, și care publică succesiv, cu nesuprapunerea impusă de baza de date.
3. **Un GA competitiv sub buget scurt, cu un evaluator partajat și rezultat determinist.** Forma memetică și evaluarea incrementală sunt cunoscute separat, dar nu a fost identificată o lucrare care să folosească același evaluator incremental pentru GA, căutarea locală și un solver interactiv sub o secundă, cu rezultat reproductibil indiferent de numărul de fire.
4. **Colaborarea în rezolvarea conflictelor.** Sistemele existente explică un conflict și propun alternative unui singur responsabil [UniTime, f.a.-b], dar nu oferă un flux formal între actori diferiți, cu propuneri validate, excepții aprobate și aplicare atomică.
5. **Raportarea și reproductibilitatea.** Studiile de caz cu GA raportează rar dimensiunea, timpul și comparația cu orarul manual, iar ablațiile pe componente sunt rare [Ceschia et al., 2023; López-Ibáñez et al., 2021].
6. **Validarea cu utilizatorii.** Critica privind acceptarea umană a orarului generat [McCollum, 2007] este rareori urmată de o evaluare sistematică a utilizabilității.

### 9.4 Ce nu pretinde GENESIS 2.0

GENESIS 2.0 nu pretinde un algoritm superior celor mai bune rezultate cunoscute pe CB-CTT sau pe ITC-2019. Algoritmul genetic este vehiculul, nu noutatea. Contribuția apărabilă este combinația dintre un model al problemei universitare multifacultate (recurență pe măști de săptămâni, ocupare externă, publicare cu garanție împotriva dublei rezervări) și un motor memetic construit pe măsura lui, evaluat față de o călire simulată pe același evaluator și față de un solver deschis, cu ablații pe componente și cu un protocol experimental reproductibil, în spiritul cercetării de tip *design science* [Hevner et al., 2004]. Dacă ablația arată că recombinarea sau insulele nu aduc un câștig măsurabil peste căutarea locală singură, rezultatul se raportează ca atare.
