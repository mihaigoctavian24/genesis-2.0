# Arhitectura

Capitolul descrie arhitectura platformei GENESIS 2.0: forțele care o modelează, principiile care decurg din ele, contextul sistemului, containerele și componentele, felul în care acestea colaborează în fluxurile esențiale (generarea, ajustarea interactivă, publicarea), variantele de instalare, stack-ul tehnologic și deciziile de arhitectură care au fixat forma de ansamblu. Este capitolul de referință pentru oricine vrea să înțeleagă „unde stă ce” în sistem; modelul de date este detaliat în [Modelul de date](05-modelul-de-date.md), algoritmul în [Algoritmul](06-algoritmul.md), interfețele externe în [API și timp real](10-api-si-timp-real.md), iar securitatea în [Securitate](11-securitate.md).

Descrierea urmează standardul ISO/IEC/IEEE 42010 pentru descrierile de arhitectură [ISO/IEC/IEEE, 2022b]: părți interesate și preocupări, vederi, raționament. Vederile combină modelul C4 al lui Simon Brown (context, containere, componente), ușor de citit de toate părțile interesate, cu modelul 4+1 [Kruchten, 1995], care separă vederea logică, a proceselor, de dezvoltare și fizică și le leagă prin scenarii. Atributele de calitate sunt formulate ca scenarii măsurabile, după metoda lui [Bass et al., 2021].

Abrevieri folosite în capitol: **SG** — secretariatul general, care gestionează resursele comune ale universității (săli, calendar); **SF** — secretariatul unei facultăți; **API** — interfața de programare a platformei (*Application Programming Interface*); **GA** — algoritmul genetic; ***worker*** — procesul separat care execută generarea orarelor.

> **Stadiu:** arhitectura este proiectată complet; implementarea urmează. Capitolul descrie sistemul așa cum este proiectat. Țintele de performanță citate sunt cerințe, nu rezultate măsurate.

## 1. Forțe, principii și stiluri

### 1.1 Forțele care modelează arhitectura

Cerințele platformei (catalogul complet este în [Cerințe](02-cerinte.md)) conțin cinci forțe care, luate împreună, exclud majoritatea arhitecturilor obișnuite pentru aplicațiile web de gestiune.

1. **Calculul greu și lung.** O generare pentru o facultate medie, cu 300–900 de serii de întâlniri, folosește toate nucleele unei mașini timp de câteva minute (N-01: cel mult 5 minute la percentila 95 pe 8 procesoare virtuale dedicate, cu 0 violări hard în cel puțin 95 % din rulări). Un astfel de calcul nu poate rula în procesul care servește cererile utilizatorilor fără să le degradeze pe toate.
2. **Interactivitatea pe același model.** Editorul de orar cere, la fiecare ridicare a unui card, o *hartă de fezabilitate* în cel mult 300 ms, iar propunerile de rezolvare a unui conflict în cel mult 2 s (N-02, R-05, R-15). Aceste răspunsuri trebuie calculate cu aceleași reguli ca generarea; altfel, editorul ar declara fezabilă o mutare pe care publicarea o respinge.
3. **Concurența dintre facultăți autonome.** Fiecare facultate își generează, editează și publică orarul în ritmul ei (R-19), dar sălile, profesorii comuni și grupele din disciplinele cuplate sunt partajate. Facultățile nu pot fi serializate pe tot parcursul planificării — una ar aștepta după alta săptămâni întregi —, dar nici nu pot publica fără coordonare.
4. **Integritatea absolută a ocupării.** Dubla rezervare a unei săli sau a unui profesor, precum și suprapunerea a două activități ale aceleiași grupe fără o excepție aprobată formal, trebuie să fie imposibile „în orice condiții”, inclusiv în prezența unui defect în codul aplicației (N-04).
5. **Instalarea flexibilă sub constrângeri de confidențialitate.** Platforma trebuie să poată rula în cloud, în Uniunea Europeană, sau integral în infrastructura universității, cu aceleași artefacte (T-08), prelucrând un minim de date personale (N-06).

### 1.2 Principiile

Din aceste forțe derivă șase principii arhitecturale. Fiecare este realizat de una sau mai multe decizii de arhitectură, rezumate în [secțiunea 10](#10-decizii-de-arhitectură).

| ID | Principiu | Forța căreia îi răspunde | Decizii |
|----|-----------|--------------------------|---------|
| PA-1 | O instalare deservește o singură universitate; facultățile sunt partiții logice ale aceleiași baze de date. | confidențialitate, simplitatea modelului | ADR-0001 |
| PA-2 | Resursele comune sunt ale universității, deciziile sunt ale facultăților. | concurența dintre facultăți | ADR-0004, ADR-0005 |
| PA-3 | API-ul este singura sursă de adevăr și singurul punct de scriere; *workerul* scrie doar rezultatul rulării lui. | integritate, securitate | ADR-0002, ADR-0006 |
| PA-4 | Calculul greu este asincron și izolat, pe un *snapshot* (instantaneu) imutabil al problemei. | calculul lung, reproductibilitate | ADR-0002, ADR-0004, ADR-0007 |
| PA-5 | Invarianții critici sunt garantați de baza de date, nu doar de aplicație. | integritate | ADR-0005, ADR-0014 |
| PA-6 | Același evaluator peste tot: generare, micro-solver, mutarea prin tragere (*drag & drop*), publicare. | interactivitate pe același model | ADR-0002, ADR-0013 |

Principiul PA-2 are o consecință care traversează tot sistemul: sălile, calendarul academic și profesorii aparțin universității (deci secretariatului general sau tuturor facultăților la care predă profesorul), iar fiecare facultate decide orarul propriilor discipline. Conflictele dintre facultăți nu se rezolvă tacit, de un algoritm global, ci prin discuții explicite între părți, cu propuneri validate automat ([Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).

### 1.3 Stilurile alese

**Monolitul modular.** API-ul este un singur proces, împărțit în paisprezece module cu date și interfețe proprii. Alternativa evidentă, microserviciile, a fost respinsă din două motive. Operațiile centrale ale domeniului — publicarea unui orar, aplicarea unei propuneri acceptate într-o discuție de conflict — ating în aceeași clipă datele mai multor module (versiunea orarului, ocurențele, angajamentele, discuția, auditul) și trebuie să fie atomice. Într-un monolit ele sunt o singură tranzacție ACID, după tiparul *Unit of Work* (unitate de lucru) [Fowler, 2002]; distribuite pe servicii, ar cere tranzacții compensatorii și ar accepta, cel puțin temporar, stări inconsistente tocmai acolo unde N-04 cere garanție absolută. Al doilea motiv este costul operațional: o universitate nu are o echipă care să întrețină zeci de servicii. Prețul este riscul eroziunii granițelor dintre module, tratat prin reguli de dependență verificate automat ([§5.4](#54-proiectele-și-regulile-de-stratificare)).

**Procesul de calcul separat.** Generarea rulează într-un *worker* distinct, alimentat de o coadă durabilă de *joburi* (sarcini asincrone). Workerul nu are porturi de intrare și nu cunoaște modelul de persistență al API-ului: primește doar identificatorul unei rulări, citește snapshotul problemei din baza de date și scrie rezultatul ca versiune nouă de orar. Separarea izolează calculul de cererile interactive și permite găzduirea workerului pe o mașină cu nuclee dedicate sau chiar în rețeaua universității.

**Snapshotul imutabil cu ocupare externă.** O rulare nu lucrează pe baza de date vie, ci pe un instantaneu construit de API la pornire, care conține, pe lângă problema facultății, **ocuparea externă**: angajamentele publicate ale celorlalte facultăți, rezervările SG, disciplinele cuplate planificate de alții și indisponibilitățile profesorilor. Snapshotul, împreună cu *seed*-ul (sămânța) generatorului de numere aleatoare, face rularea repetabilă identic (N-08), iar faptul că el conține doar identificatori și numere, fără nume de persoane, face posibilă rularea workerului oriunde (N-06).

**Evenimentele de domeniu.** Modulele comunică prin apeluri în proces spre modulele de pe niveluri inferioare și prin evenimente de domeniu spre cele superioare. Evenimentele au două faze: gestionarii „înainte de *commit*” rulează în tranzacția care le-a produs și scriu date proprii (notificări, rânduri de *outbox* pentru email, audit), iar gestionarii „după commit” publică pe canalul de timp real, invalidează cache-uri și pun joburi în coadă. Un eveniment al unei tranzacții anulate nu ajunge niciodată la utilizatori. Spre exterior, aceeași idee ia forma *outbox*-ului tranzacțional: emailurile sunt rânduri scrise în tranzacția de business și trimise ulterior, cu reîncercări idempotente, ceea ce oferă livrarea „cel puțin o dată” fără pierderi [Kleppmann, 2017].

**Un singur evaluator.** Biblioteca `Genesis.Scheduling` conține modelul problemei, masca de săptămâni, constrângerile și evaluatorul incremental; ea este folosită de motorul memetic din worker, de micro-solverul din API și de reverificarea de la publicare. Nucleul este o bibliotecă pură, fără nicio dependență de infrastructură, în spiritul arhitecturii hexagonale: infrastructura depinde de nucleu, niciodată invers. O celulă verde în editor nu poate deveni conflict la publicare decât dacă s-a schimbat între timp ocuparea externă, iar o constrângere nouă se adaugă într-un singur loc.

## 2. Atributele de calitate

Atributele de calitate relevante sunt specificate prin scenarii concrete, fiecare cu sursă, stimul, artefact, mediu, răspuns și măsura răspunsului [Bass et al., 2021]. Tabelul reține scenariile care au determinat cele mai multe decizii.

| ID | Atribut | Stimul | Răspuns | Măsura răspunsului |
|----|---------|--------|---------|--------------------|
| QS-01 | Performanță (N-01) | SF pornește generarea pentru o facultate cu 300–900 de serii | rularea produce o versiune de lucru (*draft*) și raportează progresul | ≤ 5 min p95 pe 8 vCPU; 0 violări hard în ≥ 95 % din rulări; ≤ 4 actualizări de progres pe secundă |
| QS-02 | Performanță (N-02) | SF ridică un card în editor | harta de fezabilitate apare peste grilă | ≤ 300 ms p95 pentru hartă și pentru *what-if*; ≤ 2 s pentru primele trei propuneri |
| QS-03 | Performanță (N-03) | SF publică orarul facultății | verificarea cross-facultate și materializarea se încheie | ≤ 5 s pentru o facultate |
| QS-04 | Integritate (N-04) | două SF și SG scriu concurent pe aceeași sală și același interval | cel mult o scriere reușește, celelalte sunt refuzate cu raport | 0 suprapuneri active fără forță majoră aprobată, chiar și cu un defect în verificarea din aplicație |
| QS-08 | Reproductibilitate (N-08) | o rulare este reluată pe snapshotul și seed-ul ei, pe alt număr de fire | se obține același cel mai bun orar | identitate bit cu bit, pe aceeași platformă |
| QS-09 | Disponibilitate (N-09) | workerul cade sau este oprit la un *deploy* în timpul unei rulări | rularea este marcată întreruptă și repusă în coadă | nicio rulare pierdută; detectare după 5 min fără semnal de viață; cel mult 3 reluări automate |
| QS-10 | Disponibilitate | Redis devine indisponibil | progresul în timp real se degradează, nimic durabil nu se pierde | 0 joburi sau notificări pierdute |
| QS-11 | Securitate (R-22, T-02) | un defect de autorizare în API încearcă să scrie în orarul altei facultăți | scrierea este refuzată de baza de date și auditată | 0 scrieri în orarul altei facultăți în afara contextelor de sistem auditate |
| QS-15 | Testabilitate (T-10) | evaluatorul incremental este modificat | testele pe proprietăți compară evaluarea incrementală cu cea completă pe mii de mutări | orice divergență oprește build-ul; testele rulează fără bază de date |

Patru scenarii au prioritate maximă atât ca importanță, cât și ca risc tehnic: QS-01, QS-02, QS-08 și QS-15. Toate privesc motorul și evaluatorul, ceea ce explică de ce nucleul de calcul are cel mai strict regim de izolare din arhitectură. Integritatea (QS-04) este critică, dar riscul ei tehnic este mediu, pentru că mecanismul care o garantează — o constrângere de excludere în PostgreSQL — este bine înțeles; riscul se mută în performanța publicării (QS-03), care trebuie să rămână sub 5 secunde deși scrie zeci de mii de rânduri.

Tacticile alese pentru aceste scenarii sunt prezentate pe parcursul capitolului. Tensiunile dintre ele au fost rezolvate explicit: interactivitatea cere ca micro-solverul să ruleze în procesul API, aproape de date, ceea ce concurează cu disponibilitatea API-ului pentru ceilalți utilizatori, de aceea micro-solverul are un planificator de calcul dedicat, cu limită de concurență; integritatea cere serializarea publicărilor, ceea ce limitează paralelismul, de aceea serializarea privește doar etapa atomică, scurtă, nu și raportul de prepublicare; confidențialitatea și instalarea flexibilă se împacă prin snapshotul fără date personale.

## 3. Contextul sistemului (C4, nivelul 1)

### 3.1 Actorii

| Actor | Ce face în GENESIS 2.0 | Vederea principală |
|-------|------------------------|--------------------|
| **Secretariat general (SG)** | Gestionează clădirile, sălile, dotările și calendarul academic (semestre, săptămâni didactice, module, vacanțe); rezervă săli pentru evenimente și examene; decide cererile de forță majoră; vede toate conflictele. | Registrul sălilor, calendarul universitar, coada cererilor de forță majoră. |
| **Secretariat de facultate (SF)** | Gestionează programele, grupele, disciplinele, ofertele și cuplajele; introduce restricții; rulează generarea; ajustează orarul prin tragere; publică; participă la discuțiile de conflict. | Editorul de orar, ecranul de rulare, lista conflictelor. |
| **Decanat** | Urmărește orarul facultății; comentează și urmărește discuțiile care o ating, fără să voteze; aprobă forța majoră pentru grupele facultății, dacă instituția configurează dubla aprobare. | Vederea facultății, coada de forță majoră, jurnalul de audit al facultății. |
| **Profesor** | Își vede orarul la toate facultățile; își declară disponibilitatea recurentă și indisponibilitățile punctuale; votează propunerile de rezolvare. | „Orarul meu”, disponibilitatea, conflictele proprii. |
| **Student** | Își vede orarul grupei, cu cont; se abonează la calendar printr-un flux ICS personal. | Orarul grupei (doar citire). |
| **Administrator tehnic** | Utilizatori, roluri, setări instituționale (inclusiv domeniile de email permise), configurarea autentificării, operarea. | Consola de administrare. |

Toate vederile sunt în aceeași aplicație web, separate pe zone de rută per rol și protejate pe rol în API ([Interfața](09-interfata.md), [Securitate](11-securitate.md)).

### 3.2 Diagrama de context

Diagrama prezintă GENESIS 2.0 ca o cutie neagră, cu persoanele care îl folosesc și cu sistemele externe de care depinde.

```mermaid
flowchart LR
    classDef external fill:#eeeeee,stroke:#666666,stroke-dasharray: 4 2
    classDef system fill:#dbe8f6,stroke:#1f4e79
    SG["«person»<br/>Secretariat general<br/>săli, calendar, rezervări, forță majoră"]
    SF["«person»<br/>Secretariat de facultate<br/>date, generare, editare, publicare"]
    DE["«person»<br/>Decanat<br/>urmărire, comentarii,<br/>aprobare configurabilă"]
    PR["«person»<br/>Profesor<br/>disponibilitate, orarul meu, vot"]
    ST["«person»<br/>Student<br/>orarul grupei"]
    AD["«person»<br/>Administrator<br/>utilizatori, roluri, operare"]
    G["«software system»<br/>GENESIS 2.0<br/>generarea și gestionarea colaborativă<br/>a orarelor universității"]
    IDP["«external system»<br/>Furnizor de identitate<br/>Supabase Auth: email instituțional,<br/>parolă sau cod pe email"]
    MAIL["«external system»<br/>Resend<br/>email tranzacțional"]
    CAL["«external system»<br/>Calendare personale<br/>Google, Outlook, Apple"]
    SRC["«external system»<br/>Surse de date existente<br/>fișiere Excel și CSV"]
    PUSH["«external system»<br/>Servicii de push<br/>ale browserelor"]
    SG -- "gestionează resursele, aprobă excepții · HTTPS" --> G
    SF -- "construiește și publică orarul · HTTPS, WebSocket" --> G
    DE -- "urmărește orarul și discuțiile · HTTPS, WebSocket" --> G
    PR -- "își vede orarul, votează · HTTPS" --> G
    ST -- "își vede orarul · HTTPS" --> G
    AD -- "administrează · HTTPS" --> G
    G -- "validează JWT cu JWKS · HTTPS" --> IDP
    G -- "trimite emailuri · HTTPS" --> MAIL
    MAIL -- "stări de livrare · webhook HTTPS" --> G
    MAIL -- "livrează emailuri" --> PR
    CAL -- "citește fluxul ICS · HTTPS" --> G
    PR -. "își consultă orarul" .-> CAL
    ST -. "își consultă orarul" .-> CAL
    SRC -. "fișiere exportate" .-> SF
    G -- "notificări Web Push · HTTPS, VAPID" --> PUSH
    PUSH -. "livrează notificări" .-> PR
    PUSH -. "livrează notificări" .-> ST
    class G system
    class IDP,MAIL,CAL,SRC,PUSH external
```

Sistemele externe sunt cinci și toate comunică prin interfețe standard. Furnizorul de identitate (Supabase Auth, cu emailul instituțional și parolă sau cod pe email, doar de pe domeniile permise ale instituției; ADR-0017) este folosit doar prin protocolul OpenID Connect (OIDC): API-ul validează local *tokenul* JWT (*JSON Web Token*) [Jones et al., 2015] cu cheile publice ale emitentului (JWKS), iar rolurile utilizatorilor **nu** sunt în token, ci în baza aplicației. Serviciul de email primește mesaje deja randate, le livrează și trimite înapoi, prin *webhook*, stările de livrare. Calendarele personale citesc fluxuri iCalendar (ICS) [Desruisseaux, 2009]. Fișierele Excel și CSV exportate din sursele existente ajung la secretariate, care le încarcă prin aplicație. Serviciile de push sunt cele ale browserelor (Google, Mozilla, Apple), apelate prin protocolul standard Web Push, cu chei VAPID: platforma le trimite notificări criptate pentru dispozitivele abonate, fără un furnizor intermediar (ADR-0015).

Contează și ce lipsește din diagramă. Nu există o integrare directă cu un sistem de școlaritate: planurile de învățământ se importă din fișiere. Nu există nicio cale de la browser direct la baza de date. Absența acestei căi este o decizie, nu o omisiune: platforma Supabase oferă un API REST generat automat peste tabele, protejat de securitatea la nivel de rând, dar folosirea lui ar fi împărțit regulile de autorizare între SQL și C# (ADR-0006).

## 4. Containerele (C4, nivelul 2)

### 4.1 Diagrama de containere

Sistemul are șase containere proprii — unități executabile sau de stocare desfășurate separat — și aceleași sisteme externe (diagrama le omite pe cele care nu comunică direct cu un container: sursele de date ajung prin fișiere încărcate de secretariate).

```mermaid
flowchart TB
    classDef external fill:#eeeeee,stroke:#666666,stroke-dasharray: 4 2
    classDef store fill:#f3f0e0,stroke:#7a6a2a
    U["«person»<br/>Utilizatori<br/>SG, SF, decanat, profesori, studenți, administrator"]
    subgraph GEN["GENESIS 2.0"]
        WEB["«container»<br/>Aplicația web<br/>Next.js 16, React 19, TypeScript<br/>interfața pe roluri, editorul de orar"]
        API["«container»<br/>API platformă<br/>ASP.NET Core 11, EF Core 11, SignalR<br/>monolit modular, singurul punct de scriere"]
        WRK["«container»<br/>Worker de generare<br/>.NET 11 Worker Service<br/>algoritmul memetic, reparări mari"]
        PG[("«container»<br/>Baza de date<br/>PostgreSQL, schema genesis<br/>sursa de adevăr, registrul de angajamente")]
        Q[("«container»<br/>Coada de joburi<br/>Hangfire pe PostgreSQL<br/>generation, solver, default, notifications")]
        RD[("«container»<br/>Redis 8<br/>progres, anulare, backplane, cache")]
    end
    AUTH["«external system»<br/>Furnizor de identitate<br/>OIDC"]
    RS["«external system»<br/>Resend"]
    CAL["«external system»<br/>Calendare personale"]
    PSH["«external system»<br/>Servicii de push"]
    U -- "folosește · HTTPS" --> WEB
    WEB -- "login, reîmprospătare sesiune · HTTPS" --> AUTH
    WEB -- "comenzi și interogări · REST/JSON, Bearer JWT" --> API
    WEB <-. "evenimente subțiri · SignalR peste WSS" .-> API
    API -- "validează JWT · JWKS în cache" --> AUTH
    API -- "citire și scriere · rol genesis_api" --> PG
    API -- "pune joburi, procesează default și notifications" --> Q
    WRK -- "preia joburi generation și solver" --> Q
    WRK -- "citește snapshot, scrie versiunea draft · rol genesis_worker" --> PG
    WRK -- "PUBLISH progres, citește semnalul de anulare" --> RD
    API <-- "SUBSCRIBE progres, anulare, backplane, cache roluri" --> RD
    API -- "trimite emailuri · HTTPS" --> RS
    RS -. "webhook de livrare · HTTPS" .-> API
    CAL -- "flux ICS · HTTPS GET" --> API
    API -- "notificări Web Push · HTTPS" --> PSH
    PSH -. "notificare pe dispozitiv" .-> U
    class AUTH,RS,CAL,PSH external
    class PG,Q,RD store
```

### 4.2 Catalogul containerelor

| Container | Tehnologie | Responsabilitate | Ce nu face |
|-----------|------------|------------------|------------|
| Aplicația web | Next.js 16, React 19, TypeScript, Tailwind CSS 4, shadcn/ui, TanStack Query, Serwist | interfața pe roluri, editorul de orar, ecranul de rulare, vederile calendaristice; bilingvă (română și engleză); instalabilă ca PWA, cu orarul propriu citit offline | nu are logică de business, nu ține secrete în afara sesiunii, nu citește direct baza de date |
| API platformă | ASP.NET Core 11, EF Core 11 cu Npgsql, SignalR, Hangfire | toate citirile și scrierile; autorizarea; micro-solverul și raportul de prepublicare; publicarea; notificările (în aplicație, email, push); importul și exportul | nu rulează algoritmul genetic |
| Worker de generare | .NET 11 Worker Service, Hangfire server | rulările algoritmului memetic și reparările mai grele decât un *what-if* sincron | nu servește cereri HTTP; nu scrie decât rezultatul rulării |
| Baza de date | PostgreSQL, schema `genesis` | sursa de adevăr; invarianții critici; registrul de angajamente | nu este expusă browserului |
| Coada de joburi | Hangfire 1.8 cu stocare PostgreSQL, schema `hangfire` | joburile durabile ale API-ului și ale workerului | nu transportă date, doar identificatori |
| Redis | Redis 8 (sau Valkey, compatibil) | canalele de progres, semnalele de anulare, *backplane*-ul SignalR, cache-ul de roluri și de interogări | nu ține nicio dată durabilă |

Coada de joburi este stocată în aceeași instanță PostgreSQL, într-o schemă separată, dar apare ca un container distinct pentru că are o semantică proprie — durabilitate, preluare exclusivă a unui job de către un singur server, stare vizibilă — și doi consumatori diferiți: API-ul procesează cozile `default` și `notifications`, iar workerul cozile `generation` și `solver`.

Alegerea cozii merită justificată, pentru că o arhitectură clasică ar fi pus coada în Redis. Stocarea Redis oficială a Hangfire este comercială, o coadă proprie peste Redis Streams ar fi fost cod de scris și de operat, iar o coadă în Redis ar fi transformat Redis într-o componentă cu date durabile, deci cu backup și înaltă disponibilitate. Cu coada în PostgreSQL, Redis poate fi golit oricând fără pierderi, iar căderea lui degradează doar progresul în timp real, nu și funcționarea platformei (ADR-0007).

### 4.3 Protocoalele dintre containere

Protocoalele urmează câteva reguli simple:

- **între API și worker nu există niciun apel direct.** API-ul scrie rularea împreună cu un rând de *outbox*, iar după commit un dispecer pune în coadă un job care conține doar identificatorul rulării; tot conținutul vine din tabela snapshoturilor. Progresul circulă invers, prin Redis, la cel mult patru evenimente pe secundă, iar starea durabilă a rulării stă în baza de date;
- **evenimentele SignalR sunt „subțiri”** — identificatorul și natura schimbării —, iar clientul recitește datele prin REST, ceea ce păstrează o singură cale de autorizare pentru citiri (ADR-0008);
- **aplicația web nu vorbește cu baza de date.** Ea folosește furnizorul de identitate doar pentru sesiune; toate datele trec prin API, cu un client TypeScript generat din documentul OpenAPI al API-ului;
- **workerul inițiază toate conexiunile.** El nu are porturi deschise, deci poate fi găzduit într-o rețea care nu acceptă conexiuni de intrare.

## 5. Componentele

### 5.1 Aplicația web

Aplicația web este o singură aplicație Next.js (App Router), cu zone de rută pe roluri. Grupurile de rute care nu apar în adresă se folosesc doar pentru *layout* (autentificare, pagina publică de confirmare a acțiunilor din email, aplicația propriu-zisă), iar zonele rolurilor au segmente reale de adresă, în română, fără diacritice: `/sg/…`, `/f/[facultate]/…`, `/profesor/…`, `/student/…`, `/decanat/[facultate]/…`, `/admin/…`. Entitățile partajate între roluri, cum sunt discuțiile de conflict (`/conflicte/[thread]`) și notificările, au o singură adresă canonică.

Componentele cu cea mai mare greutate sunt:

- **editorul de orar**, inima produsului: o grilă săptămânală proprie (zile × ore), construită cu CSS grid și `dnd-kit`, cu filtre pe an, serie, grupă, profesor, sală sau clădire. Fiecare card afișează insignele recurenței (`S` săptămânal, `I`/`P` săptămâni impare/pare, `M1`/`M2` modul, `×2` a doua întâlnire din săptămână). La începutul unei trageri, interfața cere API-ului harta de fezabilitate a seriei și o suprapune peste grilă (celule verzi, galbene, roșii); mutările se salvează imediat în versiunea de lucru, cu actualizare optimistă și confirmare prin SignalR; colegii conectați văd cine mai editează și ce card ține „în mână” (ADR-0011);
- **ecranul de rulare**, care face vizibilă evoluția algoritmului: un grafic actualizat în timp real, cu două panouri pe aceeași axă a timpului — sus, conflictele hard ale celui mai bun individ; jos, scorul celui mai bun individ și scorul mediu, desenate abia din momentul în care există o soluție fezabilă —, plus generația, timpul, insula conducătoare și o hartă de căldură a conflictelor;
- **vederile calendaristice** (orarul meu, orarul grupei, ocuparea unei săli într-o săptămână anume), construite cu `react-big-calendar` peste ocurențele materializate; aici tragerea mută o singură ocurență, iar o mutare care atinge resursele altei părți devine propunere într-o discuție, nu modificare directă.

Paginile de citire sunt componente de server care cer datele de la API cu tokenul utilizatorului; ecranele interactive sunt componente de client cu TanStack Query. Next.js nu conține logică de business și nu ține secrete. Ecranele și interacțiunile sunt descrise în [Interfața](09-interfata.md).

**Fluxul de încărcare.** Toate ecranele urmează același tipar de încărcare a datelor, fixat de ADR-0015 și măsurat de N-10:

1. **Scheletul static.** Cadrul paginii (navigarea, antetul) se prerandează, iar datele dinamice sosesc în *streaming*, în regiuni `Suspense`, cu stări de încărcare care nu deplasează conținutul.
2. **O cerere pe ecranul-tablou.** Ecranele „acasă” ale rolurilor (tabloul secretariatului general, cel al facultății, săptămâna profesorului și a studentului) cer datele printr-un singur endpoint agregat al API-ului, care rulează în paralel interogările independente și răspunde cu `ETag`; pe celelalte ecrane, cererile independente pornesc în paralel, fără cascade.
3. **Cache pe două niveluri.** Pe serverul Next.js, datele care se schimbă rar (calendarul, grilele orare, sălile, structura academică) se păstrează în cache cu etichete invalidate de evenimentele de domeniu. În browser, TanStack Query ține fiecare tip de resursă cu o durată de valabilitate declarată într-un singur loc, primește datele deja încărcate pe server, fără a le cere a doua oară, și le invalidează la evenimentele SignalR, nu prin interogare periodică (*polling*).
4. **Preîncărcarea.** Legăturile vizibile se preîncarcă implicit; pentru ecranele grele (editorul, generarea, discuția de conflict), datele se cer deja la intenția de navigare (trecerea mouse-ului sau focusul pe legătură).
5. **Pachete mici.** Codul se împarte pe rute, iar componentele grele (grila editorului, graficele generării, harta de căldură) se încarcă la cerere.

**Aplicația instalabilă.** Aplicația web este o aplicație web progresivă (*progressive web app*, PWA): un manifest și un *service worker* (Serwist) o fac instalabilă pe telefon și pe desktop și servesc din cache scheletul și resursele statice. Orarul propriu al profesorului și al studentului se păstrează local (cache-ul TanStack Query persistat în IndexedDB) și se poate citi fără rețea, marcat cu data ultimei actualizări. Fără rețea nu se scrie nimic: acțiunile care modifică date cer conexiune.

### 5.2 API-ul platformei

API-ul este un monolit modular ASP.NET Core 11, cu *minimal APIs* grupate pe module, EF Core 11 pentru persistență, SignalR pentru timp real, Hangfire pentru joburi, Serilog și OpenTelemetry pentru observabilitate, FluentValidation pentru validare, ClosedXML și PDFsharp/MigraDoc pentru import și export. Documentul OpenAPI este generat din cod.

#### Modulele

Modulele sunt paisprezece, fiecare cu o singură responsabilitate și cu un set disjunct de tabele.

| Zonă | Modul | Responsabilitate | Evenimente emise (selecție) |
|------|-------|------------------|-----------------------------|
| Resurse comune | `Identity` | utilizatori, invitații, roluri și domeniile lor, legarea contului de identitate, instantaneul apelantului cu cache în Redis, legăturile student–grupă, hook-ul furnizorului de identitate, setările instituției | `UserInvited`, `UserAccessChanged` |
| | `Calendar` | ani, semestre, săptămâni didactice, perioade de predare (module), excepții (zile libere), grile orare, fazele planificării, arhivarea semestrului | `SemesterOpenedForPlanning`, `CalendarExceptionAdded`, `SemesterArchived` |
| | `Spaces` | clădiri, săli, săli divizibile, săli folosite doar pentru evenimente, catalogul de dotări, căutarea sălilor (filtre pe dotări, cursor compus) | — |
| | `Bookings` | registrul de angajamente (singurul lui proprietar), rezervările SG și căutarea sălilor libere într-un interval (`GET /rooms/availability`) | `BookingRequested`, `BookingNeedsResolution` |
| Date academice | `Academic` | facultăți, departamente, programe, grupe, discipline, oferte, componente, formații, audiență și cuplaje, derivarea seriilor de întâlniri | `CouplingRequested`, `AnchorConfirmationRequested` |
| | `Availability` | profesori, afilieri, disponibilitate recurentă (editabilă și în numele profesorului, de secretariatul lui), indisponibilități punctuale | `TeacherUnavailabilityDeclared` |
| | `Rules` | restricțiile secretariatelor (un catalog de 17 tipuri), contradicțiile dintre ele și combinarea lor pentru profesorii comuni; combinarea și detectarea contradicțiilor sunt funcții pure în `Genesis.Scheduling` | — |
| Planificare | `Timetabling` | orare, versiuni de lucru, plasări, blocări, rulări, profilurile motorului, diagnosticul de fezabilitate (*preflight*), snapshotul, *what-if* și micro-solverul | `PlacementChanged`, `RunCompleted`, `RunFailed` |
| | `Publishing` | raportul de prepublicare, tranzacția de publicare, ocurențele, diferențele, republicarea parțială, reprogramările punctuale, sincronizarea drafturilor | `TimetablePublished`, `OccurrenceRescheduled` |
| | `Conflicts` | discuții de conflict, participanți, mesaje, propuneri, voturi, escaladare, aplicare atomică | `ConflictThreadOpened`, `ProposalAdded`, `ThreadResolved` |
| | `Overrides` | cererea, aprobarea, respingerea și revocarea forței majore | `OverrideRequested`, `OverrideDecided` |
| Comunicare și urmă | `Notifications` | notificări în aplicație, preferințe, outbox de email, randarea șabloanelor, tokenurile de acțiune | — |
| | `Exchange` | importuri Excel și CSV (un singur circuit pentru toate tipurile), lista de verificare a pregătirii unei facultăți, exporturi, fluxuri ICS, schimbul de instanțe ITC-2019 și CB-CTT | — |
| | `Audit` | jurnalul de audit, alimentat de un interceptor de persistență | — |

Regula de proprietate este strictă: fiecare tabelă are cel mult un modul proprietar și doar acesta o scrie; celelalte o citesc prin interfața lui publică. Separările care nu sunt evidente la prima vedere au motive precise: disponibilitatea profesorilor are modulul ei pentru că este editată de profesor și de toate facultățile lui de afiliere; planificarea se împarte între `Timetabling` (versiunile de lucru) și `Publishing` (realitatea publicată); registrul de angajamente are un singur proprietar, `Bookings`, deci o singură poartă de scriere. Singura tabelă cu doi scriitori, cea a versiunilor de orar, este împărțită pe stări: `Timetabling` creează și editează versiunile `draft`, iar `Publishing` le duce prin `candidate` → `published` → `superseded`.

#### Nivelurile și regula „apelurile coboară, evenimentele urcă”

Dependențele dintre module sunt organizate pe niveluri. Un modul poate apela interfața publică a unui modul de pe un nivel inferior; un modul inferior care trebuie să declanșeze ceva mai sus emite un eveniment de domeniu.

| Nivel | Module | Evenimente spre niveluri superioare (exemple) |
|------:|--------|----------------------------------------------|
| 0 · Fundament | `Identity`, `Calendar`, `Audit` | `CalendarExceptionAdded` → `Conflicts` |
| 1 · Resurse | `Spaces`, `Bookings` | `BookingNeedsResolution` → `Notifications` |
| 2 · Date academice | `Academic`, `Availability`, `Rules`, `Overrides` | `TeacherUnavailabilityDeclared`, `OverrideDecided` → `Conflicts` |
| 3 · Planificare | `Timetabling`, `Publishing` | `TimetablePublished` → `Notifications` |
| 4 · Coordonare | `Conflicts` | `ConflictThreadOpened`, `ThreadResolved` → `Notifications` |
| 5 · Comunicare | `Notifications`, `Exchange` | — |

Sunt interzise apelurile spre un nivel superior, accesul la tipurile interne ale altui modul, interogările pe entitățile altui modul și scrierea în tabelele lui. Trei cazuri cer totuși ca un modul inferior să obțină **sincron** un efect dintr-un modul superior: publicarea cu conflicte cross-facultate răspunde cu identificatorii discuțiilor deschise, cererea de ancorare a unui cuplaj deschide o discuție de ancorare, iar o rezervare SG peste ocurențe publicate deschide o discuție de rezervare. Pentru ele se folosește inversarea dependenței: portul `IConflictThreadOpener`, idempotent după o cheie de deduplicare, este definit în nucleul comun și realizat de `Conflicts`, iar modulele care au nevoie de el depind de port, nu de modul.

Același principiu — apelurile coboară, efectele urcă — se aplică la provizionarea conturilor. `Identity` stă la nivelul 0, sub modulele care dețin datele legate de un cont nou, deci nu le apelează: la provizionare ridică portul `IUserProvisioningParticipant`, pe care îl implementează modulul de deasupra (de exemplu, `Availability` leagă profesorul cu același email). La fel, `IStudentMembershipLinker` leagă un email de o grupă, iar `IAccessAuditSink`, implementat de `Audit`, înregistrează legarea și dezlegarea studenților (`Identity` și `Audit` sunt pe același nivel și nu se apelează). Porturile care lucrează în tranzacția apelantului primesc `IUnitOfWorkScope` și nu deschid o unitate de lucru proprie; un test de arhitectură verifică această regulă.

Registrul de date (spații, structură academică, profesori, reguli) își expune operațiile și prin porturi care primesc `IUnitOfWorkScope`: importul din `Exchange` le apelează în tranzacția și sub contextul de securitate al utilizatorului care a încărcat fișierul, fără HTTP intern și fără unitate de lucru proprie. Porturile verifică dreptul apelantului, deci un import rulează doar în cererea utilizatorului, iar scrierile pe programe, grupe, discipline și oferte aparțin secretariatului facultății, nu secretariatului general. `Rules` validează ținta unei reguli prin porturile modulelor `Academic` și `Availability`; ambele muchii sunt între module de același nivel și sunt înscrise explicit în regula de arhitectură. Citirile datelor de referință (calendar, grile orare, săli, structură academică) trec printr-un cache cu două niveluri, de 30 de secunde în procesul API și de 10 minute în Redis, invalidat după commit; cu mai multe instanțe API, memoria locală a celorlalte poate servi o valoare veche cel mult 30 de secunde.

Ierarhia explică forma unor fluxuri care altfel ar părea ocolite. Când un profesor declară o indisponibilitate, modulul `Availability` (nivelul 2) nu poate deschide direct o discuție în `Conflicts` (nivelul 4); el emite `TeacherUnavailabilityDeclared`, iar gestionarul din `Conflicts` identifică ocurențele afectate și cere propuneri. Fluxul este mai lung cu un pas, dar granițele rămân aciclice, deci verificabile automat.

#### Nucleul comun și componentele transversale

Pe lângă module există un **nucleu comun** (*shared kernel*), care nu are tabele, servicii de aplicație sau *endpoint*-uri. El conține obiectele-valoare folosite peste tot (`WeekMask`, `Interval`, `Score`, `ResourceRef`), contractele evenimentelor de domeniu și câteva porturi transversale: unitatea de lucru, magistrala de evenimente, lacătul pe semestru (`IAdvisoryLock`), planificatorul de joburi, ceasul și portul de deschidere a discuțiilor.

Componentele transversale ale containerului completează modulele:

- **endpoint-urile HTTP** sunt subțiri: transformă cererea într-o comandă a modulului și răspunsul într-un obiect de transfer din `Genesis.Contracts`;
- **autentificarea și autorizarea** validează JWT-ul și aplică politici pe rol și pe resursă („poate edita orarul facultății X”), cu rolurile ținute scurt în Redis;
- **unitatea de lucru** deschide o singură conexiune și o singură tranzacție, folosite de toate contextele EF implicate într-o operație. Fiecare modul are propriul context de persistență, configurat doar cu entitățile sale, ceea ce împiedică interogările peste granița modulului; un interceptor transmite bazei de date identitatea utilizatorului și facultățile lui, folosite de politicile de securitate la nivel de rând și de audit;
- **hubul SignalR și puntea Redis** retransmit evenimentele de domeniu și progresul rulărilor către grupurile autorizate;
- **clientul și serverul Hangfire** pun joburi în coadă și procesează cozile `default` și `notifications`;
- **micro-solverul**, găzduit din `Genesis.Scheduling`, rulează pe un planificator separat de bazinul care servește cererile HTTP, cu un semafor global (numărul de nuclee minus unu) și o limită pe utilizator; cererile peste limită primesc `429` sau sunt mutate pe coada `solver`.

Diagrama de componente rezumă modulele grupate pe zone, interfețele interne principale și componentele transversale.

```mermaid
flowchart TB
    classDef external fill:#eeeeee,stroke:#666666,stroke-dasharray: 4 2
    classDef store fill:#f3f0e0,stroke:#7a6a2a
    WEB["«container»<br/>Aplicația web"]
    subgraph APIC["«container» API platformă"]
        direction TB
        subgraph EDGE["Intrare"]
            EP["Endpoint-uri HTTP<br/>minimal APIs pe module"]
            HUB["Hub SignalR<br/>și punte Redis"]
            AUTHZ["Autentificare și autorizare<br/>JWT, politici pe resursă"]
        end
        subgraph RES["Resurse comune"]
            IDN["Identity"]
            CALM["Calendar"]
            SPA["Spaces"]
            BKG["Bookings<br/>registrul de angajamente"]
        end
        subgraph ACA["Date academice"]
            ACAD["Academic"]
            AVL["Availability"]
            RUL["Rules"]
            OVR["Overrides"]
        end
        subgraph PLN["Planificare și coordonare"]
            TT["Timetabling<br/>preflight, snapshot, what-if"]
            PUB["Publishing"]
            CNF["Conflicts"]
        end
        subgraph COM["Comunicare și urmă"]
            NOT["Notifications<br/>outbox, Fluid, Resend"]
            EXC["Exchange<br/>import, export, ICS"]
            AUD["Audit"]
        end
        subgraph INF["Infrastructură comună"]
            UOW["Unitate de lucru<br/>și context RLS"]
            BUS["Magistrala de evenimente<br/>în proces"]
            JOB["Client și server Hangfire"]
            SCH["Genesis.Scheduling<br/>evaluator, micro-solver"]
        end
    end
    PG[("Baza de date")]
    Q[("Coada de joburi")]
    RD[("Redis")]
    RS["«external system»<br/>Resend"]
    WEB -- "REST/JSON" --> EP
    WEB <-. "SignalR" .-> HUB
    EP --> AUTHZ
    EP --> RES
    EP --> ACA
    EP --> PLN
    EP --> COM
    TT -- "IEvaluator, IMicroSolver" --> SCH
    TT -- "ocuparea externă" --> BKG
    PUB -- "IWhatIfService" --> TT
    PUB -- "ICommitmentLedger" --> BKG
    ACAD -- "angajamentele cuplajelor" --> BKG
    OVR -- "angajamentele forței majore" --> BKG
    CNF -- "IPublicationService" --> PUB
    CNF -- "IOverrideService" --> OVR
    TT -- "pune rulări în coadă" --> JOB
    BUS -- "evenimente" --> NOT
    BUS -- "evenimente" --> HUB
    UOW --> PG
    UOW -- "la salvare" --> AUD
    JOB --> Q
    HUB <--> RD
    NOT --> RS
    class PG,Q,RD store
    class RS external
```

### 5.3 Workerul de generare

Workerul este un .NET 11 Worker Service care găzduiește un server Hangfire pe cozile `generation` (rulările complete ale motorului) și `solver` (reparări locale mai grele decât un *what-if* sincron, propuneri în masă). El are o structură de conductă: adaptorul de joburi, încărcătorul de snapshot, motorul memetic, publicatorul de progres, observatorul de anulare și scriitorul de rezultat.

- **Intrarea.** Workerul primește doar identificatorul rulării; citește snapshotul construit de API la pornire (JSON comprimat, cu o amprentă SHA-256 a conținutului, verificată înainte de start).
- **Execuția.** Rulează algoritmul memetic descris în [Algoritmul](06-algoritmul.md): opt insule logice fixe, multiplexate pe firele disponibile, astfel încât rezultatul să nu depindă de numărul de nuclee (N-08).
- **Progresul.** Insulele scriu într-un canal mărginit în memorie (`Channel`, cu politica de eliminare a celui mai vechi element); un singur consumator publică în Redis cel mult 4 evenimente pe secundă și scrie, la fiecare 5 secunde, un *heartbeat* (semnal de viață) și ultima stare a progresului în baza de date.
- **Ieșirea.** La final scrie, într-o singură tranzacție, o versiune nouă de orar în starea `draft`, plasările ei și trecerea rulării în starea finală. Nu modifică nicio altă tabelă; rolul lui de bază de date nu are drept să o facă.
- **Anularea.** API-ul scrie cererea de anulare în baza de date (sursa de adevăr) și marchează un indicator în Redis pentru reacție rapidă; workerul verifică indicatorul între generații și baza de date odată cu heartbeatul, deci anularea funcționează și fără Redis. La anularea unei rulări în curs, cel mai bun individ găsit se salvează ca versiune de lucru.
- **Scalarea.** N instanțe × una sau două rulări concurente pe instanță; numărul de fire per rulare se derivă din nucleele disponibile, respectând limitele containerului.

### 5.4 Proiectele și regulile de stratificare

Codul este organizat într-un singur depozit (*repository*), cu proiectele .NET în `src/`, testele în `tests/`, aplicația web în `web/`, șabloanele de email în `emails/` și contractele generate în `contracts/`.

```mermaid
flowchart TB
    classDef core fill:#dbe8f6,stroke:#1f4e79
    classDef host fill:#e6f2e6,stroke:#2e6b2e
    classDef js fill:#fdf0e0,stroke:#9a5b13
    subgraph CORE["Nucleu de calcul, fără infrastructură"]
        SCH["Genesis.Scheduling<br/>ProblemSnapshot, WeekMask, TimeGrid,<br/>evaluator delta, constrângeri, micro-solver"]
        ENG["Genesis.Engine<br/>motorul memetic, insule, operatori"]
    end
    CON["Genesis.Contracts<br/>DTO-uri publice, evenimente"]
    subgraph HOSTS["Gazde, cu infrastructură"]
        API["Genesis.Api<br/>module, EF Core, SignalR, Hangfire"]
        WRK["Genesis.Worker<br/>Hangfire server, adaptoare"]
        SD["Genesis.ServiceDefaults<br/>telemetrie, verificări de sănătate"]
        APH["Genesis.AppHost<br/>orchestrare locală Aspire"]
    end
    subgraph JS["Proiecte JavaScript"]
        WEB["web<br/>Next.js, client API generat"]
        EML["emails<br/>șabloane React Email"]
    end
    ENG --> SCH
    API --> SCH
    API --> CON
    API --> SD
    WRK --> ENG
    WRK --> SCH
    WRK --> CON
    WRK --> SD
    APH -. "orchestrează" .-> API
    APH -. "orchestrează" .-> WRK
    APH -. "pornește" .-> WEB
    WEB -. "OpenAPI și schema evenimentelor generate" .-> CON
    API -. "HTML cu marcaje Liquid" .-> EML
    class SCH,ENG core
    class API,WRK,SD,APH host
    class WEB,EML js
```

Structura are un nucleu de calcul și o coroană de gazde. Regulile de stratificare sunt verificate automat, prin teste de arhitectură (NetArchTest.eNhancedEdition, fork întreținut al NetArchTest) rulate în integrarea continuă la fiecare *pull request*:

| ID | Regulă | Motiv |
|----|--------|-------|
| LR-1 | `Genesis.Scheduling` nu depinde de niciun alt proiect și de niciun pachet de infrastructură (EF Core, ASP.NET Core, Npgsql, Hangfire, Redis). | nucleul se testează izolat și rulează direct în *benchmark*-uri |
| LR-2 | `Genesis.Engine` depinde doar de `Genesis.Scheduling`, cu aceleași interdicții. | motorul este reutilizabil pe instanțe standard și în experimente |
| LR-3 | `Genesis.Contracts` nu depinde de niciun proiect și nu conține logică. | contractul public nu poartă detalii interne |
| LR-4 | `Genesis.Api` nu depinde de `Genesis.Engine` și nici de `Genesis.Worker`. | API-ul nu rulează GA-ul; micro-solverul este în `Genesis.Scheduling` |
| LR-5 | `Genesis.Worker` nu depinde de `Genesis.Api`. | workerul nu cunoaște modelul de persistență și poate fi găzduit separat |
| LR-6 | Tipurile nucleului nu apar în semnăturile din `Genesis.Contracts`. | contractul HTTP nu se schimbă când se schimbă motorul |
| LR-7 | Aplicația web consumă doar documentul OpenAPI și schema evenimentelor generate; nu conține tipuri scrise de mână pentru API. | o singură definiție a fiecărui tip |

Regulile LR-1 și LR-4 realizează împreună principiile PA-4 și PA-6: evaluatorul și micro-solverul sunt disponibile API-ului pentru *what-if* și publicare, în timp ce motorul genetic, care consumă minute de procesor, îi rămâne inaccesibil prin construcție, nu prin disciplină.

Trei artefacte sunt generate la build și versionate în depozit: documentul OpenAPI, schema evenimentelor și vectorii de test pentru afișarea măștilor de săptămâni. Integrarea continuă regenerează documentul OpenAPI, eșuează dacă acesta diferă de cel din depozit și semnalează modificările incompatibile față de ramura principală. Regulile de afișare a măștilor au două implementări, în C# și în TypeScript, verificate pe același fișier de vectori de test.

### 5.5 Serviciile de date și serviciile externe

| Serviciu | Rol în arhitectură | Detaliat în |
|----------|-------------------|-------------|
| **PostgreSQL** | Sursa unică de adevăr. Tabelele aplicației stau în schema `genesis`, neexpusă prin interfața de date a Supabase. Baza garantează invarianții critici: constrângerea de excludere a registrului de angajamente, unicitatea versiunii publicate, garda perioadei de predare, o singură rulare activă pe orar. Nu se folosesc funcții exclusive versiunii 18, ca sistemul să ruleze și pe versiunea oferită de Supabase. | [Modelul de date](05-modelul-de-date.md) |
| **Hangfire** | Coada durabilă de joburi, pe PostgreSQL. Patru cozi, cu procesoare și concurență configurate explicit; joburile primesc doar identificatori. | [API și timp real](10-api-si-timp-real.md#4-joburile-și-cozile) |
| **Redis** | Date efemere: canalele de progres, indicatorii de anulare, *backplane*-ul SignalR (magistrala dintre instanțele API), cache-ul de roluri (60 s) și al interogărilor grele, prezența în editor. Poate fi golit oricând fără pierderi. | [API și timp real](10-api-si-timp-real.md) |
| **SignalR** | Un singur hub autentificat, cu grupuri autorizate de server (rulare, versiune, facultate, discuție, utilizator); evenimente subțiri, transport exclusiv WebSocket. | [API și timp real](10-api-si-timp-real.md#5-timp-real-signalr) |
| **Supabase Auth** | Furnizorul de identitate implicit (cloud sau găzduit de universitate), cu chei JWT asimetrice publicate prin JWKS. Autentificarea se face cu emailul instituțional, prin parolă sau cu un cod de 6 cifre primit pe email, doar pe domeniile permise ale instituției, verificate de un *hook* HTTP semnat al furnizorului, la crearea contului, și din nou în API, la fiecare cerere (ADR-0017); SSO-ul unei instituții cu director propriu se poate activa din configurație. API-ul depinde doar de un JWT OIDC standard, deci furnizorul se poate înlocui (Microsoft Entra ID, Keycloak) prin configurare. Invitațiile personalului, înscrierea studenților și rolurile sunt gestionate de aplicație, nu de furnizor. | [Securitate](11-securitate.md) |
| **Servicii de push** | Livrarea notificărilor Web Push pe dispozitivele abonate (desktop, Android, iOS cu aplicația instalată). API-ul semnează cererile cu cheile VAPID ale instalării; conținutul notificării e criptat pentru dispozitiv și minim (titlul și legătura). | [API și timp real](10-api-si-timp-real.md#7-notificări-și-email) |
| **Resend** | Trimiterea emailurilor tranzacționale. Șabloanele se scriu în React Email, se exportă la build în HTML cu marcaje Liquid și se randează în .NET; trimiterea pleacă din outbox, cu reîncercări și cheie de idempotență. | [API și timp real](10-api-si-timp-real.md#7-notificări-și-email) |

## 6. Vederea proceselor și concurența

### 6.1 Procesele, firele și canalele

Vederea proceselor descrie ce rulează concurent, unde și cum se coordonează.

```mermaid
flowchart LR
    classDef store fill:#f3f0e0,stroke:#7a6a2a
    subgraph PAPI["Proces API"]
        RQ["Fire de cerere HTTP"]
        WS["Conexiuni SignalR"]
        MS["Planificator micro-solver<br/>semafor global, limită per utilizator"]
        BR["Punte Redis<br/>releu de progres"]
        HD["Hangfire server<br/>coada default"]
        HN["Hangfire server<br/>coada notifications"]
        PJ["Joburi periodice<br/>reconcilierea rulărilor, escaladări, rezumate"]
        OD["Dispecerul outbox-ului de joburi"]
    end
    subgraph PWRK["Proces worker"]
        HG["Hangfire server<br/>coada generation, 1-2 fire"]
        HS["Hangfire server<br/>coada solver, 4 fire"]
        IS["Insule logice 1-8<br/>barieră la migrare"]
        PC["Consumator de progres"]
    end
    PG[("PostgreSQL")]
    QQ[("Coada Hangfire")]
    RR[("Redis")]
    RQ -- "tranzacții scurte" --> PG
    RQ -- "what-if" --> MS
    RQ -- "semnal de anulare" --> RR
    OD -- "pune GenerationRunJob" --> QQ
    HD --> PG
    HN --> PG
    PJ -- "rulări fără heartbeat devin interrupted" --> PG
    HG -- "preluare exclusivă" --> QQ
    HS --> QQ
    HG --> IS
    IS --> PC
    IS -- "citește semnalul de anulare" --> RR
    PC -- "PUBLISH, cel mult 4 pe secundă" --> RR
    PC -- "heartbeat la 5 s" --> PG
    RR --> BR
    BR -- "retransmite pe grupuri" --> WS
    HG -- "versiune draft și plasări" --> PG
    class PG,QQ,RR store
```

Fiecare proces își plafonează explicit concurența, pentru că valorile implicite ale bibliotecilor nu se potrivesc sarcinilor. Coada `generation` are unul sau două fire per instanță de worker, nu valoarea implicită a Hangfire, gândită pentru joburi scurte, limitate de intrare-ieșire; fiecare rulare multiplexează cele opt insule logice pe un număr de fire derivat din nucleele disponibile. Coada `solver` are patru fire. Un orar are cel mult o rulare activă, garanție dată de un index unic parțial în baza de date; a doua cerere primește `409 timetabling.run.already_active`, iar rulările orarelor diferite așteaptă în coadă, cu poziția afișată.

Jobul periodic de reconciliere a rulărilor rulează în API — nu în worker, ca să funcționeze și când toate instanțele worker sunt oprite. El trece în starea `interrupted` rulările fără heartbeat de 5 minute și le repune în coadă, cu același snapshot și același seed, de cel mult trei ori; după a patra întrerupere, rularea devine `failed`, ca un snapshot care oprește sistematic workerul să nu ocupe coada la nesfârșit. Același job pune în coadă rulările rămase fără job, de exemplu după o cădere a API-ului între commit și dispecer.

### 6.2 Publicarea serializată

Publicarea este locul în care facultățile concurează cel mai des pentru aceleași resurse în aceeași clipă, dar nu singurul. Registrul de angajamente mai este scris de aplicarea propunerilor acceptate în discuții, de plasarea disciplinelor cuplate și de confirmarea sau respingerea ei, de rezervările SG, de cererea, aprobarea, respingerea și revocarea forței majore, de reprogramările punctuale și de arhivarea semestrului. **Toate** aceste operații iau, ca primă instrucțiune a tranzacției, același lacăt consultativ (*advisory lock*) pe semestru și rulează în nivelul de izolare `READ COMMITTED` (ADR-0014).

Nivelul de izolare este esențial. În `READ COMMITTED` fiecare instrucțiune primește o imagine nouă a datelor, deci reverificarea de după obținerea lacătului vede tot ce au comis operațiile serializate anterior. În `REPEATABLE READ`, imaginea s-ar fixa la prima instrucțiune — adică înainte de așteptarea la lacăt —, iar reverificarea ar fi oarbă exact la publicarea concurentă pe care trebuie s-o prindă.

Publicarea propriu-zisă are două cereri. **Raportul de prepublicare** nu scrie nimic și rulează în afara oricărei tranzacții: evaluatorul verifică versiunea de lucru față de ocuparea externă curentă, iar raportul întoarce o amprentă a rezultatului. **Publicarea** retrimite amprenta și eticheta de versiune a orarului (`If-Match`) și rulează într-o singură tranzacție, sub lacăt: raportul este recalculat pe starea curentă, iar o amprentă diferită, conflictele interne apărute între timp, un cuplaj încă nedecis sau conflictele cu alte părți opresc publicarea cu un răspuns `409` explicit; abia pe un raport curat se materializează ocurențele și angajamentele. Secvența completă este în [§7.3](#73-publicarea), iar regulile de domeniu ale publicării în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

### 6.3 Coerența dintre snapshot și publicare

O rulare lucrează pe un snapshot care poate deveni învechit dacă altă facultate publică între timp. Arhitectura nu încearcă să împiedice acest lucru — ar însemna să blocheze facultățile una după alta pe toată durata generării —, ci îl detectează în trei puncte succesive, fiecare mai strict decât precedentul:

1. **raportul de prepublicare**, calculat pe ocuparea curentă, înainte de tranzacție;
2. **reverificarea din tranzacție**, sub lacătul pe semestru;
3. **constrângerea de excludere** din baza de date, la fiecare rând scris în registru.

Probabilitatea de a ajunge la al doilea sau la al treilea punct este redusă de calendarul de planificare pe faze, în care cuplajele dintre facultăți sunt ancorate înainte de generare, și de o penalizare soft pentru resursele aflate în versiunile de lucru ale altor facultăți. Combinația — concurență optimistă pe durata lucrului, serializare pesimistă doar la scrierea în registru — este cea care permite facultăților să rămână autonome, iar dublei rezervări să rămână imposibilă.

### 6.4 Concurența interactivă și idempotența

În afara registrului, conflictele de scriere sunt rare și locale: doi utilizatori ai aceleiași facultăți mută aceeași plasare. Pentru ele se folosește blocarea optimistă (*optimistic offline lock*) [Fowler, 2002]: fiecare resursă editabilă are un `ETag` derivat din coloana de sistem `xmin` a rândului; o modificare cu un `ETag` depășit primește `412` și starea curentă, fără blocaje pesimiste. Operațiile costisitoare sau cu efecte (pornirea unei rulări, publicarea, votul, rezervările, deciziile de forță majoră, importurile) acceptă o cheie `Idempotency-Key`, păstrată în baza de date 24 de ore împreună cu răspunsul, în aceeași tranzacție cu operația, deci idempotența supraviețuiește și unei căderi a Redis.

## 7. Fluxurile cheie

### 7.1 Generarea unui orar

```mermaid
sequenceDiagram
    autonumber
    actor SF as Secretariat facultate
    participant WEB as Aplicația web
    participant API as API
    participant PG as PostgreSQL
    participant W as Worker
    participant R as Redis
    SF->>WEB: Generează orarul (profil de parametri)
    WEB->>API: POST /timetables/{id}/runs cu Idempotency-Key
    API->>API: preflight pe datele curente
    alt probleme blocante
        API-->>WEB: 422 timetabling.preflight.blocking cu raportul
    else preflight fără blocante
        API->>PG: tranzacție REPEATABLE READ, citește datele și ocuparea externă
        API->>PG: INSERT rulare queued, snapshot comprimat, rând de outbox
        API->>PG: COMMIT
        API->>API: după commit, dispecerul pune GenerationRunJob în coadă
        API-->>WEB: 202 Accepted cu runId
        WEB->>API: SignalR Subscribe run:{runId}
        W->>PG: preia jobul, trece rularea în running (condiționat)
        W->>PG: citește snapshotul și verifică amprenta
        loop fiecare generație
            W->>R: PUBLISH progres (cel mult 4 pe secundă)
            R-->>API: progres
            API-->>WEB: RunProgress
        end
        W->>PG: versiune draft nouă, plasări, rularea succeeded
        W->>R: PUBLISH run:{id}:done
        API-->>WEB: RunCompleted cu resultVersionId
        SF->>WEB: deschide versiunea în editor
    end
```

Rularea, snapshotul ei și rândul de outbox se scriu în aceeași tranzacție, deci nu poate exista o rulare fără snapshot. Jobul Hangfire nu intră în această tranzacție — stocarea Hangfire folosește altă conexiune, iar o tranzacție distribuită nu este suportată pe Linux —, ci este pus în coadă după commit. Jobul este idempotent: prima lui instrucțiune este o tranziție condiționată `queued → running`, care nu modifică nimic dacă rularea a fost deja preluată sau anulată.

### 7.2 Ajustarea interactivă

```mermaid
sequenceDiagram
    autonumber
    actor SF as Secretariat facultate
    participant GRID as Editorul de orar
    participant API as API Timetabling
    participant WI as Micro-solver
    participant PG as PostgreSQL
    participant HUB as Hub SignalR
    actor COL as Colegă din SF
    SF->>GRID: ridică un card
    GRID-)HUB: UpdatePresence (dragging)
    HUB-)COL: PresenceChanged
    GRID->>API: POST /what-if/feasibility-map
    API->>WI: harta seriei pe modelul versiunii din memorie
    WI-->>API: celule verde, galben, roșu, cu motive
    API-->>GRID: 200 harta
    SF->>GRID: lasă cardul pe o celulă
    alt celulă verde sau galbenă
        GRID->>API: PATCH /versions/{id}/placements/{seriesId} cu If-Match
        API->>WI: reevaluează mutarea pe starea curentă
        alt ETag depășit
            API-->>GRID: 412 cu starea curentă
        else conflict hard nou
            API-->>GRID: 409 cu conflictele, nimic salvat
        else mutare validă
            API->>PG: UPDATE placement și audit
            API-)HUB: PlacementChanged (după commit)
            HUB-)COL: invalidare și recitire
            API-->>GRID: 200 cu ETag nou
        end
    else celulă roșie
        GRID-->>SF: Vezi propuneri sau Deschide discuție
        opt SF cere propuneri
            GRID->>API: POST /what-if/suggest
            API-->>GRID: propunerile A, B, C cu efectele lor
        end
    end
```

Harta este calculată de micro-solver prin evaluarea incrementală fără scriere a fiecărei poziții candidate — zi, oră, sală, mască de săptămâni —, pe un model al versiunii ținut în memorie, fără să pornească motorul genetic. Modelul se construiește la prima cerere pe o versiune și se actualizează incremental la fiecare mutare salvată; cheia lui de cache include tokenul de concurență al versiunii, deci o intrare învechită nu este folosită niciodată. Chiar și pe o celulă verde, API-ul reevaluează mutarea în tranzacție, pentru că harta poate fi depășită între ridicarea și lăsarea cardului. Prezența („cardul ținut”) este doar informativă: nu blochează nimic.

### 7.3 Publicarea

```mermaid
sequenceDiagram
    autonumber
    actor SF as Secretariat facultate
    participant API as API Publishing
    participant WI as Evaluator
    participant TO as Deschiderea discuțiilor
    participant PG as PostgreSQL
    participant EV as Gestionari după commit
    SF->>API: POST /versions/{id}/publish-report
    API->>WI: evaluează draftul față de ocuparea externă curentă
    API-->>SF: 200 raport și reportHash, fără scrieri
    SF->>API: POST /versions/{id}/publish cu expectedReportHash, If-Match, Idempotency-Key
    API->>PG: BEGIN READ COMMITTED și lacătul pe semestru
    API->>WI: recalculează raportul pe starea curentă
    alt amprenta diferă
        API->>PG: ROLLBACK
        API-->>SF: 409 publishing.publish.concurrent_change cu raportul nou
    else conflicte interne
        API->>PG: ROLLBACK
        API-->>SF: 409 publishing.publish.internal_conflicts
    else cuplaj nedecis
        API->>PG: ROLLBACK
        API-->>SF: 409 publishing.publish.coupling_pending
    else conflicte cu alte facultăți
        API->>TO: deschide discuțiile, idempotent
        API->>PG: COMMIT doar pentru discuții, versiunea rămâne draft
        API-->>SF: 409 publishing.publish.conflicts_found cu threadIds
    else raport curat
        API->>PG: versiunea trece în candidate (condiționat de stare și ETag)
        API->>PG: diferența pe ocurențe, materializare, angajamente în lot
        alt constrângerea de excludere încălcată
            API->>PG: ROLLBACK
            API-->>SF: 409 publishing.publish.conflicts_found
        else scrieri acceptate
            API->>PG: versiunea veche superseded, cea nouă published, outbox, audit
            API->>PG: COMMIT
            API-->>SF: 200 rezultatul publicării
            API-)EV: TimetablePublished
            EV-)EV: sincronizarea drafturilor, emailuri, SignalR, fluxuri ICS
        end
    end
```

Ordinea verificărilor este fixă: amprenta raportului, conflictele interne, cuplajele nedecise, conflictele cross-facultate, starea și eticheta versiunii, apoi constrângerea de excludere, ca plasă de siguranță. Înainte ca publicarea să deschidă o discuție cu altă facultate, raportul propune întâi mutări în versiunea proprie („întâi te muți tu”). Efectele din afara bazei — sincronizarea drafturilor deschise, trimiterea emailurilor deja scrise în outbox, evenimentele SignalR, invalidarea fluxurilor ICS — rulează după commit, deci nu există notificări pentru o publicare anulată.

Pentru a ține secțiunea critică scurtă (N-03), angajamentele se inserează în loturi, cu `INSERT … SELECT … FROM unnest(…)`; importul binar `COPY` nu este acceptat de PostgreSQL pe tabelele cu securitate la nivel de rând activă. Sincronizarea drafturilor rulează ca job separat, după commit.

### 7.4 Reprogramarea punctuală

Un profesor declară o indisponibilitate datată (o conferință, un concediu medical). Modulul `Availability` emite `TeacherUnavailabilityDeclared`; gestionarul din `Conflicts` identifică ocurențele publicate afectate, cere micro-solverului propunerile A/B/C pentru fiecare și deschide discuții cu propunerile deja validate; participanții primesc email cu butoane de vot; propunerea care întrunește acordul tuturor participanților obligatorii se aplică atomic, sub același lacăt pe semestru ca publicarea, după o reverificare pe starea curentă. Dacă propunerea a devenit între timp invalidă, nimic nu se aplică, iar discuția revine în votare cu explicația. Fluxul complet, cu escaladarea la termen, este descris în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

## 8. Vederea fizică

Toate mediile — local, de testare (*staging*), de producție — folosesc aceleași imagini și aceeași configurație, diferind doar prin locul în care rulează. Arhitectura admite trei variante de instalare:

| Container | Varianta A · cloud administrat în UE (recomandată pentru pilot) | Varianta B · complet găzduită de universitate | Varianta „worker la universitate” |
|-----------|------------------------------------------------------------------|-----------------------------------------------|-----------------------------------|
| Aplicația web | platformă de găzduire pentru Next.js | Node.js pe serverul de aplicație | ca în A |
| API | mașină virtuală, în spatele unui *reverse proxy* cu TLS (Caddy) | serverul de aplicație | ca în A |
| Worker | mașină cu 8 vCPU dedicate | server de calcul | server de calcul al universității, doar conexiuni de ieșire |
| PostgreSQL și coada | serviciu administrat (Supabase, Frankfurt) | PostgreSQL 18 pe server dedicat, cu backup continuu | ca în A |
| Redis | mașina virtuală a API-ului, neexpus public | serverul de aplicație | ca în A, accesat prin tunel |
| Furnizor de identitate | Supabase Auth administrat | Supabase Auth găzduit local, Keycloak sau Entra ID | ca în A |

Variantele sunt posibile pentru că arhitectura depinde doar de interfețe standard: API-ul acceptă orice JWT OIDC, iar baza de date nu folosește funcții exclusive celei mai noi versiuni. Varianta „worker la universitate” ilustrează cel mai clar valoarea snapshotului fără date personale: workerul inițiază toate conexiunile, deci nu cere deschiderea de porturi, iar rolul lui de bază de date poate citi doar ce îi trebuie rulării și scrie doar rezultatul ei; compromiterea mașinii de calcul nu expune date personale și nu poate modifica orare publicate.

Conexiunile la PostgreSQL trec prin agregatorul de conexiuni al furnizorului doar în modul sesiune, nu în modul tranzacție, incompatibil cu instrucțiunile pregătite ale driverului Npgsql și cu interogările de durată ale cozii. Disponibilitatea vizată (N-09) este cea a unui singur nod, cu backup zilnic, recuperare la un moment dat (*point-in-time recovery*) în perioadele de planificare și restaurare testată. Instalarea, configurarea și operarea sunt descrise în [Instalare și operare](12-instalare-si-operare.md).

## 9. Stack-ul și versiunile

Versiunile sunt cele stabile la data deciziei (28 octombrie 2026), alese după regula „ultimele versiuni stabile, cu suport pe termen lung unde există” (T-09, ADR-0010). Cele din tabel sunt versiunile exacte fixate în `global.json`, `Directory.Packages.props` și `web/package.json`; unde apare doar linia (`x.y`), pachetul nu e încă fixat în cod.

| Strat | Tehnologie | Versiune | Notă |
|-------|-----------|----------|------|
| Frontend | Next.js | 16.5.3 | App Router, Turbopack |
| | React | 19.3.1 | |
| | TypeScript | 6.0.3 (compilator de referință); 7.1.2 (`tsgo`) ca verificare suplimentară în CI | ecosistemul de *lint* nu suportă încă TypeScript 7 |
| | Tailwind CSS și shadcn/ui | 4.3.5 / CLI 4.x | |
| | TanStack Query | 5.108.9 | cache, actualizări optimiste |
| | react-big-calendar | 1.20 | vederile cu date calendaristice |
| | dnd-kit | `@dnd-kit/react` 0.x sau `@dnd-kit/core` 6.3 | grila editorului |
| | next-intl | 4.17.4 | română și engleză |
| | @microsoft/signalr | 10.0 | client de timp real |
| | Serwist | 9.6.0 | *service worker*-ul PWA: cache-ul scheletului și al resurselor statice, primirea notificărilor push |
| | web-vitals | ultima stabilă | măsurarea LCP, INP și CLS în producție, trimisă prin OpenTelemetry |
| Autentificare | Supabase Auth | cloud sau găzduit de universitate | chei JWT asimetrice, JWKS |
| API | .NET și ASP.NET Core | 11.0 (STS), SDK 11.0.100, pachete 11.0.1 | suport până pe 2028-11-14 |
| | ClosedXML | 0.105.1 | citirea și scrierea registrelor `.xlsx` ale importurilor; `SixLabors.Fonts` e fixat la 1.0.1, ultima linie cu licență permisivă |
| | `Microsoft.Extensions.Caching.Hybrid` și `...StackExchangeRedis` | 11.1.0 / 11.0.1 | cache-ul datelor de referință pe două niveluri |
| | EF Core și Npgsql | 11.0 | |
| | Hangfire și Hangfire.PostgreSql | 1.8.25 / 1.21 | |
| | SignalR cu backplane Redis | 11.0 | |
| | Web Push | protocol standard, chei VAPID | trimiterea notificărilor push; fără furnizor terț |
| Worker | .NET 11 Worker Service | 11.0 | server Hangfire |
| Date | PostgreSQL | 18.x găzduit de universitate sau versiunea oferită de Supabase | fără funcții exclusive versiunii 18 |
| | Redis | 8.x | sau Valkey 8, compatibil |
| Email | Resend și React Email | SDK .NET `Resend` 0.24 | șabloane exportate în HTML, randate cu Fluid |
| Dezvoltare locală | Aspire | 17.0.2 | orchestrează PostgreSQL, Redis, API, worker și aplicația web |
| Teste | xUnit v3, Testcontainers, Playwright | 4.0.4 / 4.16 / ultima | |

Platforma folosește .NET 11, o versiune cu suport scurt (STS) care se încheie pe 2028-11-14, adică la aceeași dată ca .NET 10 LTS; trecerea la .NET 12 LTS rămâne o opțiune ulterioară. Mediul de execuție al frontendului este Node.js 26 (LTS). Motorul (`Genesis.Scheduling`, `Genesis.Engine`) țintește `net11.0` fără dependențe de infrastructură.

## 10. Decizii de arhitectură

Deciziile cu efect structural sunt consemnate ca înregistrări ale deciziilor de arhitectură (*Architecture Decision Records*, ADR), fiecare cu context, decizie, consecințe și alternativele respinse. Secțiunea le rezumă pe toate cele șaptesprezece. Ele sunt legate între ele: de exemplu, ADR-0005 și ADR-0014 împreună dau garanția împotriva dublei rezervări, iar ADR-0002, ADR-0004 și ADR-0007 împreună dau separarea calculului de API.

| ADR | Decizie | Atribut susținut în primul rând |
|-----|---------|---------------------------------|
| 0001 | o instalare pe universitate; facultățile sunt partiții logice | confidențialitate, simplitatea modelului |
| 0002 | monolit modular, worker separat, bibliotecă de calcul comună | performanță, atomicitate, modificabilitate |
| 0003 | recurența exprimată doar prin măști de săptămâni | performanță, corectitudine |
| 0004 | rulări pe snapshot imutabil, cu ocupare externă | reproductibilitate, confidențialitate |
| 0005 | registrul de angajamente cu constrângere de excludere | integritate |
| 0006 | autorizare în API, securitate la nivel de rând ca apărare în adâncime | securitate |
| 0007 | coada Hangfire pe PostgreSQL, Redis doar pentru date efemere | disponibilitate |
| 0008 | SignalR cu evenimente subțiri | utilizabilitate, o singură cale de autorizare |
| 0009 | cod în engleză, interfață în română și engleză | utilizabilitate, mentenabilitate |
| 0010 | .NET 11, Next.js 16.5, fără funcții exclusive PostgreSQL 18 | mentenabilitate, portabilitate |
| 0011 | grilă proprie pentru editor, componentă de calendar pentru vederile cu date | utilizabilitate, performanță interactivă |
| 0012 | șabloane de email exportate la build și randate în .NET | disponibilitate, simplitate operațională |
| 0013 | algoritm memetic cu evaluare incrementală și insule | performanță, reproductibilitate, testabilitate |
| 0014 | toate scrierile în registru serializate pe semestru, în `READ COMMITTED` | integritate, performanța publicării |
| 0015 | tipar unic de încărcare rapidă, cache pe server și în browser, PWA cu citire offline, notificări Web Push | performanță percepută, disponibilitatea informației |
| 0016 | CSP livrat întâi în modul de raportare, compatibil cu paginile prerandate (propus) | securitate, performanță |
| 0017 | autentificare cu emailul instituțional (parolă sau cod pe email), doar pe domeniile permise; personalul prin invitație, studenții se înscriu singuri (propus) | disponibilitate pentru pilot, securitate |

### ADR-0001 · O instalare per universitate (*single-tenant*)

**Context.** Platforma trebuie să deservească o universitate cu mai multe facultăți, fiecare cu secretariatul ei. Alte universități ar putea folosi ulterior aceeași aplicație.

**Decizie.** O instalare — bază de date, API, worker, aplicație web — deservește o singură universitate. Facultățile sunt partiții logice în aceeași bază: datele care le aparțin poartă identificatorul facultății, iar resursele comune (săli, calendar, profesori) sunt la nivelul universității. Instituția are un singur rând de setări.

**Consecințe.** Interogările și indexurile nu poartă un identificator de client peste tot; modelul este mai simplu, iar corelarea dintre facultăți (săli, profesori, cuplaje) este naturală, pentru că totul este în aceeași bază. Izolarea datelor între universități este fizică, prin instalări separate — un argument puternic pentru protecția datelor și pentru universitățile care vor să găzduiască singure aplicația. Costul este că fiecare universitate nouă înseamnă o instalare de operat, redus prin șabloane de instalare și o singură etichetă de versiune pentru toate instalările.

**Alternativa respinsă.** *Multi-tenant* cu identificator de universitate și securitate la nivel de rând: mai ieftin de operat la multe universități, dar complică fiecare interogare și fiecare constrângere de unicitate și crește riscul de scurgeri între clienți. Poate fi reconsiderat dacă numărul de universități crește semnificativ.

### ADR-0002 · Monolit modular pentru API și worker separat pentru generare

**Context.** Platforma are multe domenii (calendar, săli, structură academică, orare, conflicte, notificări), dar o echipă mică și un trafic moderat. Generarea, în schimb, este intensivă în calcul și rulează minute întregi.

**Decizie.** API-ul este un monolit modular ASP.NET Core: un proces, module separate prin spații de nume și proprietatea tabelelor, interfețe interne și evenimente de domeniu în proces. Generarea rulează într-un *Worker Service* separat, alimentat prin Hangfire. Evaluatorul, modelul de planificare și micro-solverul stau într-o bibliotecă comună, `Genesis.Scheduling`, folosită de ambele procese, ca regulile să fie identice peste tot.

**Consecințe.** Un singur *deploy* pentru API și tranzacții ACID între module (aplicarea atomică a unei propuneri atinge plasări, angajamente, discuții și outbox). Workerul se scalează și se găzduiește independent, inclusiv pe hardware-ul universității. Granițele dintre module trebuie păzite prin convenții și teste de arhitectură, altfel monolitul se încâlcește.

**Alternative respinse.** *Microservicii*: izolare mai bună, dar costuri de operare suplimentare și coerență eventuală (*eventual consistency*) exact acolo unde publicarea și aplicarea propunerilor cer tranzacții. *Generarea în procesul API*: mai simplu, dar o rulare de cinci minute pe toate nucleele ar degrada API-ul pentru toți utilizatorii.

### ADR-0003 · Masca de săptămâni pentru recurență

**Context.** Universitatea are activități la două săptămâni (săptămâni pare sau impare), module de 7 săptămâni în care frecvențele săptămânale se dublează și combinații ale acestora (R-09, R-10, R-11). O descriere liberă a tiparului, de exemplu ca document JSON, nu are o semantică fixă și nu se poate verifica eficient.

**Decizie.** Orice serie de întâlniri ocupă aceeași zi și aceeași oră într-o **mulțime de săptămâni didactice**, reprezentată ca mască de 64 de biți (`ulong` în .NET, `bigint` în PostgreSQL; bitul *k−1* corespunde săptămânii *k*). Două plasări intră în conflict pe o resursă comună dacă și numai dacă sunt în aceeași zi, au intervale orare suprapuse și `maskA & maskB ≠ 0`. Seriile se derivă determinist din planul de învățământ (numărul de ședințe raportat la lungimea perioadei de predare), iar excepțiile se dau ca mască explicită. Pentru seriile la două săptămâni, paritatea este variabilă de decizie a algoritmului doar când cele două parități ale perioadei au același număr de săptămâni; pe perioadele de lungime impară (modulele de 7 săptămâni), paritatea rezultă din numărul de ședințe din plan.

**Consecințe.** Programele standard și modulare, activitățile pare și impare și reprogramările punctuale (mască de un singur bit) se tratează cu aceeași regulă, fără cazuri speciale. Verificarea este o operație pe biți, rapidă atât în algoritm, cât și în SQL. Limita este de 63 de săptămâni didactice pe semestru, mai mult decât suficient. Interfața trebuie să afișeze masca inteligibil (benzi, insigne), altfel utilizatorii nu ar înțelege de ce două cursuri „se suprapun” fără conflict.

**Alternative respinse.** *Ocurențe individuale ca gene*: expresiv, dar spațiul de căutare crește de circa 14 ori, iar orarul își pierde regularitatea săptămânală. *Reguli de recurență de tip RRULE*: standard pentru calendare, dar greu de intersectat eficient și supradimensionate pentru „săptămânile 1–14”.

### ADR-0004 · Rulări pe snapshot imutabil, cu ocupare externă

**Context.** Facultățile generează în paralel, cu resurse comune: săli, profesori care predau la mai multe facultăți, grupe din disciplinele cuplate. O rulare durează minute, timp în care baza de date se schimbă.

**Decizie.** La pornirea unei rulări, API-ul construiește un snapshot imutabil al problemei (`ProblemSnapshot`): seriile facultății cu domeniile precalculate, plus ocuparea externă — angajamentele publicate și provizorii ale altora, rezervările SG, cuplajele planificate de alte facultăți, indisponibilitățile profesorilor și, opțional, versiunile de lucru ale altora, ca penalizare soft. Snapshotul se salvează comprimat împreună cu seed-ul; workerul lucrează doar pe el. Rezultatul este o versiune de lucru nouă; conflictele apărute între timp se prind la publicare.

**Consecințe.** Rulările sunt reproductibile și depanabile; workerul nu are nevoie de modelul de persistență al API-ului și nici de date personale. Corelarea dintre facultăți (R-08) nu cere ca profesorul să aibă restricții în profil: ocuparea lui vine din ce au planificat ceilalți. O rulare poate deveni învechită dacă altă facultate publică între timp; riscul este atenuat de fazele de planificare și eliminat de verificarea la publicare.

**Alternativa respinsă.** *Generarea globală a întregii universități*: teoretic optimă, dar o singură rulare uriașă, care ar bloca facultățile una după alta și ar ignora faptul că fiecare secretariat decide pentru propria facultate.

### ADR-0005 · Garanția bazei de date împotriva dublei rezervări

**Context.** Mai multe facultăți publică și SG rezervă săli, concurent. O verificare făcută doar în cod poate fi ocolită de o condiție de cursă sau de un defect.

**Decizie.** Toate ocupările efective — săli, profesori, grupe-frunză — stau într-o singură tabelă, registrul de angajamente (`commitment`), cu intervalul de timp ca `tstzrange` și o **constrângere de excludere** GiST pe perechea (tipul și identificatorul resursei, intervalul), aplicată rândurilor active fără forță majoră [The PostgreSQL Global Development Group, 2025a]. Forța majoră aprobată se materializează doar pe angajamentele de **grupă** (o constrângere `CHECK` interzice altceva), iar un *trigger* de constrângere amânat verifică la commit că suprapunerea este exact cea aprobată; sălile și profesorii nu pot fi scoși niciodată din constrângere. Angajamentele provizorii (`held`) trec în `confirmed` prin actualizare pe loc. Vederea `room_booking` rămâne doar o vedere peste registru.

**Consecințe.** Dubla rezervare fără forță majoră aprobată devine imposibilă, indiferent de erorile de program sau de concurență (N-04). Volumul crește — un curs scrie un angajament pentru sală, unul pentru profesor și câte unul pentru fiecare grupă-frunză, la fiecare ocurență —, de ordinul sutelor de mii de rânduri pe semestru, ușor de gestionat de PostgreSQL. Este necesară extensia `btree_gist`, disponibilă și în Supabase. ADR-0014 completează decizia cu serializarea tuturor scrierilor.

**Alternative respinse.** *Doar verificare în aplicație*: mai simplă, dar fără garanție la concurență. *Constrângerile temporale `WITHOUT OVERLAPS` din PostgreSQL 18*: elegante, dar nu acceptă o condiție parțială, deci nu pot exclude rândurile anulate sau pe cele cu forță majoră, și ar lega proiectul de cea mai nouă versiune a bazei de date.

### ADR-0006 · Autorizare în API, securitate la nivel de rând ca apărare în adâncime

**Context.** Izolarea facultăților ar putea fi lăsată în seama securității la nivel de rând (*Row Level Security*, RLS) din PostgreSQL. În arhitectura aleasă însă, browserul nu accesează baza direct: toate citirile și scrierile trec prin API.

**Decizie.** Autorizarea principală este în API: politici pe rol și verificări pe resursă (facultatea care deține obiectul). RLS este un strat secundar: activat pe toate tabelele, fără niciun acces pentru rolurile publice ale Supabase, cu politici pe tabelele sensibile alimentate de parametrii de context ai tranzacției (utilizatorul, facultățile lui), setați la fiecare tranzacție ca parametri legați. Tabelele stau în schema `genesis`, neexpusă prin interfața de date a Supabase. API-ul și workerul folosesc roluri de bază de date dedicate, fără drepturi de superutilizator și fără ocolirea RLS. Tabelele nu au `FORCE ROW LEVEL SECURITY`, pentru că funcțiile de gardă ale proprietarului trebuie să vadă rândurile vecine de care depind invarianții; gărzile resping scrierea când nu găsesc aceste rânduri (*fail closed*).

**Consecințe.** Regulile de acces, inclusiv cele complexe („poate vedea discuția dacă e participant”), stau într-un singur loc, testabil. Un defect de autorizare în API nu poate scrie în orarul altei facultăți. Costul este un interceptor care stabilește contextul și câteva politici RLS de întreținut. Copia logică a bazei rulează cu rolul proprietar, pentru că instrumentul de export eșuează pentru un rol supus politicilor.

**Alternative respinse.** *Frontend direct pe Supabase (API-ul REST generat și RLS)*: mai puțin cod de API, dar logica de business (generare, publicare, *what-if*) ar trebui oricum în .NET, iar regulile ar fi împărțite între SQL și C#. *`FORCE ROW LEVEL SECURITY` pe toate tabelele*: ar supune politicilor și funcțiile de gardă, care ar vedea zero rânduri și ar trece fără eroare.

### ADR-0007 · Hangfire pe PostgreSQL; Redis pentru pub/sub, backplane și cache

**Context.** Generarea trebuie declanșată asincron, prin joburi durabile și auditate. Stocarea Redis oficială pentru Hangfire este comercială.

**Decizie.** Toate joburile rulează pe Hangfire 1.8 cu stocare PostgreSQL, în patru cozi (`generation`, `solver`, `default`, `notifications`); API-ul pune joburi, iar workerul este server Hangfire pe cozile lui. Joburile care decurg dintr-o scriere nu se pun în coadă în tranzacția aplicației: tranzacția scrie starea și un rând de outbox, iar un dispecer pune jobul în coadă după commit; jobul este idempotent pe identificatorul obiectului, iar un job periodic de reconciliere repune în coadă rulările rămase fără job. Redis 8 ține doar date efemere: canalele de progres, indicatorii de anulare, backplane-ul SignalR, cache-ul.

**Consecințe.** O singură sursă durabilă, inclusă în backup; joburile se văd în același loc cu datele. Dacă Redis cade, nu se pierde nimic durabil — doar progresul în timp real și notificările instantanee se degradează temporar. Fereastra dintre commit și punerea în coadă este închisă de dispecer și de reconciliere. Nu sunt necesare licențe comerciale.

**Alternative respinse.** *Hangfire Pro cu Redis*: performanța cozii este inutilă la acest volum și are cost de licență. *Coadă proprie peste Redis Streams*: mai mult cod de scris și de operat. *`LISTEN/NOTIFY` din PostgreSQL în locul Redis*: posibil, dar Redis este oricum necesar pentru backplane-ul SignalR la scalare. *Punerea jobului în coadă în aceeași tranzacție*: ar cere o tranzacție distribuită între două conexiuni, nesuportată pe Linux.

### ADR-0008 · SignalR pentru timp real

**Context.** Platforma are nevoie de progresul în timp real al rulărilor, de prezența și modificările din editorul de orar, de actualizări în discuțiile de conflict și de notificări. Alternativele erau SignalR și canalul de timp real al Supabase.

**Decizie.** SignalR (ASP.NET Core 11): un hub autentificat cu același JWT ca API-ul, grupuri autorizate de server, backplane Redis. Evenimentele sunt notificări subțiri; datele se recitesc prin REST.

**Consecințe.** Autorizarea evenimentelor folosește aceleași reguli ca API-ul, fără să depindă de politicile din baza de date. Progresul generării, care nu există în baza de date, are un canal natural: worker → Redis → API → SignalR. Clientul `@microsoft/signalr` este matur și are reconectare automată.

**Alternativa respinsă.** *Canalul de timp real al Supabase*: bun pentru modificări de rânduri, dar ar cere expunerea tabelelor și politici corecte pentru fiecare eveniment, plus un canal separat pentru progresul generării.

### ADR-0009 · Cod în engleză, interfață în română și engleză

**Context.** Domeniul orarelor are termeni consacrați în română (serie, formație, cuplaj), iar ecosistemul tehnic (.NET, PostgreSQL, OpenAPI) este în engleză. Platforma vizează și alte universități, programe în limba engleză și colaboratori externi.

**Decizie.** Codul, baza de date, API-ul și evenimentele sunt în engleză. Interfața este în română implicit și în engleză ca a doua limbă, de la început. Corespondența termenilor este fixată într-un glosar.

**Consecințe.** Termenii de domeniu fără echivalent exact primesc o denumire fixă în cod (de exemplu, formația devine `component_section`, cuplajul devine audiența unei oferte, `offering_audience`) și o definiție în glosar.

**Alternativa respinsă.** *Domeniu în română, infrastructură în engleză*: familiar, dar amestecă limbile în același strat și îngreunează colaborarea externă.

### ADR-0010 · Versiunile stack-ului

**Context.** Cerința T-09 cere ultimele versiuni stabile. La data deciziei, suportul pentru .NET 8 se încheia în noiembrie 2026, iar Next.js 14 era cu două versiuni majore în urmă.

**Decizie.** .NET, ASP.NET Core și EF Core 11.0 (STS, SDK 11.0.100 fixat prin `global.json`); Next.js 16.5.3; React 19.3.1; Node.js 26 (LTS); TypeScript 6.0.3 ca compilator de referință și 7.1.2 (`typescript@7`) ca verificare suplimentară în CI; Tailwind CSS 4.3.5; PostgreSQL 18 la instalarea proprie, respectiv versiunea oferită de Supabase în cloud; Redis 8; Hangfire 1.8; Aspire 17.0.2 pentru dezvoltarea locală.

**Consecințe.** .NET 11 are suport de 24 de luni, până pe 2028-11-14, deci fereastra de suport acoperă lucrarea, pilotul și primul an de exploatare; trecerea la .NET 12 LTS rămâne o opțiune ulterioară. Motorul țintește `net11.0` fără dependențe de infrastructură și beneficiază de `Guid.CreateVersion7()`, de îmbunătățirile de performanță ale runtime-ului și de OpenAPI nativ. Next.js are un ritm alert de versiuni de securitate, deci politica de actualizare este parte din operare. Proiectul nu folosește funcții exclusive PostgreSQL 18.

**Alternative respinse.** *.NET 8 și Next.js 14*: suportul .NET 8 s-ar încheia înainte de livrare, iar Next.js 14 nu mai primește corecții, deci o migrare majoră ar fi fost forțată în timpul dezvoltării. *.NET 10 LTS*: aceeași dată de sfârșit a suportului, fără câștig, iar SDK-ul disponibil în mediul de dezvoltare este 11.0.100. *TypeScript 7 ca singur compilator*: ecosistemul nu îl suportă încă integral. *Doar PostgreSQL 18, cu funcțiile lui exclusive*: ar exclude varianta Supabase.

### ADR-0016 · CSP compatibil cu Cache Components

**Status.** Propus.

**Context.** Politica de securitate a conținutului (CSP) bazată pe *nonce* obligă Next.js la randare dinamică, iar prerandarea parțială și Cache Components nu sunt compatibile cu ea. Interfața are nevoie de un înveliș prerandat pentru performanță și pentru citirea offline. În plus, cu `'strict-dynamic'`, sursa `'self'` este ignorată pentru scripturi, deci *service worker*-ul ar fi blocat fără o directivă `worker-src` explicită.

**Decizie.** Prima versiune livrează politica ca `Content-Security-Policy-Report-Only`, cu directivele din forma țintă plus `worker-src 'self'` și `manifest-src 'self'`; rapoartele se colectează la un endpoint dedicat, iar *nonce*-ul nu se injectează în randare, deci paginile rămân prerandate. Înainte de trecerea la modul obligatoriu se alege între: *nonce* doar pe rutele dinamice cu un înveliș static pe hashuri, o politică bazată pe SRI și hashuri sau varianta BFF.

**Consecințe.** Pe durata raportării, CSP-ul nu blochează nimic; trecerea la modul obligatoriu cere zero încălcări pe toate ecranele de preproducție, la primele ecrane reale.

### ADR-0011 · Editor pe grilă proprie; componentă de calendar pentru vederile cu date

**Context.** Editorul de orar lucrează pe un **șablon săptămânal** (zi × oră, cu paritate și module), cu rânduri pe grupe, profesori sau săli, nu pe date calendaristice. Componentele de calendar sunt construite în jurul datelor reale.

**Decizie.** Editorul de orar este o grilă proprie (CSS grid și `dnd-kit`), cu carduri care afișează recurența, harta de fezabilitate suprapusă în timpul tragerii și vederi pe grupă, profesor, sală și clădire. Vederile cu date (orarul meu, orarul grupei pe o săptămână anume, ocuparea unei săli) folosesc `react-big-calendar` peste ocurențele materializate.

**Consecințe.** Control complet asupra experienței principale a secretariatelor, fără a lupta cu presupunerile unei componente de calendar. Costul este că grila proprie trebuie construită și testată, inclusiv virtualizarea pentru vederile mari și accesibilitatea la tastatură.

**Alternative respinse.** *Doar componenta de calendar*: ar forța o „săptămână-tip” fictivă, cu date false, fără vederi pe resurse adecvate pentru paritate și module. *Calendar cu vederi pe resurse (FullCalendar)*: vederi foarte bune, dar pluginurile de resurse au licență comercială.

### ADR-0012 · Email: șabloane React Email exportate, randate în .NET

**Context.** Emailurile trebuie să aibă un design întreținut comod, în JSX (React Email), dar sunt declanșate de API-ul .NET, dintr-un outbox tranzacțional, iar .NET nu poate randa JSX.

**Decizie.** Șabloanele se scriu în React Email și se **exportă la build** în HTML cu marcaje Liquid (variabile, bucle pentru propunerile A/B/C). API-ul le randează cu biblioteca Fluid și le trimite prin SDK-ul .NET al Resend, din jobul care golește outbox-ul. Un test din CI verifică faptul că fiecare șablon exportat se randează cu datele de exemplu și că toate variabilele sunt definite.

**Consecințe.** Designul emailurilor rămâne în JSX, iar trimiterea rămâne tranzacțională și reîncercabilă în .NET, fără un serviciu Node separat în producție. Logica din șabloane trebuie ținută simplă: textele calculate se produc în .NET și ajung în șablon ca șiruri.

**Alternative respinse.** *Endpoint intern în Next.js care randează și trimite*: o dependență la rulare între API și frontend și trimitere în afara tranzacției. *Șabloane direct în .NET*: pierde ergonomia React Email.

### ADR-0013 · Motorul de generare este un algoritm memetic cu evaluare incrementală

**Context.** Formularea „de manual” a unui algoritm genetic pentru orare — codificare directă, scor scalar care amestecă violările hard și penalizările soft, recombinare pe puncte, mutație aleatoare, reevaluarea completă a fiecărui individ și un singur fir — pierde ordonarea dintre constrângerile hard și soft, produce platouri la saturație și nu scalează pe instanțe mari. Literatura arată că niciun algoritm genetic pur nu a câștigat competițiile internaționale de orare, că singurul algoritm genetic la nivelul stadiului cunoașterii pe orare este memetic — algoritm genetic combinat cu căutare locală pe vecinătăți mari [Abdullah și Turabieh, 2012] — și că fără căutare locală un algoritm genetic nu găsește nici măcar soluții fezabile pe date reale [Alkan și Özcan, 2003]. Cadrele mature de planificare folosesc evaluare incrementală și scor lexicografic, hard înaintea soft. Platforma are în plus cerințe pe care un algoritm genetic pur nu le acoperă: 0 violări hard în cel mult 5 minute (N-01), micro-solver interactiv în 300 ms (N-02), replanificare cu stabilitate și reproductibilitate (N-08). Analiza completă este în [Stadiul cunoașterii](03-stadiul-cunoasterii.md).

**Decizie.** Motorul este un algoritm memetic pe patru straturi:

1. un **evaluator delta comun**, cu hărți de ocupare pe resursă, zi și interval de 5 minute, care calculează efectul unei mutări în timp proporțional cu dimensiunea ei, cu revenire; folosit identic de mutația genetică, de căutarea locală și de micro-solver;
2. **căutare locală pe fiecare descendent** (*Late Acceptance Hill Climbing*, cu buget de mutări) și căutare lungă pe elită, periodic;
3. **algoritmul genetic ca schelet**: selecție prin turneu pe un comparator lexicografic (violări hard, apoi penalizare soft), recombinare pe blocuri cu reinserție constructivă, mutații specifice domeniului alese adaptiv, populație *steady-state* fără duplicate, inițializare constructivă;
4. **insule**: opt insule logice fixe, multiplexate pe firele disponibile, cu migrare sincronă rară și generatoare de numere aleatoare deterministe per insulă, astfel încât rezultatul să fie identic pe 1, 2, 4 sau 8 fire, pe aceeași platformă.

Scorul de 0–100 % rămâne doar un indicator de interfață pentru soluțiile fezabile și nu participă la selecție.

**Consecințe.** Ținta de timp devine accesibilă, iar un singur evaluator servește generarea, căutarea locală și micro-solverul; explicația „de ce nu aici” din editor se obține din același evaluator; comparația cu o căutare locală simplă pe același evaluator devine echitabilă. Devine mai greu: evaluatorul delta trebuie să fie corect (testat pe proprietăți: rezultatul incremental este egal cu cel complet), operatorii trebuie să fie și vecinătăți ale căutării locale, iar bucla principală trebuie să aloce aproape zero memorie. Contribuția reală a recombinării și a insulelor peste căutarea locală singură se măsoară prin ablație. Detaliile sunt în [Algoritmul](06-algoritmul.md) și [Parametri și reglaje](07-parametri-si-reglaje.md).

**Alternative respinse.** *Algoritm genetic canonic, cu evaluare delta*: mai simplu, dar fără suport empiric pe orare. *Doar căutare locală, fără populație*: la nivelul stadiului cunoașterii pe instanțe standard, dar pierde paralelismul natural pe insule, diversitatea și vizualizarea evolutivă; rămâne termen de comparație în experimente. *Mateuristică bazată pe programare liniară în numere întregi*: depinde de un solver comercial și cere resurse mari. *Hiper-euristici*: robuste între instanțe, dar nu dau calitate maximă pe o instanță fixă.

### ADR-0014 · Serializarea tuturor scrierilor în registrul de angajamente

**Context.** ADR-0005 serializa cu un lacăt pe semestru doar publicările și aplicările de propuneri. Registrul mai este scris însă și de alte operații: ancorarea cuplajelor, rezervările SG, aprobarea și revocarea forței majore, reprogramările punctuale. Dacă una dintre ele scrie neserializat, reverificarea unei publicări concurente nu o vede, iar conflictul este prins doar de constrângerea de excludere, ca eroare fără raport explicativ. Nivelul de izolare contează la fel de mult: în `REPEATABLE READ` și `SERIALIZABLE`, imaginea tranzacției se fixează la prima instrucțiune, deci, dacă aceasta este chiar obținerea lacătului, imaginea se ia înainte de așteptare și reverificarea este oarbă.

**Decizie.** Orice operație care scrie în registrul de angajamente ia lacătul pe semestru (`pg_advisory_xact_lock`) ca primă instrucțiune a tranzacției: publicarea, aplicarea unei propuneri (inclusiv decizia SG la escaladare), trimiterea și respingerea plasării unui cuplaj, rezervarea SG, cererea de forță majoră pe o propunere, aprobarea, respingerea și revocarea forței majore, reprogramarea punctuală, arhivarea semestrului. Aceste tranzacții rulează în `READ COMMITTED`. După lacăt urmează reverificarea pe starea curentă, apoi scrierea; constrângerea de excludere rămâne plasa de siguranță, iar o violare ajunge la utilizator ca `409` cu codul de conflict al operației. Scrierile în lot folosesc `INSERT … SELECT FROM unnest(…)`, nu `COPY`. Blocările pe rânduri se iau după lacăt, mereu în aceeași ordine: versiune → ocurențe → angajamente → discuție. Efectele din afara bazei rulează după commit.

**Consecințe.** Reverificarea oricărei scrieri vede toate scrierile anterioare din semestru; conflictele ajung la utilizator ca raport, nu ca eroare de constrângere. Scrierile în registru dintr-un semestru devin strict secvențiale; la volumul unei universități (câteva publicări pe zi în faza de publicare, rezervări ocazionale) așteptarea este de ordinul secundelor, iar inserarea în lot ține publicarea sub ținta N-03 — încadrarea rămâne de confirmat prin măsurători. Fiecare operație nouă care scrie angajamente trebuie să treacă prin același serviciu de tranzacție, iar testele de concurență acoperă fiecare pereche de operații. Mutările din editor nu iau lacătul, pentru că nu scriu în registru.

**Alternative respinse.** *Lacăt doar pentru publicare și aplicarea propunerilor*: lasă ferestre în care o rezervare sau o ancorare scapă reverificării. *`SERIALIZABLE` fără lacăt*: conflictul este detectat, dar prin anularea tranzacției și reîncercarea întregii publicări; serializarea explicită este mai simplă și mai previzibilă. *`REPEATABLE READ` cu lacăt*: imaginea se ia înainte de obținerea lacătului, deci reverificarea ratează publicarea concurentă.

### ADR-0015 · Performanța interfeței și a API-ului; PWA cu citire offline și notificări push

**Context.** Specificația fixa țintele motorului și ale operațiilor critice (generarea, *what-if*, publicarea, citirile uzuale), dar nu și felul în care se construiește interfața ca să fie rapidă: strategia de cache în browser și pe server, preîncărcarea, numărul de cereri până la server pentru un ecran, bugetele de încărcare. Lipsea și o cale de a anunța utilizatorul când nu are aplicația deschisă, alta decât emailul. Profesorii și studenții își consultă orarul mai ales pe telefon, iar o oră mutată sau anulată trebuie să ajungă imediat la ei; ecranele profesorului cereau deja „orarul salvat local” fără rețea. Toate acestea trebuie fixate de la prima fază: adăugate după ce există zeci de ecrane, ar cere rescrierea încărcării datelor pe fiecare.

**Decizie.**

- *Interfața.* Scheletul fiecărei pagini se prerandează, iar datele vin în *streaming*; datele care se schimbă rar se cache-uiesc pe serverul Next.js cu etichete invalidate de evenimentele de domeniu. Datele independente se cer în paralel, fără cascade. În browser, TanStack Query are o durată de valabilitate declarată pe tip de resursă, primește datele încărcate pe server, face mutările din editor optimist, cu revenire la eroare, și invalidează la evenimentele SignalR. Ecranele grele se preîncarcă la intenția de navigare. Codul se împarte pe rute, componentele grele se încarcă la cerere, iar React Compiler e activ.
- *PWA.* Aplicația e instalabilă pe telefon și pe desktop (manifest și *service worker* Serwist). Orarul propriu al profesorului și al studentului se citește offline, din ultima versiune primită, marcată cu data actualizării; fără rețea nu se scrie nimic.
- *Notificările push.* Web Push, cu chei VAPID, devine al treilea canal, lângă notificarea din aplicație și email. Utilizatorul se abonează explicit, din preferințe, câte un abonament pe dispozitiv (tabela `push_subscription`), revocabil separat. Implicit, push primește evenimentele marcate „imediat”; notificarea conține doar titlul evenimentului și legătura spre ecran. Livrarea trece prin același *outbox* ca emailul, cu un job Hangfire și reîncercări; abonamentele respinse de serviciul de push (`404`/`410`) se șterg automat. Pe iOS, push funcționează doar pentru aplicația instalată pe ecranul principal.
- *API-ul.* Ecranele-tablou au fiecare un endpoint agregat, cu interogările independente rulate în paralel (`Task.WhenAll`, fiecare cu propriul `DbContext`). GET-urile cu `ETag` răspund `304 Not Modified`. Datele de referință stau în `HybridCache` (memorie locală, cu Redis ca al doilea nivel), cu invalidare pe etichete la scriere; răspunsurile care nu depind de utilizator (fluxurile ICS, orarele publicate) trec prin *output caching*; răspunsurile se comprimă Brotli. Căile citite des folosesc proiecții directe în DTO-uri, citiri fără urmărirea modificărilor (`AsNoTracking`), interogări compilate și paginare după cheie.
- *Bugetele.* LCP ≤ 2,5 s, INP ≤ 200 ms, CLS ≤ 0,1 (p75, 4G simulat), JavaScript la prima încărcare ≤ 200 KB comprimat pe rută (editorul ≤ 350 KB), o cerere de date la prima încărcare a unui ecran-tablou (N-10). Se verifică la fiecare cerere de integrare, iar o depășire oprește integrarea; în producție, valorile reale se colectează cu `web-vitals`.

**Consecințe.** Ecranele se încarcă repede pe telefon și pe rețele slabe, orarul se poate consulta fără rețea, iar profesorii și studenții află imediat de o modificare, fără să depindă de email. Fiecare ecran nou urmează același tipar. În schimb, fiecare tip de resursă cere declarate durata de valabilitate și eticheta de invalidare, ecranele-tablou cer endpointuri în plus, iar *service worker*-ul cere versionare atentă: o versiune nouă a aplicației înlocuiește cache-ul vechi. Cheile VAPID devin un secret de instalare, tabela `push_subscription` intră în registrul prelucrărilor și în politicile de securitate la nivel de rând, iar utilizatorii de iOS trebuie îndrumați să instaleze aplicația.

**Alternative respinse.** *Aplicații mobile native*: rămân în afara versiunii 2.0; PWA dă instalarea, offline-ul și notificările fără un al doilea cod sursă și fără publicare în magazinele de aplicații. *Polling pentru prospețimea datelor*: SignalR există deja (ADR-0008) și invalidează exact ce s-a schimbat. *Firebase Cloud Messaging sau alt serviciu terț de notificări*: Web Push standard lucrează direct cu serviciile de push ale browserelor, fără un furnizor în plus în registrul prelucrărilor. *Un endpoint generic de tip GraphQL*: ar fi schimbat stilul întregului API pentru un câștig pe care endpointurile agregate îl dau doar pe ecranele unde contează.

### ADR-0017 · Autentificare cu emailul instituțional: parolă și cod pe email, domenii permise, înscrierea studenților

**Status.** Propus.

**Context.** Specificația punea pe primul loc autentificarea unică (SSO) cu directorul universității (Microsoft Entra ID sau Google Workspace). Pentru universitatea pilot, proiectul nu are acces la directorul universității, deci nu poate înregistra o aplicație în el. Toți utilizatorii au în schimb un email instituțional: personalul pe `rau.ro`, studenții pe `stud.rau.ro`. Invitațiile pentru toți studenții ar fi însemnat mii de emailuri, legate de importul grupelor.

**Decizie.**

- *Metodele.* Email și parolă, ca metodă principală, și un cod de 6 cifre trimis pe email, ca variantă secundară, prin Supabase Auth. Ecranul de autentificare are un singur buton, „Intră în GENESIS”; butonul pentru SSO nu se afișează. SSO-ul rămâne o capacitate pentru instituțiile cu director propriu și se activează din configurația instalării.
- *Domeniile permise.* Se acceptă doar adrese din lista instituției (`allowed_email_domains`; la pilot, `rau.ro` și `stud.rau.ro`), verificată de două ori: de un *hook* al furnizorului, care refuză crearea unui utilizator din alt domeniu, și de API, la legarea contului de profilul aplicației.
- *Personalul* intră doar prin invitație, trimisă pe un domeniu de personal.
- *Studenții* se înscriu singuri, cu adresa de pe domeniul studenților: la prima autentificare cu emailul verificat primesc rolul `student`, fără grupă, și nu văd niciun orar până când secretariatul facultății nu îi leagă de grupă, manual sau din importul grupelor; un student importat înainte de prima autentificare se leagă automat, după email.
- *Al doilea factor* (TOTP) este obligatoriu pentru `admin` și `general_secretariat`.
- *Protecțiile:* parole de minimum 12 caractere, cu respingerea celor compromise; limitarea încercărilor de autentificare și a trimiterilor de cod, pe adresă și pe IP; mesaje de eroare care nu spun dacă un email există.

**Consecințe.** Pilotul nu depinde de directorul universității, iar secretariatele nu mai trimit mii de invitații. În schimb, aplicația are parole de gestionat (resetare, reguli, limitarea încercărilor), livrarea emailului devine critică pentru coduri și confirmări, iar starea „student fără grupă” trebuie tratată în interfață și în autorizare. Modelul amenințărilor primește înscrierile în masă cu adrese de student, ghicirea parolelor și abuzul trimiterii de coduri ([Securitate](11-securitate.md)).

**Alternative respinse.** *SSO cu directorul universității*: nu e disponibil pentru pilot; rămâne opțiunea preferată pentru o instituție care îl oferă. *Doar invitații, și pentru studenți*: sigur, dar scump pentru secretariate și dependent de importul complet al studenților înainte de semestru. *Rolul dat după domeniu, pentru toți*: un angajat care nu e profesor ar primi rolul de profesor. *Doar cod pe email, fără parole*: fiecare autentificare ar depinde de livrarea emailului; rămâne varianta secundară.

## 11. Riscuri arhitecturale și datorie tehnică asumată

Arhitectura are câteva riscuri urmărite explicit și câteva compromisuri asumate conștient.

| Risc | Atenuare |
|------|----------|
| Evaluatorul incremental diverge de evaluarea completă într-un caz rar. | Teste pe proprietăți la fiecare *pull request*; verificarea completă la publicare; constrângerea de excludere ca plasă finală. |
| Publicarea unei facultăți mari depășește ținta de 5 secunde. | Inserarea în lot a angajamentelor; raportul de prepublicare în afara tranzacției; sincronizarea drafturilor după commit; partiționarea registrului ca rezervă. |
| Multe facultăți generează în paralel pe snapshoturi învechite, iar conflictele la publicare se înmulțesc. | Fazele planificării, cu cuplajele ancorate înainte de generare; penalizarea soft a resurselor din versiunile de lucru ale altora. |
| Granițele dintre module se erodează în timp. | Câte un context de persistență pe modul; teste de arhitectură în CI. |

Datoria tehnică asumată include: un singur nod pentru API și bază de date, fără înaltă disponibilitate (de rambursat dacă o universitate cere un nivel de serviciu garantat); limitele de rată ținute în memoria fiecărei instanțe API, potrivite unei instalări cu un singur nod; regulile de afișare a măștilor implementate de două ori (C# și TypeScript), ținute în acord printr-un fișier comun de vectori de test. Strategia de testare care verifică aceste decizii este descrisă în [Testare și evaluare](13-testare-si-evaluare.md).
