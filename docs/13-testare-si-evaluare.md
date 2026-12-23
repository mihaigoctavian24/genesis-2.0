# 13. Testare și evaluare

Capitolul descrie cum se verifică GENESIS 2.0 și cum se evaluează. Are trei părți: **testarea** produsului (strategia, nivelurile, tehnicile, mediile și criteriile de acceptanță), **evaluarea experimentală** a motorului de generare (ipotezele, seturile de date, protocolul, metricile, ablațiile, comparația cu metode de referință și analiza statistică) și **validarea cu utilizatorii** într-un pilot. Ultima secțiune fixează structura rezultatelor, care se completează după implementare. Capitolul presupune cunoscute algoritmul ([Algoritmul](06-algoritmul.md)) și parametrii lui ([Parametri și reglaje](07-parametri-si-reglaje.md)); cerințele citate prin identificatori `R-xx`, `T-xx`, `N-xx` sunt definite în [Cerințe](02-cerinte.md).

> **Stadiu:** aplicația este proiectată complet, iar implementarea urmează. Strategia de testare și protocolul experimental sunt fixate acum, înaintea primei rulări, și funcționează ca o preînregistrare: ipotezele, testele statistice și pragurile nu se mai pot ajusta după ce rezultatele sunt cunoscute. Secțiunea de rezultate (§10) conține doar structura raportării; nu există încă valori măsurate.

Abrevieri: SG — secretariatul general; SF — secretariatul unei facultăți; GA — algoritm genetic; SA — călirea simulată (*simulated annealing*); MIP — programarea liniară mixtă în numere întregi (*mixed-integer programming*); E2E — testele cap-coadă (*end-to-end*); IQR — intervalul intercuartilic; IC — interval de încredere; SUS — *System Usability Scale*.

## 1. Contextul testării

### 1.1 Ce face testarea dificilă

Trei trăsături ale produsului determină strategia.

1. **Corectitudinea are două surse independente.** Invariantul cel mai important — o sală, un profesor sau o grupă-frunză nu pot fi rezervate de două ori fără o forță majoră aprobată (N-04) — este garantat simultan în cod (evaluatorul motorului, verificarea de la publicare) și în baza de date (constrângerea de excludere pe registrul de angajamente `commitment`). Testele verifică fiecare garanție **separat**, inclusiv situația în care prima cedează și doar a doua rămâne.
2. **Motorul este stocastic, dar trebuie să fie reproductibil.** Algoritmul memetic folosește numere aleatoare, deci un test clasic „intrare → ieșire așteptată” nu este suficient. Testele motorului combină proprietăți invariabile (evaluarea incrementală este egală cu evaluarea completă, operatorii rămân în domenii), determinismul pe *seed* (N-08) și un protocol statistic de calitate (N-01).
3. **Produsul este colaborativ și concurent.** Facultățile lucrează simultan (R-19), mai mulți secretari editează aceeași versiune de lucru, publicările sunt serializate, iar propunerile acceptate se aplică atomic. O parte din defectele cele mai grave apar doar la intercalări de tranzacții; ele se testează explicit, cu orchestrarea intercalării, nu prin noroc.

### 1.2 Cadrul

Planul de testare urmează seria de standarde ISO/IEC/IEEE 29119 [ISO/IEC/IEEE, 2022b]: strategia de testare (§2), tehnicile de proiectare a testelor (§3), datele (§4), mediile (§5) și managementul testării, cu criteriile de intrare și ieșire (§6). Toate cerințele funcționale R-01…R-22, tehnice T-01…T-12 și nefuncționale N-01…N-11 au cazuri de test; acoperirea este urmărită printr-o matrice de trasabilitate cerință → caz de test.

**Ce nu se testează direct:** funcționarea internă a serviciilor terțe (furnizorul de identitate, furnizorul de email, platformele de găzduire), pentru care se testează doar integrarea; livrabilitatea emailurilor în clienții destinatarilor, pentru care se verifică SPF, DKIM, DMARC și rata de respingere; volumele de peste două ori estimarea pentru o universitate medie; calitatea optimă absolută a orarelor — problema este NP-dificilă, deci calitatea se evaluează comparativ și statistic (§7).

## 2. Strategia de testare

### 2.1 Principii

1. **Testarea începe înaintea codului.** Cazurile de acceptanță ale motorului (R-10, R-11) și vectorii de test ai măștilor de săptămâni se scriu înaintea implementării regulii de derivare a seriilor; ele sunt specificația ei executabilă.
2. **Un invariant, mai multe straturi de verificare.** Fiecare invariant critic are cel puțin un test unitar (logica), un test pe proprietăți (generalitatea) și un test de componentă pe PostgreSQL real (garanția din baza de date).
3. **Teste pe infrastructură reală, nu pe imitații.** Testele de componentă și de integrare rulează pe PostgreSQL și Redis reale, în containere, cu aceleași migrații ca în producție. Comportamentul care contează — constrângerea de excludere, triggerele amânate, politicile RLS, lacătul consultativ pe semestru — nu există în bazele de date în memorie.
4. **Determinism în suita automată.** Orice test care folosește aleatorul primește un *seed* explicit, afișat la eșec; testele pe proprietăți salvează contraexemplul minimizat. Un test instabil (*flaky*) este tratat ca defect major.
5. **Cerințele nefuncționale sunt teste, nu declarații.** Țintele N-01…N-03 au teste de performanță cu praguri care pot pica, rulate pe un mediu cu resurse declarate.

### 2.2 Nivelurile de testare

*Tabelul 13.1 — Nivelurile de testare.*

| Nivel | Obiectul testat | Mediu | Când rulează | Exemple |
|-------|-----------------|-------|--------------|---------|
| Unitar | o funcție sau o clasă, fără I/O | procesul de test | la fiecare commit | aritmetica măștilor, regula de derivare, comparatorul lexicografic, constrângerile soft, regula de acord a votului |
| Componentă | un modul cu dependențele lui reale | containere de test (PostgreSQL 18, Redis 8) | pe fiecare cerere de integrare | registrul de angajamente, politicile RLS, serviciul de publicare, motorul pe o instanță mică, randarea emailurilor |
| Integrare | colaborarea dintre procese și contractele lor | API + worker + PostgreSQL + Redis în containere | pe cererea de integrare (subset), integral la merge | o rulare de generare cap-coadă cu progres în timp real, contractul OpenAPI, outboxul de email, tokenurile de acțiune |
| Sistem | aplicația completă, prin interfață și prin API | preproducție, cu aceeași topologie ca producția | după fiecare deploy; noaptea pentru performanță | scenariile E2E, testele de încărcare, scanarea dinamică de securitate |
| Acceptanță | adecvarea la nevoile utilizatorilor | preproducție cu date anonimizate; instalarea pilotului | la etapele de livrare | scenariile de acceptanță ale cazurilor de utilizare, criteriul de acceptanță al motorului, chestionarul SUS |

### 2.3 Tipurile de testare

*Tabelul 13.2 — Tipurile de testare.*

| Tip | Ce verifică | Abordare și instrumente | Cerințe |
|-----|-------------|-------------------------|---------|
| Funcțional | comportamentul specificat | teste unitare, de componentă, de integrare și E2E, derivate prin tehnicile din §3 | R-01…R-22 |
| Performanță | timpi de răspuns, debit, durata generării, alocări | BenchmarkDotNet, NBomber, k6, protocolul de 30 de rulări | N-01, N-02, N-03 |
| Securitate | autentificare, autorizare, izolarea facultăților, expunerea datelor, dependențe vulnerabile; OWASP ASVS 4.0.3 nivelul 2 [OWASP Foundation, 2021] | matricea de autorizare, teste RLS, teste ale tokenurilor, OWASP ZAP, audit de dependențe, scanarea secretelor | R-22, T-02, T-04, N-06 |
| Accesibilitate | conformitatea WCAG 2.2 nivelul AA [W3C, 2023] | `@axe-core/playwright` pe ecranele cheie; verificare manuală cu tastatura și cu un cititor de ecran pe editorul de orar | R-05, R-18 |
| Utilizabilitate | eficiența și satisfacția utilizatorilor | sesiuni moderate cu sarcini, timp pe sarcină, SUS [Brooke, 1996], interviuri (§8) | — |
| Compatibilitate | funcționarea pe browsere și dispozitive | Playwright pe Chromium, Firefox și WebKit; vederi mobile la 360 × 640 | R-18 |
| Recuperare | comportamentul la căderea unei componente și restaurarea | oprirea workerului în timpul unei rulări, căderea Redis, restaurarea lunară din backup | N-08, N-09 |
| Internaționalizare | completitudinea traducerilor și formatarea | verificarea cheilor lipsă în CI, E2E în română și engleză | N-07 |

Matricea de compatibilitate cuprinde ultimele două versiuni majore ale Chrome, Edge, Firefox și Safari la data *release*-ului, plus Safari pe iOS și Chrome pe Android pentru vederile de student și profesor. Editorul de orar este proiectat pentru desktop (lățime de cel puțin 1280 px); pe ecrane mici este disponibil doar în citire.

### 2.4 Testarea bazată pe risc

Intensitatea testării fiecărei zone se stabilește după riscul de produs: probabilitatea unui defect (complexitate, noutate, concurență) combinată cu impactul lui asupra utilizatorilor.

*Tabelul 13.3 — Riscurile de produs și intensitatea testării.*

| Zonă | Probabilitate | Impact | Intensitate | Tehnici dominante |
|------|:-------------:|:------:|:-----------:|-------------------|
| Masca de săptămâni și regula de derivare | medie | foarte mare (orar greșit în toate săptămânile) | maximă | valori-limită, partiții, proprietăți, mutație |
| Evaluatorul incremental | mare (cod optimizat, cu stare) | foarte mare | maximă | proprietăți (incremental = complet), mutație, testare diferențială |
| Registrul de angajamente și publicarea | medie | foarte mare (rezervare dublă) | maximă | componentă pe PostgreSQL real, concurență orchestrată, injectare de defecte |
| Aplicarea atomică a propunerilor | medie | mare | ridicată | tranziții de stare, injectare de defecte, concurență |
| Autorizarea și RLS | medie | mare (scurgere sau modificare între facultăți) | ridicată | matrice de autorizare generată, teste RLS, scanare dinamică |
| Determinismul motorului | medie | mare (rezultate nereproductibile) | ridicată | proprietăți pe 1, 2, 4 și 8 fire, comparare de amprente |
| *Threaduri* de conflict, vot, escaladare | medie | medie | medie | tabele de decizie, tranziții de stare |
| Notificări și email | mică | medie | medie | integrare cu dublură de test, outbox |
| Import, export, ICS | mică | medie | medie | partiții, validarea formatului |
| Interfața (afișare, filtre) | medie | mică–medie | medie | E2E pe fluxuri, teste de componente React |

### 2.5 Piramida de teste

Distribuția testelor automate urmează piramida de teste [Cohn, 2009]: multe teste unitare rapide la bază, mai puține teste de componentă și de integrare, puține teste E2E în vârf. Un test unitar rulează în microsecunde și indică exact funcția defectă; un test E2E rulează în secunde, depinde de întreaga topologie și arată doar că „ceva” s-a stricat. Pentru GENESIS 2.0, stratul unitar include testele pe proprietăți, care acoperă cu un singur test mii de intrări generate, iar stratul de componentă este mai gros decât de obicei, pentru că invarianții critici trăiesc în PostgreSQL.

```mermaid
flowchart TD
    E2E["Sistem / E2E · Playwright, k6<br/>≈ 5 % din teste · minute · pe preproducție"]
    INT["Integrare și contract · API + worker + PostgreSQL + Redis<br/>≈ 10 % · zeci de secunde · pe cererea de integrare"]
    COMP["Componentă · PostgreSQL și Redis în containere<br/>≈ 20 % · secunde · pe cererea de integrare"]
    UNIT["Unitar + proprietăți · fără I/O<br/>≈ 65 % · milisecunde · la fiecare commit"]
    MAN["În afara piramidei: testare exploratorie,<br/>acceptanță cu utilizatorii, SUS"]
    E2E --- INT --- COMP --- UNIT
    MAN -.- E2E
```

*Figura 13.1 — Piramida de teste, cu proporțiile țintă după numărul de teste automate și durata tipică pe strat.*

Proporțiile sunt ținte de monitorizare, nu cote: o abatere de peste 10 puncte procentuale semnalează de obicei o logică de business care ar trebui extrasă și testată la un nivel inferior. Suita rulată pe cererea de integrare are un buget de 15 minute; testele care îl depășesc se mută în suita de noapte, nu se elimină.

## 3. Tehnicile de testare

### 3.1 Partiții, valori-limită, tabele de decizie, tranziții de stare

- **Partițiile de echivalență** se aplică regulii de derivare a seriilor: raportul dintre numărul de ședințe al componentei și numărul de săptămâni al perioadei de predare împarte intrările în clase (sub o ședință pe săptămână, exact una, mai multe), fiecare cu un comportament distinct.
- **Valorile-limită** se aplică măștilor de săptămâni: perioade de 1, 7, 14 săptămâni, cu număr par sau impar de săptămâni, masca vidă, masca plină, săptămâna 63 (limita reprezentării pe 64 de biți).
- **Tabelele de decizie** se aplică regulii de acord a votului într-un *thread* de conflict și aprobării forței majore (aprobare simplă de către SG sau dublă, cu decanatul facultății afectate, după configurarea instituției).
- **Tranzițiile de stare** se aplică ciclurilor de viață ale versiunilor de orar, ale *threadurilor* de conflict, ale rulărilor de generare și ale forțelor majore: fiecare tranziție permisă are un test, iar fiecare tranziție interzisă are un test care verifică refuzul.

Un exemplu de caz de acceptanță derivat din cerința R-11: un curs cu 7 ședințe și un seminar cu 14 ședințe, într-un semestru de 14 săptămâni, devin un curs la două săptămâni și un seminar săptămânal; aceeași ofertă, într-un modul de 7 săptămâni, devine un curs pe săptămână și două seminarii pe săptămână, în zile diferite. Testul verifică seriile derivate, apartenența măștilor alese la domeniile lor, numărul de ocurențe materializate (7 la curs, 14 la seminar, în toate variantele) și absența violărilor hard după o rulare a motorului cu *seed* fix.

### 3.2 Testele pe proprietăți

Testele pe proprietăți (*property-based testing*) generează automat mii de intrări aleatoare și verifică o proprietate care trebuie să fie adevărată pentru toate; la eșec, biblioteca micșorează (*shrinking*) contraexemplul până la cel mai mic caz care încă pică. Se folosește FsCheck 3. Un generator de instanțe produce instantanee mici, dar realiste (2–40 de serii, 1–6 săli, 1–5 profesori, grupe-frunză cu ierarhie, măști din toate familiile, ocupare externă, forțe majore), iar un generator de mutări produce secvențe de operații din vecinătățile motorului.

*Tabelul 13.4 — Proprietățile principale verificate automat.*

| Proprietate | Enunț | Iterații pe cererea de integrare / noaptea |
|-------------|-------|:------------------------------------------:|
| Algebra măștilor | reuniunea, intersecția, diferența și numărarea biților pe măști coincid cu operațiile pe mulțimile de săptămâni | 1 000 / 50 000 |
| Suprapunerea | testul de suprapunere a două plasări coincide cu intersecția explicită a ocupărilor; este simetric, iar severitatea este aceeași în ambele sensuri | 1 000 / 50 000 |
| **Incremental = complet** | după orice secvență de mutări, scorul menținut incremental este egal cu scorul unei evaluări complete de la zero | 500 / 20 000 |
| Anularea mutărilor | anularea unei mutări restabilește o stare echivalentă observațional; evaluarea fără aplicare dă aceeași valoare ca evaluarea cu aplicare | 500 / 20 000 |
| **Domeniu** | orice plasare produsă de inițializare, recombinare, mutație, căutare locală, migrare sau micro-solver aparține domeniilor precalculate, iar genele blocate rămân neschimbate | 500 / 20 000 |
| Conservarea ședințelor | derivarea seriilor conservă numărul de ședințe al componentei | 1 000 / 50 000 |
| **Determinism** | pentru același instantaneu, același *seed* și oprire după un număr fix de generații, cel mai bun cromozom (amprenta SHA-256) și scorul lui sunt identice pe 1, 2, 4 și 8 fire, pe aceeași platformă | 50 / 1 000 |
| Monotonia căutării locale | căutarea locală nu întoarce niciodată o soluție mai slabă decât intrarea | 500 / 20 000 |
| Elitismul | populația nu conține duplicate, iar cel mai bun individ nu se pierde la înlocuire | 200 / 5 000 |
| Forța majoră | contribuția suprapunerilor de grupă este nulă exact când toate sunt acoperite de forțe majore aprobate | 500 / 20 000 |
| Invarianța la permutare | permutarea indecșilor seriilor și ai resurselor nu schimbă scorul | 500 / 20 000 |
| Serializarea | serializarea instantaneului este reversibilă, iar amprenta conținutului este stabilă | 500 / 20 000 |
| Exportul ITC-2019 | exportul urmat de import păstrează măștile și suprapunerile | 200 / 5 000 |
| Ordinea lexicografică | comparatorul scorurilor este o ordine totală strictă | 1 000 / 50 000 |
| Propunerile micro-solverului | orice propunere marcată fezabilă, aplicată pe stare, nu introduce violări hard noi la evaluarea completă | 200 / 5 000 |
| Monotonia ocupării externe | adăugarea unei ocupări externe hard nu poate reduce numărul de violări hard ale unei soluții fixe | 500 / 20 000 |
| Combinarea regulilor: ordinea | combinarea regulilor unui profesor comun și detectarea contradicțiilor nu depind de ordinea regulilor și a facultăților | 1 000 / 50 000 |
| Combinarea regulilor: idempotența | o regulă repetată nu schimbă rezultatul combinării | 1 000 / 50 000 |
| Combinarea regulilor: restrictivitatea | combinația e cel puțin la fel de restrictivă ca fiecare regulă luată singură | 1 000 / 50 000 |

**Ce există deja pentru măști și calendar.** Proprietățile algebrei măștilor, ale suprapunerii și ale conservării ședințelor rulează cu FsCheck (numărul de iterații se citește din `GENESIS_PROPERTY_ITERATIONS`, implicit 1 000; o valoare greșită dă eroare, nu se ignoră); un flux programat de noapte (`nightly.yml`, doar la program sau la cerere, cu drepturi de citire) le rulează cu 50 000. Afișarea măștilor (insigna de recurență și banda de săptămâni) are un fișier comun de 220 de vectori, citit de testele .NET și de cele TypeScript, deci cele două implementări dau același rezultat pe toate cele 220 de cazuri; în afara lor, acordul îl păstrează validarea domeniului, aceeași în ambele (o mască negativă sau cu bitul 63, o săptămână în afara 1…63 sau un număr de săptămâni greșit se refuză), verificată de testele unitare ale fiecărei implementări. Calendarul se verifică pe PostgreSQL real, prin API, pe exemplul din cazul de utilizare de configurare a semestrului (semestrul I: 14 săptămâni, S7 începe pe 9 noiembrie, S12 pe 14 decembrie, S13 pe 11 ianuarie; semestrul II: S10 începe pe 3 mai, cu 3 și 4 mai fără cursuri), cu paritatea săptămânii 8 și masca pară `0x2AAA`; un semestru care ajunge la 23 ianuarie doar cu o vacanță de o săptămână în noiembrie are 16 săptămâni, nu 14. Datele semestrelor au teste proprii, direct pe tabele și prin API: două semestre ale aceluiași an care au o zi comună sunt refuzate (`409 calendar.semester.overlaps`), cele alăturate sunt acceptate, un semestru nu iese din anul său, iar o micșorare a anului și un semestru nou scrise concurent se serializează pe rândul anului. Pe o perioadă necontiguă, un test fixează paritatea absolută a seriilor la două săptămâni (perioada 1, 2, 4, 5 dă opțiunile {1, 5} și {2, 4}). Două teste transversale dovedesc că fiecare scriere de calendar lasă un eveniment de audit cu apelantul și identificatorul de corelare, și că fiecare rută de scriere cere politica `calendar.write`; scoaterea politicii de pe o rută a fost încercată o dată, ca verificare a testului, și testul a picat.

Proprietatea „incremental = complet” este cea mai importantă a proiectului: evaluatorul incremental este cod optimizat, cu stare, iar o eroare în el ar fi invizibilă la rularea normală — motorul ar optimiza un scor greșit.

### 3.3 Testele de mutație

Acoperirea liniilor arată ce cod a fost executat, nu și dacă testele ar observa o eroare în el. Testele de mutație introduc defecte mici în cod (inversează o comparație, schimbă `&` în `|`, elimină un apel) și verifică dacă cel puțin un test pică pentru fiecare mutant. Se folosesc Stryker.NET pentru biblioteca de planificare și pentru motor, respectiv StrykerJS pentru afișarea măștilor în interfață. Pragul este un scor de mutație de cel puțin 80 % pentru biblioteca de planificare (măști, derivare, evaluator, constrângeri) și 70 % pentru motor. Rularea este incrementală pe cererea de integrare și completă noaptea.

**Stadiu.** Testele de mutație nu sunt încă instalate: pragul de mai sus rămâne ținta, iar măsurarea lui se introduce când există un evaluator de măsurat. Până atunci, verificarea manuală (scoaterea unei condiții și constatarea că un test pică) acoperă politicile de autorizare ale rutelor.

### 3.4 Testele de contract

Contractul dintre interfață și API este documentul OpenAPI generat din cod. Se verifică trei lucruri: clientul TypeScript regenerat din document nu are diferențe față de cel din repository; o schimbare incompatibilă (câmp obligatoriu nou, câmp eliminat, cod de stare schimbat) este detectată automat (`oasdiff`) și cere marcarea explicită; implementarea respectă documentul — Schemathesis generează, pe preproducție, cereri din document, inclusiv cazuri-limită, și verifică schemele răspunsurilor, formatul erorilor `application/problem+json` și absența răspunsurilor `500`. Schemele evenimentelor de timp real și versiunea schemei instantaneului de generare au teste de compatibilitate analoge.

### 3.5 Testele E2E

Testele de sistem prin interfață folosesc Playwright, pe preproducție, cu utilizatori de test pentru fiecare rol. Scenariile sunt puține și lungi, construite pe fluxurile de valoare ale produsului:

- configurarea semestrului de către SG, încărcarea datelor de către SF, generarea cu urmărirea progresului, ajustarea prin tragere cu harta de fezabilitate, publicarea;
- cuplajul: inițiere, acceptare, ancorare, publicare;
- conflictul: publicarea care deschide un *thread*, votul din aplicație și din email, aplicarea propunerii, notificarea;
- reprogramarea punctuală declarată de profesor;
- orarul studentului pe un ecran mobil și abonarea la calendar;
- aplicația instalabilă: auditul PWA trece, iar cu rețeaua oprită orarul propriu deja încărcat se afișează, marcat ca offline, cu data actualizării și fără nicio acțiune de scriere disponibilă (T-12, N-11);
- notificările push: abonarea unui dispozitiv din preferințe, o modificare punctuală care produce notificarea pe dispozitivul abonat al fiecărui profesor și student afectat, un tip dezactivat care nu mai produce push, revocarea unui dispozitiv. Testul folosește un serviciu de push simulat, care primește cererile Web Push, le verifică semnătura VAPID și criptarea și poate răspunde `404` sau `410`, ca să se verifice ștergerea automată a abonamentului respins (N-11).

Selectorii folosesc rolurile ARIA și atributele dedicate testelor, nu clasele CSS; fiecare test își creează datele prin API și le șterge la sfârșit; așteptările sunt pe starea interfeței, niciodată pe pauze fixe; la eșec se salvează urma de execuție, capturile și jurnalele corelate. Verificarea de accesibilitate rulează în aceleași scenarii, la fiecare ecran atins.

### 3.6 Testele de performanță

Țintele N-01…N-03 se verifică pe un mediu dedicat, cu hardware declarat, din aceeași clasă cu workerul de producție (8 vCPU dedicate, 32 GB RAM), după practicile recomandate pentru măsurarea algoritmilor stocastici [Arcuri și Briand, 2011].

*Tabelul 13.5 — Testele de performanță și pragurile lor.*

| Test | Instrument | Profil de încărcare | Prag (pică dacă e depășit) | Cerință |
|------|-----------|---------------------|----------------------------|---------|
| Generare completă | NBomber și protocolul de 30 de rulări | o rulare pe rând, fiecare facultate a setului real complet și setul sintetic | p95 ≤ 300 s; 0 violări hard în cel puțin 95 % din rulări | N-01 |
| Harta de fezabilitate și *what-if* | k6 | 20 de utilizatori virtuali, pauze de 2–5 s, pe o versiune de lucru a unei facultăți medii, cu o rulare de generare în paralel; cel puțin 2 000 de cereri pe tip | p95 ≤ 300 ms; erori < 0,5 % | N-02 |
| Propunerile de mutare (top-3) | k6 | 5 utilizatori virtuali, în aceleași condiții | p95 ≤ 2 s | N-02 |
| Verificarea la publicare | NBomber | cea mai mare facultate, cu toate celelalte publicate | p95 ≤ 5 s, inclusiv materializarea ocurențelor | N-03 |
| Încărcare mixtă în perioada de planificare | k6 | 60 de utilizatori: 70 % citire de orare, 20 % editare cu *what-if*, 10 % *threaduri*; o rulare de generare în paralel | p95 ≤ 500 ms la citiri; *what-if* ≤ 300 ms; erori < 1 % | N-02, N-09 |
| Anduranță | k6 | profilul mixt la 50 %, 8 ore, cu volume duble față de estimare | memoria API stabilă (creștere < 10 % după încălzire); fără scurgeri de conexiuni | N-09 |
| Încărcarea interfeței | Lighthouse CI, la fiecare cerere de integrare | ecranele „acasă” ale fiecărui rol și editorul, rețea 4G simulată, mai multe rulări pe ecran | LCP ≤ 2,5 s, INP ≤ 200 ms, CLS ≤ 0,1 (p75); JavaScript la prima încărcare ≤ 250 KB comprimat pe rută (editorul ≤ 350 KB) | N-10 |
| Cererile unui ecran-tablou | test de integrare și urmărirea rețelei în Playwright | prima încărcare a fiecărui ecran-tablou | o singură cerere de date; a doua citire nemodificată primește `304`; deschiderea unui ecran greu după preîncărcare nu face cereri noi | N-10 |
| Livrarea push | serviciul de push simulat, cu ceas controlat | o modificare punctuală cu profesorii și studenții afectați abonați | notificarea pleacă în ≤ 1 min de la eveniment | N-11 |
| Micro-benchmark-uri | BenchmarkDotNet | — | alocări < 1 MB pe generație; debitul evaluării incrementale de cel puțin 10 ori cel al evaluării complete; regresie > 10 % = eșec | N-01 |

Variantele scurte rulează noaptea, iar cele complete la fiecare candidat de *release* și în campania experimentală. Rezultatele se salvează ca artefacte și alimentează un grafic de tendință; o regresie de peste 10 % pe p95 față de mediana ultimelor 7 rulări deschide un defect chiar dacă pragul absolut este încă respectat.

### 3.7 Concurența la publicare

Garanția împotriva dublei rezervări se testează prin intercalări orchestrate de tranzacții, nu prin noroc. Testul central pune două facultăți să publice simultan versiuni care conțin o suprapunere construită intenționat, cu întârzieri aleatoare (*seed* afișat) între pașii celor două tranzacții. Singurele deznodăminte acceptate sunt: una dintre publicări reușește, iar pentru cealaltă se deschide un *thread* de conflict; registrul de angajamente conține **zero** suprapuneri active, verificat printr-o interogare de control după fiecare repetare. Testul se repetă de 100 de ori. Variante ale lui verifică aplicarea concurentă a unei propuneri acceptate și a unei publicări, injectarea unei erori în mijlocul publicării (care trebuie să lase starea neschimbată) și situația în care verificarea din cod este dezactivată deliberat, ca să se arate că baza de date singură refuză suprapunerea. Orice suprapunere este un defect al garanției, nu o variabilitate statistică.

### 3.8 Testele de autorizare și RLS

Autorizarea are două straturi — politicile din API (principal) și RLS în PostgreSQL (apărare în adâncime) —, iar fiecare strat are propriile teste (vezi [Securitate](11-securitate.md)).

- **Matricea de autorizare** este transcrisă într-un fișier de date versionat: pentru fiecare acțiune, endpoint-ul, rolul, domeniul (facultatea proprie, altă facultate, universitatea) și rezultatul așteptat. Un test parametrizat generează din el câte o cerere pentru fiecare combinație — câteva sute de cazuri — și verifică `2xx`, `403` sau `404`, iar la scrieri refuzate, că baza nu s-a modificat. Un test separat verifică faptul că fiecare endpoint din documentul OpenAPI apare în matrice: un endpoint nou fără regulă de acces oprește integrarea. În implementare, fișierul este `tests/Genesis.Database.Tests/Authorization/authorization-matrix.yaml` (41 de rânduri: operațiile din contract, sondele de sănătate, hook-ul și cele două operații ale hubului de timp real); cheile unui rând combină nivelul sesiunii (`aal1`, `aal2`) cu relația apelantului față de facultate (`own`, `other_faculty`, `unrelated`), iar dovada negativă — schimbarea unui rând din matrice face testul să pice — este ea însăși un test (TC-73).
- **Efectul imediat al schimbării rolurilor (TC-75)** se verifică pe gazde Kestrel reale, cu conexiuni WebSocket: retragerea unui rol, suspendarea și dezactivarea închid conexiunea, o schimbare făcută pe o altă instanță o închide prin Redis, iar reconectarea cu același token reușește doar dacă contul e încă activ.
- **Al doilea factor (TC-100)** se verifică în două moduri: cu token-uri de test `aal1` și `aal2`, pentru regula `403 auth.mfa_required`, și local, cu un furnizor de identitate real și un cod TOTP real (înrolare, ridicarea sesiunii la `aal2`, refuzul unui cod greșit, recuperarea parolei care cere din nou factorul).
- **Domeniile permise și înscrierea studenților (TC-104)** se verifică local, prin furnizorul real și hook-ul semnat: o adresă din afara domeniilor este refuzată la înscriere, personalul fără invitație primește `403 identity.not_provisioned`, studentul nou are contul `student` fără grupă, legarea de grupă și conversia legăturii în așteptare la prima autentificare funcționează, iar al doilea cod trimis în același minut este limitat. Singurul pas parțial este afișarea „niciun orar” pentru studentul fără grupă: endpoint-ul orarului personal vine într-o fază ulterioară, iar până atunci se verifică starea din `GET /me`.
- **Filtrarea sălilor (TC-79)** compară, pe 300 de săli deterministe, răspunsul `GET /rooms` (lista din cache) și al căutării SQL cu un filtru de referință scris în test, în aceeași ordine, pagină cu pagină; o dotare inexistentă dă `400`, iar căutarea răspunde în 200 ms la p95. Criteriul „liber la o oră anume” îl acoperă `GET /rooms/availability`.
- **Importul cu erori pe rând (TC-80)** folosește două fișiere cu 200 de rânduri în total, dintre care 7 invalide (adrese de email greșite la profesori, ore negative și un cod de disciplină repetat la planuri): previzualizarea listează exact cele 7 probleme, cu rândul și coloana, fără nicio scriere; aplicarea scrie atomic rândurile valide, iar un eșec provocat la ultimul rând valid nu scrie nimic; a doua rulare a aceluiași fișier nu scrie nimic. Un test separat verifică paritatea validatoarelor dintre API și import, pe 12 cazuri.
- **Acordul de cuplaj (TC-54)** parcurge propunerea, respingerea cu motiv, renegocierea și acceptarea între două facultăți, cu `403` pentru secretariatul unei terțe facultăți și reluarea unei acceptări cu aceeași cheie de idempotență. Seria cuplată în așteptarea confirmării rămâne pentru faza care introduce ancorarea.
- **Testul de fum al bibliotecii de registre** (`scripts/local/smoke-import-template.sh`) publică imaginea API de producție, o pornește lângă o bază de date temporară și stiva locală de identitate, descarcă șablonul de săli și verifică faptul că este un `.xlsx` pe care ClosedXML îl deschide; trimite și un fișier de 11 MB, la care serverul trebuie să răspundă `413`. Se rulează local, nu în integrarea continuă.
- **Testele RLS ocolesc deliberat API-ul** și rulează direct în PostgreSQL, cu rolurile reale: o scriere cu contextul facultății A pe o plasare a facultății B este refuzată; fără context, orice scriere sensibilă este refuzată; un context de sistem permite scrierea exact pe obiectele listate în propunere; workerul nu poate scrie în versiunea altei rulări; rolurile publice ale furnizorului nu văd nimic din schema `genesis`; toate tabelele au RLS activat, fără `FORCE ROW LEVEL SECURITY`, iar gărzile proprietarului funcționează și refuză scrierea când nu găsesc rândurile de care depind; copia logică reușește cu rolul proprietar și eșuează explicit cu rolul API-ului.

## 4. Seturile de date

### 4.1 Familiile de seturi

Aceleași seturi servesc testelor automate și evaluării experimentale, ca rezultatele de performanță din CI și cele experimentale să fie comparabile. În acest capitol, seturile reale poartă prefixul `rau-` (setul mic, mediu și complet al universității pilot, Universitatea Româno-Americană).

*Tabelul 13.6 — Seturile de date.*

| Set | Conținut | Dimensiune țintă | Rol |
|-----|----------|------------------|-----|
| `rau-small` | două facultăți reduse ale universității pilot: un program standard și unul modular în engleză, un cuplaj, profesori comuni, o parte din săli | 80–150 de serii, 15–25 de săli, 25–40 de profesori (5–8 comuni), 30–50 de grupe-frunză | teste de componentă și de integrare, E2E, determinism; folosit în dezvoltare, deci doar raportat descriptiv în evaluare |
| `rau-medium` | o facultate completă de mărime medie, cu orarele publicate ale celorlalte facultăți ca ocupare externă | 500–700 de serii | performanța interactivă (N-02), micro-benchmark-uri, replanificare |
| `rau-full` | toate facultățile universității pilot, cu profesori și săli partajate, cuplaje și programe modulare | 3 000–6 000 de serii, 150–300 de săli, 400–700 de profesori, 300–600 de grupe-frunză | criteriul de acceptanță al motorului (N-01), verificarea la publicare (N-03), anduranța, evaluarea |
| `syn-train`, `syn-test` | instanțe sintetice multifacultate pe o grilă de trăsături (§4.2) | 24 de instanțe în fiecare set | reglarea parametrilor pe `syn-train`; evaluare și scalabilitate pe `syn-test` |
| ITC-2019 | cele 6 instanțe de test ale competiției și 3–5 instanțe din categoria *early*, cu repartizarea studenților înghețată în grupe [Müller et al., 2025; ITC-2019, f.a.] | 400–2 000 de clase pe instanță | importul și exportul (T-11), comparabilitatea cu literatura |
| CB-CTT | instanțele `comp01`…`comp21` ale ITC-2007 [Di Gaspero et al., 2007] | 30–131 de cursuri pe instanță | testul importatorului, comparabilitatea cu rezultatele clasice |
| Generatorii de proprietăți | instantanee mici generate în test | 2–40 de serii | testele pe proprietăți |
| Persoane sintetice | nume, emailuri și titluri generate determinist, cu *seed* fix | după set | E2E, notificări, export „datele mele”; nicio persoană reală în teste |

Nicio familie nu este suficientă singură: nu există o formulare standard publică care să modeleze exact problema multifacultate cu recurență pe măști de săptămâni și resurse partajate. Datele reale asigură validitatea ecologică, cele sintetice acoperă combinații de trăsături absente din datele reale și susțin reglarea, iar instanțele standard asigură comparabilitatea cu literatura. Concluziile se formulează separat pe familii.

### 4.2 Setul sintetic

Setul sintetic acoperă o grilă de patru trăsături, după ideea acoperirii „spațiului instanțelor” prin trăsături controlate, folosită la generarea instanțelor ITC-2021 [Van Bulck și Goossens, 2023]:

| Trăsătură | Niveluri |
|-----------|----------|
| Numărul de facultăți | 2, 4, 8 |
| Procentul de profesori partajați între facultăți | 10 %, 30 % |
| Gradul de ocupare a sălilor (ore cerute / ore disponibile) | 60 %, 85 % |
| Procentul de serii la două săptămâni sau modulare | 0 %, 30 % |

Grila are 3 × 2 × 2 × 2 = 24 de combinații, deci câte o instanță pe combinație în fiecare set. `syn-train` și `syn-test` folosesc aceeași grilă, dar *seed*-uri de generare disjuncte, ca reglarea parametrilor să nu fie evaluată pe aceleași instanțe. Denumirea codifică trăsăturile: `syn-f4-s30-o85-m30-b` este instanța de test cu 4 facultăți, 30 % profesori partajați, 85 % ocupare și 30 % serii neuniforme (sufixul `a` marchează setul de reglare, `b` setul de test).

Generatorul construiește instanțele „de jos în sus”: întâi un orar-soluție ascuns, fără conflicte, apoi problema pentru care acel orar este soluție (serii, săli eligibile, disponibilități). Fiecare instanță sintetică are astfel cel puțin o soluție fără violări hard, iar un eșec al motorului de a o găsi este un rezultat informativ, nu un artefact al unei instanțe imposibile. Fiecare instanță se salvează ca instantaneu de problemă și ca fișier ITC-2019, cu *seed*-ul și versiunea generatorului în metadate.

Aceleași definiții de trăsături se calculează pentru toate familiile: gradul de ocupare a sălilor, procentul de profesori partajați (fracția profesorilor cu serii la cel puțin două facultăți), procentul de serii neuniforme (fracția seriilor a căror mască nu acoperă toate săptămânile perioadei) și densitatea conflictelor (numărul mediu de serii cu care o serie are în comun cel puțin o resursă). Instanțele reale, sintetice și standard se pot plasa astfel în același spațiu de trăsături, iar diferențele de performanță se pot lega de trăsături, nu de familie.

### 4.3 Anonimizarea datelor reale

Seturile reale conțin, înainte de prelucrare, date personale ale cadrelor didactice, supuse Regulamentului (UE) 2016/679 [European Parliament and Council of the European Union, 2016]. Anonimizarea se face înainte ca datele să ajungă în orice mediu de test, cu un utilitar dedicat rulat de administratorul IT al universității, pe infrastructura ei:

1. **Pseudonimizare stabilă.** Identitățile (profesori, săli, discipline, grupe, programe) se înlocuiesc cu identificatori derivați prin HMAC-SHA-256 cu o cheie secretă păstrată de universitate; aceeași entitate primește același identificator în toate seturile, iar fără cheie corespondența nu se poate reface.
2. **Eliminarea câmpurilor directe și a textului liber.** Numele, emailurile, titlurile, motivele indisponibilităților, mesajele din *threaduri* și notele se elimină; denumirile disciplinelor se înlocuiesc cu coduri și o categorie generică.
3. **Păstrarea structurii.** Capacitățile, dotările, tipurile de săli, duratele, numărul de ședințe, măștile, perioadele de predare, ierarhia grupelor, partajarea profesorilor și cuplajele se păstrează exact — ele sunt chiar trăsăturile pe care testele și experimentele le măsoară.
4. **Verificarea riscului de reidentificare.** Un profesor ar putea fi recunoscut din combinația unică disciplină × grupă × interval, comparată cu orarul public al universității. Seturile publicabile conțin problema (seriile, domeniile, ocuparea), nu și orarul real publicat; ordinea entităților se permută aleator; secretariatul verifică pe un eșantion că profesorii nu pot fi identificați.
5. **Păstrarea până la aprobare.** Până la aprobarea SG și a responsabilului cu protecția datelor, seturile reale nu intră în repository-ul public; se păstrează criptate într-un depozit privat, iar repository-ul conține doar sumele lor de control. Publicarea, sub licența CC BY 4.0, are loc doar după aprobare.

### 4.4 Gestiunea datelor în teste

Seturile au versiune semantică și sumă de control, fixate într-un fișier de blocare (`datasets.lock`); o schimbare a unui set fără actualizarea fișierului oprește CI-ul. Testele de componentă pornesc de la o bază migrată și se izolează prin tranzacții anulate sau, pentru testele care au nevoie de *commit* (concurență, triggere amânate), prin resetarea bazei între teste. Instanțele ITC-2019 și CB-CTT nu se redistribuie: un script le descarcă din sursele oficiale și le verifică suma de control. Datele de pe preproducție se reîncarcă la fiecare candidat de *release*, ca scenariile E2E și demonstrațiile să pornească din aceeași stare.

## 5. Mediile și instrumentele

### 5.1 Mediile de test

*Tabelul 13.7 — Mediile de test.*

| Mediu | Configurație | Folosit pentru |
|-------|--------------|----------------|
| Local | .NET Aspire: PostgreSQL, Redis, API, worker, Next.js; containere de test | dezvoltare, teste unitare și de componentă |
| CI | runner-e Linux găzduite (4 vCPU, 16 GB); containere cu PostgreSQL 18 și Redis 8 | suita de pe cererea de integrare și suita de noapte (fără performanță absolută) |
| Preproducție | aceeași topologie ca producția, la scară mică; seturile reale anonimizate; servicii terțe reale în mod de test | E2E, contract, scanare dinamică, demonstrații și acceptanță cu secretariatele |
| Performanță | mașină cu 8 vCPU dedicate și 32 GB, creată la cerere; PostgreSQL pe mașină separată | N-01…N-03, benchmark-uri, campania experimentală |
| Pilot | instalare separată, cu topologia preproducției și date reale | acceptanța cu secretariatele, comparația cu orarul oficial |
| Producție | instalarea universității | acceptanța operațională, testul lunar de restaurare într-un mediu izolat |

Rezultatele obținute pe runner-ele CI partajate nu se folosesc pentru pragurile absolute de timp, ci doar pentru regresii relative.

### 5.2 Instrumentele

*Tabelul 13.8 — Instrumentele de testare.*

| Scop | Instrument |
|------|-----------|
| Teste unitare și de componentă .NET | xUnit v3, AwesomeAssertions (licență Apache-2.0), Verify (instantanee), `WebApplicationFactory`, `FakeTimeProvider` |
| Teste de arhitectură .NET | NetArchTest.eNhancedEdition (fork întreținut al NetArchTest) |
| Teste pe proprietăți | FsCheck 3 |
| Infrastructură în teste | Testcontainers 4 (PostgreSQL 18, Redis 8), Respawn |
| Teste de mutație | Stryker.NET, StrykerJS |
| Teste ale interfeței | Vitest, Testing Library, MSW (dubluri ale API-ului generate din OpenAPI) |
| E2E și accesibilitate | Playwright, `@axe-core/playwright`; NVDA pentru verificarea manuală |
| Contract | generatorul de client OpenAPI, `oasdiff`, Schemathesis |
| Notificări push | serviciu de push simulat (dublură a protocolului Web Push, cu verificarea semnăturii VAPID și răspunsuri `404`/`410` configurabile) |
| Performanță | BenchmarkDotNet, NBomber, k6, Lighthouse CI (LCP ≤ 2,5 s, CLS ≤ 0,1, TBT ≤ 200 ms ca proxy de laborator pentru INP, JavaScript ≤ 250 KB comprimat pe rută) |
| Securitate | OWASP ZAP, auditul dependențelor .NET și npm, actualizări automate, gitleaks (scanarea secretelor), Trivy pe imagini, verificarea licențelor cu listă de permisiuni, SBOM CycloneDX |
| Acoperire | Coverlet (.NET), acoperirea V8 (Vitest), raport combinat |
| Defecte și cazuri de test | GitHub Issues, cu șabloane de defect și etichete de severitate |

### 5.3 Fluxul testelor în integrarea continuă

```mermaid
flowchart TD
    DEV["Commit local<br/>teste unitare ale proiectului atins"] --> PR["Cerere de integrare"]
    PR --> S1["Etapa 1 · Analiză statică<br/>build cu avertismente ca erori, lint, tipuri,<br/>scanarea secretelor · ≤ 3 min"]
    S1 --> S2["Etapa 2 · Unitar + proprietăți (500 de iterații)<br/>.NET și Vitest, acoperire · ≤ 4 min"]
    S2 --> S3["Etapa 3 · Componentă și integrare<br/>PostgreSQL, Redis, RLS, registrul · ≤ 6 min"]
    S3 --> S4["Etapa 4 · Contract și mutație incrementală · ≤ 2 min"]
    S4 --> S5["Etapa 5 · Bugetele interfeței<br/>Lighthouse CI, bugetul de bundle (N-10)"]
    S5 --> G1{"Toate porțile trec?"}
    G1 -- Nu --> FIX["Integrare blocată"]
    G1 -- Da --> MERGE["Merge pe main"]
    MERGE --> IMG["Imagini în registru, scanare"]
    IMG --> STG["Deploy pe preproducție + migrații"]
    STG --> E2E["E2E + accesibilitate + test de fum · ≤ 15 min"]
    E2E --> G2{"Trec?"}
    G2 -- Nu --> RB["Revenire la imaginea anterioară,<br/>defect major deschis"]
    G2 -- Da --> READY["Candidat de release"]
    NIGHT["Noaptea, pe main"] --> N1["Proprietăți (20 000 de iterații), mutație completă,<br/>performanță pe mediul dedicat, ZAP, Schemathesis"]
    N1 --> TREND["Raport de tendință și defecte automate"]
    READY --> TAG["Tag de release"]
    TAG --> RC["Suita de release: N-01…N-03,<br/>restaurare reușită în ultimele 30 de zile"]
    RC --> PROD["Deploy în producție, cu aprobare manuală"]
```

*Figura 13.2 — Locul testelor în integrarea și livrarea continuă: suita de pe cererea de integrare, suita de după merge, suita de noapte și suita de release. Pipeline-ul de livrare propriu-zis este descris în [Instalare și operare](12-instalare-si-operare.md).*

## 6. Criteriile de acceptanță

### 6.1 Criteriile de ieșire pentru un *release*

Un *release* (inclusiv cel pentru pilot) se poate livra doar dacă:

1. toate cazurile de test de prioritate 1 trec; cele de prioritate 2 trec sau au o acceptare de risc scrisă, cu termen de remediere;
2. nu există defecte critice sau majore deschise;
3. acoperirea prin teste atinge țintele din Tabelul 13.10, iar scorul de mutație este peste prag;
4. testele de performanță N-01…N-03 trec pe mediul de performanță, pe commitul *release*-ului, iar bugetele interfeței (N-10) trec în Lighthouse CI;
5. nu există alerte OWASP ZAP de risc ridicat și nici dependențe cu vulnerabilități critice sau ridicate neremediate (termenul de 72 de ore);
6. nu există încălcări de accesibilitate de nivel *serious* sau *critical* pe ecranele cheie;
7. testul de restaurare din backup a reușit în ultimele 30 de zile;
8. fiecare cerință R-xx, T-xx, N-xx are cel puțin un caz de test trecut.

### 6.2 Cazurile de acceptanță critice

Câteva cazuri sunt teste de acceptanță ale produsului: un eșec la oricare dintre ele blochează *release*-ul, indiferent de restul rezultatelor.

| Caz | Ce demonstrează | Cerințe |
|-----|-----------------|---------|
| Exemplul modul × paritate (§3.1) | regula de derivare transformă exact exemplul cerut de secretariat | R-09, R-10, R-11, R-12 |
| Criteriul de acceptanță al motorului | pe fiecare facultate a setului real complet și pe setul sintetic de test, cel puțin 29 din 30 de rulări fără violări hard, în cel mult 300 s pe 8 vCPU | N-01 |
| Determinismul | același cel mai bun cromozom pe 1, 2, 4 și 8 fire, la număr fix de generații | N-08 |
| Publicarea concurentă (§3.7) | zero suprapuneri active după 100 de repetări, cu exact unul dintre cele două deznodăminte corecte | N-04, R-17 |
| Aplicarea atomică a unei propuneri | o propunere acceptată se aplică integral sau deloc, inclusiv la o eroare injectată | R-15, R-16 |
| Izolarea facultăților | nicio scriere în orarul altei facultăți, nici prin API, nici direct în bază | R-22 |
| Restaurarea | restaurarea din backup trece verificările de integritate, în RTO | N-09 |
| Orarul fără rețea și notificarea push | cu rețeaua oprită, profesorul și studentul își văd orarul propriu, cu data actualizării; o modificare punctuală ajunge ca push pe dispozitivul abonat în ≤ 1 min (serviciul de push simulat) | T-12, N-11 |

### 6.3 Gestionarea defectelor

Defectele se înregistrează cu identificatorul cazului de test (sau „exploratoriu”), versiunea, mediul, pașii de reproducere, rezultatul așteptat și cel obținut, identificatorul de corelare al cererii și, pentru motor, *seed*-ul și instantaneul rulării.

*Tabelul 13.9 — Nivelurile de severitate.*

| Severitate | Definiție | Exemple | Termen țintă |
|------------|-----------|---------|--------------|
| Critică | încalcă un invariant, pierde date sau blochează o funcție esențială fără alternativă | rezervare dublă în registru; scurgere de date între facultăți; mască greșită pentru o perioadă de predare | 24 de ore, *release* de corecție |
| Majoră | funcție esențială afectată, cu alternativă incomodă; încălcarea unei ținte nefuncționale | *what-if* peste 300 ms la p95; *thread* care nu se escaladează; rulare nereproductibilă; test instabil | următoarea iterație |
| Moderată | funcție secundară afectată | export PDF cu benzi de recurență greșit aliniate; scor de mutație sub prag | în două iterații |
| Minoră | cosmetică, text, traducere | etichetă netradusă | când este convenabil |

Orice corecție vine cu un test care pică înaintea ei și trece după ea; defectele critice primesc o analiză a cauzei (de ce nu le-a prins niciun strat de testare) și, de regulă, un test nou la un nivel mai jos decât cel la care au fost găsite.

### 6.4 Metricile testării

*Tabelul 13.10 — Metricile testării.*

| Metrică | Țintă |
|---------|-------|
| Acoperirea liniilor / ramurilor | biblioteca de planificare ≥ 90 % / 85 %; motorul ≥ 85 % / 80 %; API-ul ≥ 75 % / 65 %; interfața ≥ 60 % / 50 % |
| Scorul de mutație | ≥ 80 % (biblioteca de planificare), ≥ 70 % (motorul) |
| Acoperirea cerințelor | 100 % la *release* |
| Defectele scăpate (găsite pe preproducție sau în producție) | ≤ 10 % din defectele iterației |
| Timpul de rezolvare (mediana) | critic ≤ 1 zi; major ≤ 5 zile lucrătoare |
| Rata testelor instabile | < 1 % |
| Durata suitei de pe cererea de integrare | ≤ 15 min (p90) |

## 7. Evaluarea experimentală a motorului

### 7.1 Obiective

Evaluarea experimentală verifică dacă motorul de generare își atinge cerințele și ce aduce fiecare componentă a lui. Ea are patru obiective:

1. să verifice că motorul atinge cerința N-01 — zero violări hard în cel puțin 95 % din rulări, în cel mult cinci minute pe 8 vCPU — pe instanțe reale și sintetice multifacultate;
2. să situeze motorul față de metode de altă natură: SA pe același evaluator, un solver deschis matur (Timefold) și, pe instanțe mici, un model MIP;
3. să măsoare contribuția fiecărei componente, printr-o scară de ablații și printr-o ablație inversă, precum și independența rezultatului față de numărul de fire;
4. să măsoare latențele regimurilor interactive și să verifice absența dublei rezervări la publicarea concurentă.

Evaluarea verifică empiric și două proprietăți ale reprezentării recurenței prin măști de săptămâni: costul constant al testului de suprapunere și păstrarea măștilor și a suprapunerilor la exportul în formatul ITC-2019 urmat de import. Pe instanțele ITC-2019 oficiale, importul este parțial, iar pierderile lui se măsoară și se raportează la fiecare rezultat.

Protocolul urmează recomandările pentru compararea algoritmilor stocastici de optimizare [Bartz-Beielstein et al., 2020; Kendall et al., 2016; López-Ibáñez et al., 2021] și practica domeniului orarelor educaționale [Ceschia et al., 2023]. Respectă și cerințele editoriale ale domeniului metaeuristicilor: descompunerea metodei în componente, cu contribuția fiecăreia măsurată, reglarea pe un set separat de cel de test și comparația cu cel puțin o metodă de altă natură [Journal of Heuristics, f.a.].

### 7.2 Ipotezele

Fiecare ipoteză primește o ipoteză nulă și una alternativă, metrica pe care se decide, testul statistic și regula de verdict, fixate înainte de prima rulare. Verdictul are trei valori: **confirmată**, **parțial confirmată** (se raportează pe ce instanțe sau familii nu se verifică și prin ce trăsături se deosebesc acestea) și **infirmată**. Pragul de semnificație este α = 0,05, cu corecția Holm pentru comparații multiple în interiorul fiecărei familii de teste.

*Tabelul 13.11 — Ipotezele experimentale și regulile de verdict.*

| Ipoteză | Enunț (ipoteza alternativă) | Metrica | Test | Regula de verdict |
|---------|----------------------------|---------|------|-------------------|
| **IE-1 · Fezabilitatea** | pe fiecare familie (facultățile setului real complet; facultățile instanțelor sintetice de test), probabilitatea medie ca o generare să fie fezabilă în cel mult 300 s pe 8 vCPU este de cel puțin 0,95 | fracția de rulări fezabile; timpul până la fezabilitate | limita inferioară Clopper–Pearson unilaterală 95 % a fracției pe familie; intervale exacte pe fiecare facultate | **confirmată:** limita inferioară ≥ 0,95 pe ambele familii și nicio facultate cu limita superioară unilaterală sub 0,95; **infirmată:** pe o familie, limita superioară este sub 0,95; altfel **parțial** |
| **IE-2 · Competitivitatea** | la resurse egale, configurația completă produce scoruri finale lexicografic mai bune decât SA | scorul final $(h, s)$ | pe fiecare instanță, Mann–Whitney U pe rangurile lexicografice, cu corecție Holm; peste instanțe, analiză secundară cu Wilcoxon pe $\hat A_{12} - 0{,}5$ și testul semnului | dominare pe o instanță: $p_{\mathrm{Holm}} < 0{,}05$ și $\hat A_{12} \ge 0{,}64$; **confirmată:** dominare pe cel puțin jumătate din instanțe; **infirmată:** SA domină pe cel puțin tot atâtea; altfel **parțial** |
| **IE-3 · Evaluarea incrementală** | evaluarea incrementală crește de peste 10 ori numărul de mutări evaluate pe secundă | raportul medianelor debitului | IC 95 % bootstrap pentru raport | **confirmată:** limita inferioară a IC > 10 pe fiecare instanță; **infirmată:** limita superioară < 10 pe fiecare instanță; altfel **parțial** |
| **IE-4 · Forma memetică** | dintre toate componentele, scoaterea căutării locale aplicate descendenților produce cea mai mare degradare | $\hat A_{12}$ al configurației complete față de fiecare variantă a ablației inverse | Wilcoxon unilateral pe instanțe, pe diferențele de efect, cu corecție Holm pe cele 9 comparații | **confirmată:** toate comparațiile au $p_{\mathrm{Holm}} < 0{,}05$; **infirmată:** o altă variantă are efectul mai mare, semnificativ în testul invers; altfel **parțial** |
| **IE-5 · Determinismul** | pe aceeași platformă, rezultatul este identic pentru 1, 2, 4 și 8 fire | amprenta SHA-256 a celui mai bun cromozom și scorul lui, la număr fix de generații | egalitate exactă: un singur contraexemplu infirmă | **confirmată:** zero diferențe; **infirmată:** cel puțin o diferență |
| **IE-6 · Interactivitatea** | sub sarcina concurentă tipică, p95 al hărții de fezabilitate și al evaluării *what-if* este de cel mult 300 ms, iar p95 al propunerilor top-3 de cel mult 2 s | latențele p50, p95, p99 pe tip de cerere | IC 95 % bootstrap pe blocuri (utilizatori virtuali) pentru p95 | **confirmată:** limita superioară a IC ≤ prag pe fiecare tip; **infirmată:** limita inferioară > prag pe un tip; altfel **parțial** |

Câteva precizări justifică formularea.

**Estimandul lui IE-1.** Cerința N-01 privește fracția generărilor fezabile, deci estimandul natural este probabilitatea medie de fezabilitate pe o familie de facultăți, nu probabilitatea fiecărei facultăți. O regulă pe fiecare facultate ar testa o fiabilitate aproape perfectă: cu 30 de rulări, nici o serie fără niciun eșec nu permite respingerea ipotezei $p < 0{,}95$ ($0{,}95^{30} \approx 0{,}21$), iar cerută simultan pe peste 100 de facultăți, ar fi aproape sigur respinsă chiar pentru un motor foarte fiabil. Verdictul se dă de aceea pe familie, cu limita Clopper–Pearson [Clopper și Pearson, 1934] pe numărul total de rulări fezabile ale familiei. Pentru a nu ascunde o facultate slabă în medie, a doua condiție cere ca nicio facultate să nu fie *demonstrabil* sub prag. Puterea regulii, pentru o probabilitate omogenă $p$, este de 0,86 pe setul sintetic de test pentru $p = 0{,}96$ și practic 1 pentru $p \ge 0{,}97$. Criteriul de produs pe facultate (cel puțin 29 din 30 de rulări fezabile) se raportează descriptiv, dar nu decide verdictul.

**Unitatea lui IE-1.** IE-1 se evaluează în regimul de produs, câte o rulare pentru fiecare facultate. Ocuparea externă a fiecărei facultăți — orarele facultăților care publică înaintea ei — este o referință înghețată, aceeași pentru toate rulările ei, ca acestea să fie independente. Ordinea facultăților este fixată dinainte (întâi cele care dețin cuplaje, apoi în ordinea descrescătoare a numărului de serii); efectul ordinii se raportează ca analiză de sensibilitate, cu ordinea inversă.

**De ce IE-4 se decide pe ablația inversă.** Într-o scară de ablații, efectul unei trepte depinde de ordinea în care sunt adăugate componentele, iar pe un set mic de instanțe testele pe trepte nu pot atinge semnificația după corecția Holm. Ablația inversă măsoară fiecare componentă în prezența tuturor celorlalte, pe un set de cel puțin 24 + F instanțe (F fiind numărul de facultăți ale setului real complet), deci pragul devine accesibil.

**Natura lui IE-5.** Independența față de numărul de fire nu este o ipoteză statistică, ci o consecință a construcției motorului cu insule logice fixe (vezi [Algoritmul](06-algoritmul.md)), valabilă pe aceeași platformă și pentru epocile încheiate fără anulare. Experimentul o confirmă sau o infirmă exact.

### 7.3 Experimentele

*Tabelul 13.12 — Experimentele și ipotezele pe care le servesc.*

| ID | Experiment | Instanțe | Ipoteză |
|----|------------|----------|---------|
| EXP-0 | factorialul operatorilor clasici, pentru fixarea treptei de referință T0 | `syn-train` | referința scării |
| EXP-1 | reglarea parametrilor numerici | `syn-train` | metodă |
| EXP-2 | exportul ITC-2019 urmat de import, importul instanțelor oficiale, costul testului de suprapunere | toate | proprietățile reprezentării |
| EXP-3 | fezabilitatea și timpul până la fezabilitate, în regimul de produs | facultățile `rau-full` și `syn-test` | IE-1 |
| EXP-4 | scara de ablații, ablația inversă, sensibilitatea ponderării gradului hard | setul de ablație | IE-3, IE-4 |
| EXP-5 | micro-benchmark-urile evaluatorului | `pilot-*`, `syn-test` | IE-3 |
| EXP-6 | comparația cu metodele de referință | setul de comparație | IE-2 |
| EXP-7 | benchmark-urile publice | ITC-2019, CB-CTT | comparabilitate |
| EXP-8 | scalabilitatea și determinismul | `rau-full`, `syn-test` | IE-5 |
| EXP-9 | performanța interactivă | `rau-medium` | IE-6 |
| EXP-10 | publicarea concurentă | `rau-small`, `rau-full` | garanția N-04 |
| EXP-11 | replanificarea cu perturbare minimă | `rau-medium`, `syn-test` | secundar |

### 7.4 Protocolul

**Rulări și *seed*-uri.** Fiecare configurație se rulează de 30 de ori independent pe fiecare instanță — convenția domeniului orarelor [Ceschia et al., 2023] —, cu extensia la 60 de rulări pentru facultățile setului real complet (IE-1). *Seed*-urile sunt $1000 + i$, $i = 0, \dots, 29$, aceleași pentru toate configurațiile (1030–1059 pentru extensie). *Seed*-ul rulării determină complet comportamentul motorului pe o platformă dată. *Seed*-urile reglării, ale generatorului de instanțe, ale ocupării externe de referință și ale testelor de latență sunt disjuncte de cele de test și se publică în manifestul campaniei.

**Bugetul.** Bugetul principal este de **300 s timp real** pe mașina de referință, adică limita cerinței N-01, măsurat de la începutul fazei de motor (inclusiv deserializarea instantaneului, construcția modelului și inițializarea populației). Pentru fiecare rulare se înregistrează separat timpul CPU, fără de care comparația între 1 și 8 fire sau între insule și o metodă cu un singur fir nu poate fi judecată corect [Bartz-Beielstein et al., 2020]. Ca al treilea buget, independent de hardware, motorul numără unități de lucru deterministe; comparațiile la buget egal de unități de lucru se raportează ca analiză de sensibilitate. Pentru determinism (IE-5), criteriul de oprire este un număr fix de generații, nu timpul.

**Mașina de referință.** Toate rulările de calitate și de timp se fac pe mașini din aceeași clasă cu workerul de producție: 8 vCPU dedicate, 32 GB memorie, PostgreSQL pe o mașină separată. Se înregistrează modelul procesorului, nucleele fizice și logice, frecvența, sistemul de operare, versiunea runtime-ului .NET, setările compilatorului și ale colectorului de memorie și amprenta imaginii de container. Pe o mașină rulează o singură rulare la un moment dat. Fiecare mașină a flotei rulează întâi o suită fixă de calibrare; o mașină care se abate cu peste 5 % de la mediana flotei se exclude, iar rulările ei se repetă.

**Separarea reglării de test.** Parametrii numerici ai motorului se reglează cu irace [López-Ibáñez et al., 2016] **numai** pe `syn-train`. Configurația rezultată se îngheață și se folosește neschimbată pe toate instanțele de test. SA primește același buget de reglare, pe aceleași instanțe: o metodă reglată comparată cu una nereglată ar măsura efortul de reglare, nu metoda [Eiben și Smit, 2011]. Parametrii de arhitectură (operatorii, căutarea locală, insulele) nu se reglează; contribuția lor se măsoară prin ablații. Nicio decizie de configurare nu se ia privind instanțele de test.

**Validarea soluțiilor.** Scorul raportat al oricărei rulări, inclusiv al metodelor de referință, se recalculează după încheiere cu evaluatorul complet, independent de cel folosit în căutare. O diferență invalidează rularea și semnalează un defect, nu un rezultat. Soluțiile pe instanțele ITC-2019 și CB-CTT se verifică în plus cu validatoarele asociate formatelor.

**Completitudinea și abaterile.** Fiecare celulă (configurație × instanță) trebuie să aibă toate rulările. O rulare încheiată anormal se reia cu același *seed*, iar reluarea se consemnează. Rulările fără soluție fezabilă nu se elimină: ele sunt rezultate și intră în toate statisticile. Orice modificare a protocolului după începerea campaniei se consemnează în jurnalul de abateri, cu motivul ei, și se raportează ca abatere.

```mermaid
flowchart TD
    subgraph PREG["Pregătire"]
        D1[("Date pilot<br/>anonimizate")]
        D2[("Generator sintetic<br/>seed-uri disjuncte")]
        D3[("ITC-2019, CB-CTT<br/>descărcate, verificate")]
        LOCK["datasets.lock<br/>versiuni și sume de control"]
        D1 --> LOCK
        D2 --> LOCK
        D3 --> LOCK
    end
    subgraph REG["Reglare (doar syn-train)"]
        E0["Factorialul clasic<br/>fixează T0"]
        E1["irace<br/>configurația completă și SA"]
        TH["Configurația înghețată<br/>în manifest"]
        E0 --> TH
        E1 --> TH
    end
    subgraph TEST["Campania de test"]
        CAL["Calibrarea mașinilor<br/>abatere ≤ 5 %"]
        RUN["30 de rulări<br/>× configurație × instanță"]
        RAW[("Rezultate brute<br/>pe rulare și pe epocă")]
        CAL --> RUN --> RAW
    end
    subgraph AN["Analiză"]
        VAL["Validare: completitudine,<br/>reevaluare completă"]
        STAT["Statistici descriptive,<br/>teste, mărimi de efect, IC"]
        OUT["Tabelele și figurile<br/>rezultatelor"]
        VAL --> STAT --> OUT
    end
    LOCK --> E0
    LOCK --> E1
    TH --> RUN
    LOCK --> RUN
    RAW --> VAL
```

*Figura 13.3 — Fluxul experimental: seturi de date versionate, reglare izolată, campanie de test cu configurația înghețată și analiză reproductibilă.*

### 7.5 Metricile

Unitatea de observație este **rularea**. Rezultatul principal este scorul lexicografic final $\sigma = (h, s)$ al celui mai bun individ — violările hard $h$, apoi penalizarea soft $s$ —, sau $(h, p, s)$ în modul de replanificare, unde $p$ este perturbarea față de orarul publicat. Testele pe o instanță sunt bazate pe ranguri și se aplică direct pe ordinea lexicografică, fără a scalariza scorul: o rulare infezabilă nu poate apărea „mai bună” decât una fezabilă, oricât de mic i-ar fi costul soft.

*Tabelul 13.13 — Metricile evaluării.*

| ID | Metrică | Definiție | Agregare raportată |
|----|---------|-----------|--------------------|
| M1 | fezabilitate | rularea atinge $h = 0$ în buget | fracția de rulări, cu interval exact |
| M2 | timpul până la fezabilitate | timpul real și generația primei soluții cu $h = 0$; $+\infty$ dacă nu se atinge | mediană, IQR, curbă *time-to-target* |
| M3 | calitatea soft | $s$ la buget, total și pe fiecare constrângere soft | cel mai bun, medie, abatere standard, mediană, IQR |
| — | scorul final | $\sigma = (h, s)$ la buget | ranguri, $\hat A_{12}$ |
| M4 | debitul evaluării | mutări evaluate pe secundă; alocări pe generație | mediană, IQR, raport |
| M5 | resursele | timp real, timp CPU, accelerare și eficiență pe 1 → Φ fire | mediană, IC bootstrap |
| M6 | scorul extern | scorul ITC-2019 fără componenta de studenți; scorul CB-CTT; distanța față de cel mai bun rezultat cunoscut | mediană, cel mai bun, distanța relativă |
| M7 | perturbarea | distanța față de orarul publicat; serii mutate; schimbări de sală | mediană, IQR |
| M8 | latența interactivă | pe tip de cerere (harta de fezabilitate, *what-if*, top-3) | p50, p95, p99, IC pentru p95 |
| M9 | conflictele între facultăți | suprapunerile hard între facultăți în orarul unit al universității | mediană, fracția de rulări cu 0 |

Mediana și IQR sunt statisticile principale, pentru că distribuțiile costurilor la buget sunt de regulă asimetrice; media se păstrează pentru comparabilitate cu literatura. Raportarea doar a celei mai bune rulări este exclusă [Bartz-Beielstein et al., 2020]. Timpul până la fezabilitate se prezintă prin grafice *time-to-target* pe axă logaritmică [Aiex et al., 2007], în care rulările care nu ating ținta apar ca un platou sub valoarea 1, a cărui înălțime este exact M1. Curbele *anytime* urmăresc scorul celui mai bun individ la fiecare epocă (mediana și banda IQR), pe două panouri: $h$ până la fezabilitate și $s$ după.

### 7.6 Scara de ablații și ablația inversă

Contribuția componentelor se măsoară printr-o scară în care fiecare treaptă adaugă o componentă (sau o pereche indisociabilă) la treapta anterioară, pornind de la un GA canonic și ajungând la configurația completă. Alternativa, un plan factorial complet, ar depăși $10^4$ configurații.

*Tabelul 13.14 — Scara de ablații.*

| Treaptă | Adaugă | Ce izolează comparația cu treapta anterioară |
|---------|--------|----------------------------------------------|
| T0 | GA canonic de referință: codificare directă fără domenii, *fitness* scalar, recombinare clasică, mutație aleatoare, evaluare completă, un fir | referința |
| T1 | gena compactă și domeniile precalculate | reducerea spațiului de căutare: fezabilitate prin construcție pentru constrângerile exprimabile ca domeniu |
| T2 | evaluarea incrementală | viteza: aceeași căutare, mai multe generații în buget |
| T3 | comparatorul lexicografic, cu selecție prin turneu și înlocuire *steady-state* | dominanța hard/soft în selecție |
| T4 | recombinarea pe blocuri cu reinserție | moștenirea blocurilor coerente |
| T5 | mutațiile specifice, alese adaptiv (*bandit*) | vecinătățile orientate pe structura problemei |
| T6 | căutarea locală pe descendenți și pe elită | forma memetică |
| T7-k | insulele, k ∈ {2, 4, 8} | robustețea și paralelismul |
| T8 | ocuparea externă (multifacultate) | coordonarea între facultăți |

Ca T0 să fie o referință credibilă, nu un adversar slab ales convenabil, combinația de operatori clasici se fixează experimental: un factorial de selecție (turneu, ruletă, rang), recombinare (un punct, două puncte, uniformă), mutație (reatribuire, interschimbare) și înlocuire (generațională cu elitism, *steady-state*) — 36 de combinații, rulate pe `syn-train` —, din care cea mai bună după rangul mediu devine T0.

```mermaid
flowchart LR
    T0["T0<br/>GA canonic"] -->|"+ genă compactă și domenii"| T1["T1"]
    T1 -->|"+ evaluare incrementală"| T2["T2"]
    T2 -->|"+ selecție lexicografică"| T3["T3"]
    T3 -->|"+ recombinare pe blocuri"| T4["T4"]
    T4 -->|"+ mutații specifice și bandit"| T5["T5"]
    T5 -->|"+ căutare locală (memetic)"| T6["T6"]
    T6 -->|"+ insule 2, 4, 8"| T7["T7-k"]
    T7 -->|"+ ocupare externă"| T8["T8<br/>configurația completă"]
    T8 -.->|"scoate pe rând<br/>fiecare componentă"| INV["Ablația inversă<br/>A1…A11"]
```

*Figura 13.4 — Scara de ablații (săgeți continue) și ablația inversă pornită din configurația completă (săgeata punctată).*

**Ablația inversă** pornește din configurația completă și scoate pe rând câte o componentă. Scara are un defect cunoscut: o componentă adăugată devreme poate părea importantă doar pentru că lipsesc celelalte, iar una adăugată târziu poate părea inutilă pentru că celelalte o compensează. Ablația inversă măsoară contribuția fiecărei componente în prezența tuturor celorlalte; diferența dintre cele două măsurători semnalează interacțiunile.

*Tabelul 13.15 — Variantele ablației inverse.*

| Variantă | Componentă scoasă | Înlocuită cu | Întrebarea |
|----------|-------------------|--------------|------------|
| A1 | domeniile precalculate | grila completă, cu violări penalizate | cât din fezabilitate vine din reducerea spațiului |
| A2 | evaluarea incrementală | evaluarea completă | cât din calitate vine din viteză |
| A3 | comparatorul lexicografic | *fitness* scalar, în aceeași schemă | cât contează dominanța hard/soft în prezența căutării locale |
| A4 | recombinarea pe blocuri | recombinare uniformă | valoarea operatorului structural |
| A5 | recombinarea | rata de recombinare 0 | aduce populația recombinată ceva peste căutarea locală? |
| A6 | mutațiile specifice | mutație aleatoare | valoarea vecinătăților orientate pe problemă |
| A7 | selecția adaptivă a operatorilor | alegere uniformă | valoarea selecției adaptive |
| A8 | căutarea locală pe descendenți | fără căutare locală pe descendenți | IE-4 |
| A9 | căutarea lungă pe elită | fără lanțurile Kempe și de ejecție | contribuția intensificării periodice |
| A10 | insulele | o singură populație de mărime echivalentă, pe un fir | efectul algoritmic al insulelor, la același timp CPU |
| A11 | ocuparea externă | generare independentă pe facultăți | conflictele între facultăți |

**Setul de ablație.** Treptele T0–T7 și variantele A1–A10 se rulează în regimul de produs, pe aceleași unități ca IE-1: cele F facultăți ale setului real complet și, din fiecare dintre cele 24 de instanțe sintetice de test, facultatea cu cele mai multe serii. **Treapta T8** se evaluează pe instanțele multifacultate întregi, în patru variante: facultăți *independente* (fiecare generează fără să le vadă pe celelalte), *succesive* (fiecare vede ca ocupare externă orarele publicate înaintea ei), *monolitic* (întreaga universitate ca o singură problemă) și *concurent* (toate generează simultan, apoi publică serializat, cu regenerare la respingere — regimul real al platformei). Comparația independent–succesiv măsoară conflictele dintre facultăți eliminate de ocuparea externă; comparația succesiv–monolitic măsoară „prețul descompunerii”, adică costul soft pierdut pentru că facultățile nu se optimizează împreună.

Ablațiile se rulează cu ceilalți parametri la valorile reglate pentru configurația completă, ceea ce dezavantajează ușor treptele intermediare; efectul se verifică prin reglarea suplimentară a treptei T5, cea mai apropiată de T6. Separat, o analiză de sensibilitate compară ponderarea implicită a gradelor hard (în unitățile lor naturale) cu o variantă în care toate gradele sunt exprimate în aceeași unitate; rezultatul nu intră în verdictul niciunei ipoteze.

### 7.7 Comparația cu metodele de referință

O comparație doar între variante ale aceluiași algoritm nu arată dacă întregul este competitiv. Literatura face întrebarea legitimă: pe instanțele mari, o căutare locală bine reglată, fără populație, este adesea la fel de bună sau mai bună decât un algoritm memetic [Lewis și Paechter, 2007].

*Tabelul 13.16 — Metodele de referință (*baseline*-urile).*

| ID | Metodă | Reprezentare și evaluator | Fire | Buget | Reglare | Ce izolează |
|----|--------|---------------------------|-----:|-------|---------|-------------|
| X1 / X1′ | SA cu un lanț, cu acceptare scalarizată (X1) sau în două faze (X1′); forma aleasă pe `syn-train` | gena, domeniile, evaluatorul incremental și mutările motorului | 1 | 300 s | irace, același buget ca motorul | contribuția populației și a recombinării, la același evaluator |
| X1×8 | forma SA aleasă, cu 8 lanțuri independente, păstrând cel mai bun | ca X1 | 8 | 300 s | ca X1 | același lucru, la resurse egale cu configurația completă |
| X2 | Timefold (ediția Community), configurația implicită [Timefold BV, f.a.-a] | modelul exportat, constrângerile reimplementate în solver | 1 | 300 s | nereglat; configurația declarată | un solver deschis matur, cu căutare locală și scor pe niveluri |
| X3 | MIP pe formularea pe graf [Holm et al., 2022] | exportul ITC-2019 | după solver | 1 h | — | margini inferioare pentru costul soft, pe instanțe mici |

**SA pe același evaluator** [Kirkpatrick et al., 1983] folosește aceleași mutări, același evaluator incremental și același buget; diferă doar strategia de căutare — o traiectorie cu acceptare probabilistică în locul unei populații recombinate cu căutare locală. Comparația izolează astfel contribuția populației, nu a ingineriei evaluării. Configurația completă folosește 8 fire, deci la timp real egal ar dispune de opt ori mai mult CPU decât un SA cu un fir; comparația principală pentru IE-2 se face de aceea la resurse egale (configurația completă pe 8 fire față de X1×8), iar cea pe un singur fir se raportează ca secundară.

**Timefold** este cod scris de alți autori, ceea ce reduce efortul inegal al cercetătorului. Punctul slab este reimplementarea constrângerilor: un model nefidel ar compara alte probleme. Două măsuri o controlează: soluțiile solverului se reevaluează cu evaluatorul complet al GENESIS, iar pe 1 000 de soluții aleatoare și pe soluțiile finale, scorul solverului și scorul GENESIS trebuie să coincidă pe fiecare constrângere. Ediția Community rulează pe un fir, deci comparația principală este cu configurația completă pe un fir.

**MIP** nu este un concurent în buget, ci o referință de calitate: pe instanțele mici dă margini inferioare, astfel încât calitatea absolută a soluțiilor să se poată citi ca distanță față de o margine, nu doar ca diferență între euristici.

**Setul de comparație** cuprinde facultățile setului real complet, facultatea cea mai mare din fiecare instanță sintetică de test și subsetul ITC-2019. Pe CB-CTT, comparația se face doar între configurația completă și X1×8, cu bugetul de timp al competiției ITC-2007, iar rezultatele se raportează alături de cele mai bune valori cunoscute [Ceschia et al., 2023]. Scopul nu este clasarea, ci situarea motorului față de metode specializate, rafinate de peste 15 ani.

### 7.8 Analiza statistică

Analiza urmează protocolul neparametric standard pentru algoritmi evolutivi [Derrac et al., 2011; Demšar, 2006], cu recomandările pentru algoritmi aleatori din ingineria software privind rezultatele binare și mărimile de efect [Arcuri și Briand, 2011; Arcuri și Briand, 2014]. Testele neparametrice se aleg pentru că distribuțiile scorurilor sunt asimetrice, adesea cu multe valori egale, iar pe o instanță testele pe ranguri sunt singurele aplicabile direct scorului lexicografic.

```mermaid
flowchart TD
    Q{"Ce se compară?"}
    Q -->|"2 configurații,<br/>o instanță"| A["Mann–Whitney U pe rangurile lexicografice<br/>Fisher exact pe fezabilitate<br/>Â12 cu IC bootstrap"]
    Q -->|"2 configurații,<br/>K instanțe"| B["Wilcoxon cu semn pe Â12 − 0,5<br/>testul semnului ca verificare"]
    Q -->|"k ≥ 3 configurații,<br/>K instanțe"| C["Friedman cu extensia Iman–Davenport<br/>pe rangurile configurațiilor"]
    C -->|"față de un control"| C1["post-hoc Holm"]
    C -->|"toate perechile"| C2["Nemenyi: diagrama<br/>diferenței critice (descriptiv)"]
    A --> H["Corecția Holm<br/>în familia de teste"]
    B --> H
    C1 --> H
    H --> R["Raport: p, Â12 cu IC,<br/>mediane, IQR, fezabilitate"]
    C2 --> R
```

*Figura 13.5 — Alegerea testului statistic după tipul comparației.*

- **Două configurații pe o instanță:** testul Mann–Whitney U bilateral pe rangurile lexicografice; fracțiile de rulări fezabile se compară cu testul exact al lui Fisher.
- **Două configurații pe K instanțe:** pentru fiecare instanță se calculează $\hat A_{12}$, iar testul Wilcoxon cu semn se aplică pe $\hat A_{12} - 0{,}5$; diferențele nule se tratează prin procedura Pratt.
- **k configurații pe K instanțe:** testul Friedman cu extensia Iman–Davenport, post-hoc Holm față de configurația completă; testul Nemenyi doar pentru diagrama diferenței critice, ca rezumat descriptiv.

**Mărimea efectului** se raportează obligatoriu, alături de valoarea p, prin statistica Vargha–Delaney — probabilitatea ca o rulare a configurației A să dea un scor mai bun decât o rulare a configurației B, egalitățile contând pe jumătate:

$$
\hat A_{12} = \frac{1}{m n} \sum_{i=1}^{m} \sum_{j=1}^{n} \Bigl( \mathbf{1}[\sigma_{A,i} \prec \sigma_{B,j}] + \tfrac{1}{2}\, \mathbf{1}[\sigma_{A,i} = \sigma_{B,j}] \Bigr).
$$

Pragurile convenționale sunt 0,56 (efect mic), 0,64 (mediu) și 0,71 (mare) [Vargha și Delaney, 2000]. Cu 30 de rulări, o diferență semnificativă statistic poate fi practic neglijabilă, iar valoarea p singură nu o arată [Arcuri și Briand, 2014].

**Intervalele de încredere** de 95 % pentru mediane, IQR, $\hat A_{12}$, rapoarte de debit și accelerări se obțin prin *bootstrap* percentil [Efron, 1979], cu 10 000 de reeșantionări. Pentru percentilele de latență, cererile aceluiași utilizator virtual nu sunt independente, deci se reeșantionează blocuri (utilizatorii virtuali cu toate cererile lor). Pentru proporții se folosește intervalul exact Clopper–Pearson [Clopper și Pearson, 1934].

**Comparațiile multiple** se grupează în familii fixate dinainte — una pentru fiecare ipoteză, una pentru treptele adiacente, una pentru ablația inversă —, iar în fiecare familie se aplică corecția Holm [Holm, 1979]. Un rezultat nesemnificativ nu se interpretează ca dovadă a absenței efectului: se raportează intervalul lui $\hat A_{12}$, iar un interval larg spune doar că datele nu decid.

### 7.9 Scalabilitatea

Scalabilitatea are trei dimensiuni, separate pentru că răspund la întrebări diferite:

| Dimensiune | Configurații | Fixat | Întrebare |
|------------|--------------|-------|-----------|
| Fire | Φ ∈ {1, 2, 4, 8}, cu 8 insule logice | număr fix de generații (2 000), aceeași platformă | accelerarea și eficiența la algoritm fix; determinismul (IE-5) |
| Insule | I = Φ = k ∈ {1, 2, 4, 8}; control cu I = k pe un fir | 300 s | efectul algoritmic al insulelor, separat de paralelism |
| Dimensiunea instanței | configurația completă; T1 și T2 pentru debit | 300 s | panta costului evaluării complete față de cea incrementală |

La algoritm fix, comparația este de tipul „ortodox” din literatura algoritmilor evolutivi paraleli: același algoritm paralel pe 1 și pe Φ procesoare [Alba, 2002]. Se calculează accelerarea $S_\Phi = t_1 / t_\Phi$ și eficiența $E_\Phi = S_\Phi / \Phi$, pe timp real și pe timp CPU. Pentru insule, literatura anticipează în principal un câștig de robustețe — ieșirea din platourile cu violări reziduale —, nu de calitate medie; de aceea se raportează, pe lângă mediană, dispersia (IQR) și fracția de rulări fezabile.

### 7.10 Performanța interactivă și publicarea concurentă

**Scenariul de sarcină.** O versiune de lucru a unei facultăți medii este deschisă, cu modelul în memorie construit (50 de cereri de încălzire ignorate), cu ocuparea externă a celorlalte facultăți încărcată și cu o rulare de generare în paralel pe worker. Sarcina are 20 de utilizatori virtuali concurenți pentru harta de fezabilitate și *what-if* și 5 pentru propunerile top-3, cu pauze de 2–5 s, până la cel puțin 2 000 de cereri pe tip. Țintele sunt 200 de serii alese aleator (*seed* afișat), dintre care 40 ale profesorilor partajați.

**Ce se măsoară.** Pentru fiecare tip de cerere: p50, p95 și p99, cu IC bootstrap pe blocuri pentru p95; IE-6 se decide pe limita superioară a intervalului, nu pe estimarea punctuală. Latența se descompune în rețea și serializare, așteptare și timpul micro-solverului, ca o depășire să poată fi atribuită; latența „la rece”, după invalidarea modelului în memorie, se raportează separat.

**Corectitudinea răspunsurilor.** Pentru fiecare celulă a hărții de fezabilitate, verdictul micro-solverului (verde, galben, roșu) se compară cu evaluarea completă a plasării respective; ținta este 100 % concordanță. Pentru propuneri se raportează fracția țintelor cu cel puțin o propunere fără violări hard noi, iar pe un eșantion se compară cu o căutare exhaustivă cu lanțuri de lungime cel mult 2.

**Publicarea concurentă** repetă de 100 de ori testul din §3.7 și măsoară, pe setul real complet, durata verificării la publicare (N-03, cel mult 5 s la p95) pe 20 de publicări.

### 7.11 Preînregistrarea, reproducerea și arhivarea

**Preînregistrarea.** Înainte de prima rulare, protocolul (ipotezele, testele, pragurile, *seed*-urile, instanțele) se îngheață într-un commit etichetat, al cărui rezumat SHA-256 și dată se publică în arhiva campaniei și, dacă este posibil, pe un registru extern (OSF). Orice abatere se raportează ca abatere, nu se ascunde în rezultate.

**Reproducerea** are două niveluri. *Reproducerea exactă* se obține la număr fix de generații, fără anulare, pe aceeași platformă (arhitectura procesorului, sistemul de operare, versiunea runtime-ului .NET): același instantaneu, același *seed*, aceeași configurație și aceeași versiune a motorului dau același cel mai bun cromozom, bit cu bit, pe orice număr de fire. *Reproducerea statistică* se obține la buget de timp sau pe altă platformă, unde se reproduc distribuțiile, nu rulările individuale; concluziile trebuie să supraviețuiască acestui al doilea nivel.

*Tabelul 13.17 — Elementele care determină o rulare.*

| Element | Cum se fixează |
|---------|----------------|
| Problema | amprenta SHA-256 a instantaneului, în `datasets.lock`; amprenta ocupării externe de referință |
| Configurația | configurația completă a motorului, serializată canonic, cu amprenta ei |
| *Seed*-ul | $1000 + i$; *seed*-urile auxiliare în manifest |
| Codul | tag-ul de versiune și commitul motorului; amprenta imaginii de container |
| Mediul | platforma, setările colectorului de memorie și ale compilatorului, variabilele `DOTNET_*`, descrierea mașinii |
| Analiza | commitul scripturilor, versiunile bibliotecilor, *seed*-ul bootstrap |

**Analiza** este un pipeline determinist (Python, pandas, SciPy), cu versiunile bibliotecilor fixate: validează manifestul și completitudinea, cere ca reevaluarea completă și validatoarele externe să fi trecut, calculează statisticile și testele pe familiile fixate și aplică mecanic regulile de verdict. Fiecare tabel și fiecare figură poartă în metadate amprenta manifestului din care provine, astfel încât o cifră poate fi urmărită până la rulările care au produs-o.

**Arhivarea.** La încheierea campaniei se arhivează, într-un depozit de date cu identificator persistent, citabil: codul (versiunea motorului și a aplicației de experimente, cu imaginea de container), instanțele sintetice cu generatorul și *seed*-urile lui (licența CC BY 4.0), instanțele reale anonimizate (doar după aprobare; altfel doar trăsăturile agregate), rezultatele brute cu jurnalul abaterilor, scripturile de analiză, tabelele și figurile generate și istoricul reglării. Instanțele ITC-2019 și CB-CTT nu se redistribuie; se arhivează scripturile de descărcare și sumele de control. Arhiva vizează cel puțin nivelul „artefacte disponibile” din tipologia reproductibilității în calculul evolutiv [López-Ibáñez et al., 2021].

### 7.12 Amenințările la validitate

| Categorie | Amenințare | Atenuare |
|-----------|------------|----------|
| Internă | defecte de implementare care produc scoruri greșite | reevaluarea fiecărei soluții cu evaluatorul complet; proprietatea „incremental = complet”; rezultat identic T1 = T2 la număr fix de generații |
| Internă | efectul ordinii în scară | ablația inversă, pe care se decide IE-4 |
| Internă | reglarea inegală | buget de reglare egal pentru SA; reglare suplimentară pentru T5; configurația declarată a solverului extern |
| Internă | zgomotul de măsurare (frecvență variabilă, vecini în cloud, compilare JIT) | mașini dedicate, calibrare cu prag de excludere, o rulare pe mașină, timp CPU și unități de lucru raportate |
| Internă | autorul motorului implementează și metodele de referință | SA folosește același evaluator și aceleași mutări; Timefold este cod scris de alți autori, cu modelul verificat constrângere cu constrângere |
| Externă | o singură universitate pilot | setul sintetic pe o grilă de trăsături și instanțele standard; concluziile se formulează pe familii |
| Externă | instanțele sintetice pot fi mai „regulate” decât cele reale | compararea trăsăturilor structurale ale celor două familii |
| Externă | comparabilitatea instanțelor standard | pierderile la import se raportează; rezultatele nu se citesc ca un clasament |
| De construct | $h = 0$ înseamnă fezabilitate față de constrângerile modelate, nu acceptabilitate pentru secretariat | acceptabilitatea se evaluează separat, cu utilizatorii (§8), în spiritul criticii privind acceptarea umană a orarelor generate [McCollum, 2007] |
| De construct | latența de server nu include randarea în browser | un test E2E măsoară separat apariția hărții de fezabilitate în interfață |
| A concluziei | puterea limitată a 30 de rulări | intervale pentru mărimile de efect; lipsa semnificației nu se citește ca lipsă de efect |
| A concluziei | flexibilitatea analizei | protocol preînregistrat; abaterile se raportează |

## 8. Validarea cu utilizatorii

### 8.1 Obiectivele

Un orar fezabil pe care secretariatele nu îl acceptă nu rezolvă problema. Practica cere modele de date complete, un flux de lucru pe etape și acceptare umană [McCollum, 2007]. Evaluarea experimentală (§7) măsoară motorul în condiții controlate; validarea cu utilizatorii readuce platforma în mediul din care au provenit cerințele, printr-un studiu de teren, în spiritul cercetării prin proiectare (*design science*), care cere ca utilitatea, calitatea și eficacitatea unui artefact să fie demonstrate prin evaluare riguroasă [Hevner et al., 2004]. Se urmăresc trei criterii: **utilitatea** (produce un orar pe care secretariatul l-ar publica, economisește timp, sprijină coordonarea), **eficacitatea** (sarcinile cheie se finalizează corect, fără ajutor) și **eficiența** (efort acceptabil: timp pe sarcină, timp până la o versiune fezabilă, ajustări manuale).

*Tabelul 13.18 — Întrebările validării și pragurile de reușită, fixate înaintea colectării.*

| Întrebare | Instrumente | Prag de reușită |
|-----------|-------------|-----------------|
| V1 · Este platforma percepută ca utilizabilă? | SUS | secretariate de facultate: medie ≥ 72; profesori: medie ≥ 68 |
| V2 · Își finalizează utilizatorii sarcinile cheie corect și în timpul țintă? | zece sarcini cronometrate, pe roluri | succes fără ajutor ≥ 90 %; mediana timpului ≤ ținta fiecărei sarcini |
| V3 · Economisește platforma timp față de procesul actual? | metrici din platformă, interviul inițial, chestionarul de utilitate | o versiune fezabilă în cel mult o zi lucrătoare de la datele complete |
| V4 · Au secretariatele încredere în orarul generat? | chestionarul de utilitate și încredere, comparația cu orarul oficial, interviul | scor mediu pe dimensiunea încredere ≥ 4 din 5; orarul declarat publicabil, cu ajustări, de fiecare secretariat |
| V5 · Sprijină fluxul colaborativ rezolvarea conflictelor dintre facultăți? | metricile *threadurilor*, interviul | ≥ 85 % conflicte rezolvate fără escaladare; mediana duratei ≤ 3 zile lucrătoare |

Validarea nu măsoară adoptarea efectivă — publicarea exclusiv prin platformă a orarelor tuturor facultăților —, care se poate observa doar în producție. Pilotul răspunde la întrebarea „poate fi folosită platforma, cu folos, de acești oameni, pe aceste date?”, nu la „va fi folosită?”.

### 8.2 Pilotul „în umbră”

Pilotul se desfășoară „în umbră” (*shadow mode*): facultățile pilot refac în platformă orarul unui semestru deja planificat prin procesul existent, iar rezultatul se compară cu orarul oficial. Alegerea are trei motive: **siguranța** (o eroare a platformei nu poate afecta cursurile, pentru că orarele pilot se publică într-o instalare separată, fără ca studenții să le primească), **comparabilitatea** (există un orar de referință construit de aceleași persoane, pe aceleași date) și **calendarul**. Costul este lipsa presiunii termenului și a reacțiilor la un orar care chiar se aplică.

Pilotul cuprinde trei facultăți alese după diversitatea structurală, nu după volum: un program de licență standard (semestru de 14 săptămâni, discipline săptămânale și la două săptămâni), un program organizat pe module, în limba engleză (module de 7 săptămâni, frecvențe dublate) și un program de master (grupe mici, profesori comuni cu licența). Între ele trebuie să existe cel puțin un cuplaj și profesori comuni, ca fluxul de conflicte dintre facultăți să fie exercitat pe situații reale. Ocuparea sălilor și a profesorilor de către facultățile din afara pilotului se introduce ca rezervări fixe ale SG, deci ca angajamente obișnuite în registru: conflictele dintre facultăți apar doar între facultățile pilot, iar restul universității acționează ca ocupare externă necontestabilă.

*Tabelul 13.19 — Participanții planificați.*

| Rol | Personaj de referință | Număr țintă | Instrumente |
|-----|-----------------------|------------:|-------------|
| Secretariat de facultate | Andrei, Mihaela | 3–6 | sarcini, SUS, chestionarul de utilitate și încredere, interviu inițial și final |
| Secretariatul general | Elena | 1–2 | sarcini, SUS, chestionarul, interviu final |
| Profesori, de preferință comuni mai multor facultăți | Radu | 4–8 | sarcini, SUS, chestionarul (fără itemii de încredere), interviu scurt |
| Studenți ai grupelor pilot | Ioana | 4–8 | sarcini, SUS |
| Decanate | — | opțional, câte unul pe facultate | interviu scurt |

Numerele sunt mici prin natura problemei: o facultate are unul sau doi oameni care construiesc orarul, iar universitatea are un singur secretariat general. Validarea este de profunzime, nu de volum. Administratorul IT este operator al instalării, nu participant.

### 8.3 Instrumentele

| Instrument | Măsoară | Moment |
|------------|---------|--------|
| SUS | utilizabilitatea percepută, scor 0–100 | finalul ultimei sesiuni |
| Sarcini cronometrate | succesul fără ajutor, timpul pe sarcină, erorile | două sesiuni de sarcini |
| Chestionarul de utilitate și încredere | utilitatea, încrederea, transparența deciziilor platformei, intenția de utilizare, timpul economisit estimat | după SUS |
| Interviul semistructurat | procesul actual (inițial), explicații, obstacole, potrivirea cu practica (final) | la început și la final |
| Metricile din platformă | timpul până la o versiune fezabilă, ajustările manuale, conflictele, comparația cu orarul oficial | continuu, extrase la final |

**SUS** este o scală de zece afirmații cu cinci trepte de acord [Brooke, 1996]; scorul se calculează astfel:

$$
\mathrm{SUS} = 2{,}5 \cdot \Big[ \sum_{i \in \{1,3,5,7,9\}} (x_i - 1) + \sum_{i \in \{2,4,6,8,10\}} (5 - x_i) \Big] \in [0, 100]
$$

Pentru că nu există o versiune românească validată a scalei, se folosește o traducere de lucru (traducere independentă de doi traducători, reconciliere, retroversiune și pre-test cognitiv); scorurile se compară cu pragurile ca indicatori, nu ca rezultate pe o scală etalonată.

**Sarcinile cronometrate** sunt zece, fiecare legată de un caz de utilizare cheie (de la căutarea unei săli libere la mutarea unui seminar pe harta de fezabilitate, votul din email și aprobarea unei forțe majore) și fiecare cu o țintă de timp. Se execută fără gândire cu voce tare în timpul cronometrării, ca timpii să fie comparabili cu țintele, pe o copie a versiunii de lucru a propriei facultăți, cu aceeași stare inițială pentru toți.

**Chestionarul de utilitate și încredere** are 17 itemi pe patru dimensiuni (utilitate, încredere, transparență, intenție de utilizare), cu câte un item formulat negativ pe dimensiune, plus două întrebări numerice (timpul economisit estimat, fracția orarului generat păstrată nemodificată). Itemii pornesc de la cauzele de respingere descrise în literatură: lipsa explicațiilor, instabilitatea față de versiunea publicată, nevoia de reparare interactivă. Nu formează o scală validată, deci scorurile se raportează descriptiv.

*Tabelul 13.20 — Metricile obiective din platformă.*

| Metrică | Definiție | Prag |
|---------|-----------|------|
| Timpul până la o versiune fezabilă | de la prima verificare a datelor fără blocante până la prima versiune fără violări hard | ≤ 1 zi lucrătoare |
| Rulări fezabile pe datele pilot | fracția rulărilor încheiate fără violări hard | ≥ 95 % |
| Ajustări manuale | fracția seriilor a căror plasare diferă între versiunea generată aleasă și cea publicată; numărul de mutări din editor | raportat, fără prag |
| Conflicte rezolvate fără escaladare | fracția *threadurilor* închise prin acordul participanților | ≥ 85 % |
| Durata *threadurilor* | mediana și IQR, în zile lucrătoare | mediana ≤ 3 zile |
| Duble rezervări | suprapuneri efective neaprobate în registrul de angajamente | 0 |
| Promptitudinea notificărilor | timpul de la aplicarea unei modificări până la predarea emailului la furnizor și afișarea notificării în aplicație | ≤ 5 min pentru 99 % |
| Comparația cu orarul oficial | violările hard și penalizarea soft pe tip, ferestrele studenților, fracția plasărilor identice, pentru ambele orare | raportat, fără prag |

Comparația cu orarul oficial folosește **același evaluator** pentru ambele orare. Evaluatorul poate raporta în orarul oficial „violări” rezolvate în realitate prin înțelegeri informale neînregistrate; de aceea, fiecare violare hard găsită în orarul oficial se verifică cu secretariatul și se clasifică drept conflict real, excepție informală sau eroare de date.

### 8.4 Etica și protecția datelor

Participarea este voluntară și se bazează pe consimțământul informat, care este și temeiul prelucrării datelor de cercetare (art. 6 alin. (1) lit. (a) GDPR [European Parliament and Council of the European Union, 2016]). Pentru că participanții sunt angajați ai instituției-gazdă, participarea sau refuzul nu se comunică superiorilor, răspunsurile individuale nu sunt accesibile nimănui din universitate în afara echipei de evaluare, studiul evaluează platforma, nu persoanele, iar retragerea se poate face oricând, cu ștergerea datelor la cerere.

Răspunsurile se colectează doar cu un cod de participant; lista de corespondență nume–cod se păstrează separat, criptat. Înregistrările audio se fac doar cu acord separat și se șterg după transcriere; transcrierile se pseudonimizează. Rezultatele se raportează agregat pe rol oricând un grup are mai puțin de trei persoane, iar citatele se atribuie doar rolului. În instalarea pilotului, emailurile pleacă doar către participanții care și-au dat consimțământul; profesorii care nu participă nu primesc emailuri despre un orar care nu se aplică.

### 8.5 Planul de analiză

- **Descriptiv, nu inferențial.** Cu 3–6 secretariate pe rol, testele statistice nu au putere; se raportează, pe rol, media și abaterea standard (SUS, chestionar), mediana și IQR (timpi), proporțiile cu numărul absolut (succes), plus valorile individuale.
- **Regula de decizie, fixată în avans.** Un prag se consideră *atins* dacă limita inferioară a IC 95 % îl depășește, *atins orientativ* dacă media îl depășește, dar intervalul îl include, și *neatins* altfel.
- **Comparațiile** cu orarul oficial și cu procesul actual se fac pe facultate, cu diferențe absolute și relative.
- **Analiza tematică** a interviurilor combină o grilă deductivă (temele ghidului) cu coduri inductive; un subset de transcrieri se codifică independent de o a doua persoană.
- **Integrarea** pune față în față, pentru fiecare întrebare, rezultatul cantitativ și temele calitative care îl confirmă, îl nuanțează sau îl contrazic. Un scor SUS bun alături de multe ajutoare în sarcini, sau o încredere declarată mare alături de multe ajustări manuale, sunt semnale pe care niciun instrument nu le-ar da singur.

## 9. Cum se vor citi rezultatele

Interpretarea rezultatelor posibile se fixează dinainte, pentru că un rezultat nefavorabil interpretat după ce a fost văzut tinde să fie explicat, nu raportat.

- **Fezabilitatea (IE-1).** Dacă eșecurile se concentrează pe anumite instanțe sintetice, trăsăturile lor (ocupare 85 %, 8 facultăți, partajare 30 %) indică regiunea dificilă a spațiului instanțelor. Dacă apar pe datele reale, cauza se caută întâi în verificarea preliminară a datelor și în ordinea facultăților: o subproblemă poate fi infezabilă din date sau din ordinea publicării, iar analiza cu ordinea inversă le deosebește.
- **Competitivitatea (IE-2).** Literatura face plauzibile ambele deznodăminte. Dacă SA pe 8 lanțuri egalează configurația completă, concluzia corectă este că valoarea populației nu stă în calitatea medie, ci, eventual, în robustețe (dispersie mai mică, fezabilitate mai frecventă) sau în diversitatea alternativelor; ipoteza nu se reformulează. O distanță mare față de cele mai bune rezultate cunoscute pe ITC-2019 și CB-CTT este așteptată și se raportează fără a fi minimizată.
- **Componentele (IE-3, IE-4).** Dacă scoaterea evaluării incrementale degradează mai mult decât scoaterea căutării locale, IE-4 este infirmată, iar lectura este că, sub un buget scurt, ingineria evaluării contează mai mult decât orice operator. O contribuție nulă a recombinării sau a insulelor se raportează ca atare: fără recombinare, populația funcționează ca un set de căutări locale paralele cu selecție; fără efect al insulelor pe un fir, ele rămân justificate de determinism și de folosirea celor 8 vCPU.
- **Ocuparea externă (T8).** Zero conflicte între facultăți în regimul de produs este aproape garantat prin construcție; partea informativă este prețul descompunerii și numărul rundelor de republicare. Un preț mare ar arăta că ordinea publicării dezavantajează facultățile care publică ultimele.
- **Interactivitatea (IE-6).** Descompunerea latenței arată unde se pierde timpul: așteptare sau rețea (arhitectură), la rece (păstrarea modelului în memorie după publicări) sau propuneri cu lanțuri (bugetul căutării).
- **Publicarea concurentă.** Are un singur rezultat acceptabil: zero suprapuneri. Orice suprapunere este un defect, nu o variabilitate statistică.

## 10. Rezultate

> **Stadiu: în așteptare.** Campania experimentală și pilotul au loc după implementare. Tabelele de mai jos fixează doar structura raportării; nu conțin și nu vor conține valori până la încheierea campaniei. Abaterile de la protocol, dacă există, se enumeră la începutul secțiunii.

### 10.1 Instanțele

Se raportează trăsăturile măsurate ale seturilor reale (numărul de facultăți, serii, săli, profesori, procentul de profesori partajați, grupe-frunză, procentul de serii la două săptămâni și modulare, cuplaje, gradul de ocupare a sălilor, densitatea conflictelor), mașina de referință declarată și rezultatele calibrării flotei.

| Instanță | Facultăți | Serii | Săli | Profesori partajați (%) | Serii neuniforme (%) | Ocupare săli (%) | Densitatea conflictelor |
|----------|----------:|------:|-----:|------------------------:|---------------------:|-----------------:|------------------------:|
| `rau-small` | — | — | — | — | — | — | — |
| `rau-medium` | — | — | — | — | — | — | — |
| `rau-full` | — | — | — | — | — | — | — |

### 10.2 Verdictele ipotezelor

| Ipoteză | Enunț prescurtat | Verdict | Instanțele sau familiile pe care nu se verifică |
|---------|------------------|---------|-------------------------------------------------|
| IE-1 | fracția de rulări fezabile ≥ 0,95 pe fiecare familie, în ≤ 300 s | în așteptare | — |
| IE-2 | domină SA la resurse egale pe cel puțin jumătate din instanțe | în așteptare | — |
| IE-3 | debitul evaluării crește de peste 10 ori cu evaluarea incrementală | în așteptare | — |
| IE-4 | scoaterea căutării locale pe descendenți produce cea mai mare degradare | în așteptare | — |
| IE-5 | rezultat identic pe 1, 2, 4 și 8 fire, pe aceeași platformă | în așteptare | — |
| IE-6 | ≤ 300 ms p95 (hartă, *what-if*) și ≤ 2 s p95 (top-3) | în așteptare | — |

### 10.3 Celelalte rezultate ale evaluării

Se vor raporta, în această ordine: configurația reglată și rezultatul verificării ei la bugetul complet; corespondența cu formatul ITC-2019 (fracția claselor importate exact, aproximate și excluse) și costul testului de suprapunere; fezabilitatea și timpul până la fezabilitate, cu graficele *time-to-target*; scara de ablații și ablația inversă, cu diagrama diferenței critice; comparația cu metodele de referință; benchmark-urile publice; scalabilitatea și determinismul; performanța interactivă și publicarea concurentă; replanificarea.

### 10.4 Rezultatele validării cu utilizatorii

| Întrebare | Rezultat | Prag | Stare |
|-----------|----------|------|-------|
| V1 · Utilizabilitatea percepută (SUS) | — | SF ≥ 72; profesori ≥ 68 | în așteptare |
| V2 · Sarcinile cheie | — | succes ≥ 90 %; timpi ≤ ținte | în așteptare |
| V3 · Timpul economisit | — | versiune fezabilă ≤ 1 zi lucrătoare | în așteptare |
| V4 · Încrederea | — | ≥ 4 din 5; orar declarat publicabil | în așteptare |
| V5 · Coordonarea între facultăți | — | ≥ 85 % fără escaladare; mediana ≤ 3 zile | în așteptare |

### 10.5 Testarea produsului

Pentru fiecare etapă de livrare se întocmește un raport de încheiere a testării, după ISO/IEC/IEEE 29119-3: ce s-a testat, rezultatele pe nivel, defectele deschise și acceptările de risc, abaterile de la plan și starea criteriilor de ieșire (§6.1). Rapoartele, împreună cu rezultatul testului de penetrare dinaintea pilotului (vezi [Securitate](11-securitate.md)), se adaugă aici după implementare.
