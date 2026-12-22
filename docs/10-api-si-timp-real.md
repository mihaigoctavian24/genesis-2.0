# API și timp real

Capitolul specifică toate interfețele prin care platforma GENESIS 2.0 comunică: API-ul REST consumat de aplicația web, autentificarea și autorizarea cererilor, joburile asincrone și cozile lor, evenimentele în timp real transmise prin SignalR, evenimentele de domeniu interne și corespondența lor cu notificările și emailurile, tokenurile de acțiune din email, fluxurile de calendar ICS, formatele de import și export (inclusiv schimbul de instanțe ITC-2019), erorile și regulile de versionare. Este referința pentru cine construiește un client al platformei sau vrea să înțeleagă cum circulă datele între componente. Componentele care expun aceste interfețe sunt descrise în [Arhitectura](04-arhitectura.md), entitățile din spatele resurselor în [Modelul de date](05-modelul-de-date.md), iar regulile de domeniu ale publicării și ale discuțiilor de conflict în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

Abrevieri și notații: **SG** — secretariatul general; **SF** — secretariatul unei facultăți; **DE** — decanatul; **PR** — profesorul; **ST** — studentul cu cont; **AD** — administratorul. Un *thread* este o discuție de conflict.

> **Stadiu:** contractul este proiectat complet și fixat înaintea implementării; el va fi generat din cod (`Genesis.Contracts`), iar documentul OpenAPI rezultat devine referința normativă. Exemplele JSON și SQL sunt schițe de proiectare. Limitele de rată sunt valori inițiale, de calibrat în pilot.

## 1. Stilul API-ului

### 1.1 Convenții

API-ul este **REST orientat pe resurse**, peste HTTPS, cu reprezentări JSON:

- **baza căilor** este `/api/v1`; toate căile din capitol sunt relative la ea (`GET /rooms` înseamnă `GET /api/v1/rooms`). Hubul SignalR (`/hubs/genesis`), fluxurile ICS (`/ics/…`), *webhook*-urile (`/webhooks/…`) și verificările de sănătate (`/health/…`) stau în afara bazei versionate, ca să nu se schimbe la o versiune majoră nouă;
- **resursele** sunt substantive la plural (`/rooms`, `/timetables/{id}/versions`); acțiunile care nu sunt simple modificări de stare sunt **subresurse-acțiune** cu `POST` (`POST /versions/{id}/publish`, `POST /proposals/{id}/votes`), ca fiecare să aibă propriile reguli de autorizare, idempotență și audit;
- **JSON** cu proprietăți `camelCase`; valorile enumerărilor sunt șirurile din baza de date, în `snake_case` (`"status": "pending_confirmation"`), deci același vocabular în SQL, C# și TypeScript;
- **identificatorii** sunt UUID v7, ca șiruri; **datele** au forma `YYYY-MM-DD`, **orele din șablonul săptămânal** `HH:mm`, **momentele** ISO 8601 cu decalaj (`2026-11-12T11:30:00+02:00`);
- **măștile de săptămâni** se transmit ca număr întreg pe 64 de biți (`"weekMask": 85`) și, în răspunsuri, și ca listă explicită (`"weeks": [1,3,5,7]`), pentru afișare ([Modelul de date](05-modelul-de-date.md#11-masca-de-săptămâni-în-date)). Un browser citește exact doar întregii până la 2^53, deci clientul construiește masca (`bigint`) din `weeks` sau din forma hexazecimală, nu din numărul JSON; în cereri, perioadele de predare se trimit ca liste de săptămâni, iar serverul calculează masca (un membru `weekMask` în corp se refuză cu `400`);
- **numerele** se trimit ca numere JSON: un număr scris ca șir (`"weeks": ["5"]`) se refuză cu `400 request.malformed`, la fel ca un corp căruia îi lipsește un membru obligatoriu sau care are `null` într-un membru obligatoriu; serverul nu completează valori implicite;
- în răspunsuri, câmpurile absente și `null` sunt echivalente la citire; la `PATCH` (JSON Merge Patch, RFC 7396), `null` șterge valoarea.

**Contractul este generat, nu scris de mână de două ori.** Obiectele de transfer (DTO) și evenimentele stau în proiectul `Genesis.Contracts`, din care `Microsoft.AspNetCore.OpenApi` produce documentul OpenAPI 3.1; din el se generează clientul TypeScript al aplicației web. Tipurile evenimentelor SignalR sunt exportate ca schemă JSON, din care se generează tot tipuri TypeScript. Regulile de afișare a măștilor au o implementare de referință în .NET și una în TypeScript, verificate pe același fișier de vectori de test.

### 1.2 Concurența optimistă

Resursele editabile întorc antetul `ETag`, format din identificatorul rândului și coloana de sistem `xmin` (de exemplu `"3f2a…c41d.8121403"`), deci eticheta unei resurse nu se potrivește niciodată altei resurse, chiar dacă rândurile au fost scrise în aceeași tranzacție. Orice `PUT`, `PATCH` sau `DELETE` pe ele cere `If-Match` cu valoarea primită (sau `*`, care se potrivește oricărei versiuni existente): fără antet, răspunsul este `428 Precondition Required`; cu un antet care nu se poate interpreta, `400 request.malformed`; cu o valoare depășită, `412 Precondition Failed`, iar corpul conține reprezentarea curentă și noul `ETag`, ca interfața să poată arăta „o colegă a mutat cardul între timp”.

**Colecțiile** Calendarului (`…/weeks`, `…/delivery-periods`, `…/phases`) au un `ETag` al colecției: o amprentă a semestrului și a versiunilor tuturor rândurilor, deci un `PUT` cu eticheta citită anterior reușește o singură dată, iar al doilea `PUT` concurent primește `412`. La clădiri, la catalogul de dotări și la componentele, formațiile și audiența unei oferte, unde nu există citire pe rând, `If-Match` primește și eticheta colecției; eticheta unei săli include părțile ei. `PUT /room-features/{key}` răspunde `201` la o cheie nouă și `200` la înlocuire. Zilele libere (`POST` și `DELETE …/exceptions`) nu au `If-Match`: sunt serializate pe semestru, iar două adăugări concurente ale aceleiași zile dau `201` și `409`.

Acțiunile `POST` care modifică starea unei versiuni de orar cer și ele `If-Match` cu `ETag`-ul versiunii: publicarea și aplicarea în lot a mutărilor (`POST /versions/{id}/placements/batch`). Pentru că mutarea unei plasări modifică doar rândul plasării, nu și pe cel al versiunii, lotul cere în plus `ifMatch` pe fiecare mutare, cu `ETag`-ul plasării; altfel ar putea suprascrie mutarea concurentă a unei colege. La publicare, schimbările de plasări făcute după raportul de prepublicare sunt prinse de amprenta raportului (§3.3).

### 1.3 Idempotența

Operațiile cu efecte costisitoare sau nereversibile acceptă antetul `Idempotency-Key` (un UUID generat de client pentru fiecare intenție): pornirea unei rulări, publicarea, aplicarea și votul unei propuneri, rezervările, cererile și deciziile de forță majoră, importurile și reprogramările. Cheia este memorată pe utilizator 24 de ore, în baza de date, în aceeași tranzacție cu operația, împreună cu o amprentă a corpului și cu răspunsul:

- aceeași cheie și același corp → același răspuns, fără reexecutare (antetul `Idempotent-Replayed: true`);
- aceeași cheie, alt corp → `422 idempotency.key_reused`;
- aceeași cheie pentru o operație asincronă încă în curs → `409 idempotency.in_progress`, cu `Location` spre resursa de urmărire.

Cheia are 8–128 de caractere ASCII tipăribile (altfel `400 request.malformed`). Amprenta cuprinde metoda și calea cu șirul de interogare. La `multipart/form-data` (importurile), amprenta cererii este SHA-256 al fișierului împreună cu câmpurile formularului și numele fișierului, nu corpul brut. Se memorează doar răspunsurile finalizate: o cerere concurentă cu aceeași cheie, care pierde cursa, primește răspunsul memorat al celei câștigătoare. `409 idempotency.in_progress` apare abia când operațiile asincrone rulează pe worker; până atunci importurile și celelalte operații cu cheie sunt sincrone. `Idempotent-Replayed` este expus prin CORS. Corpul memorat este `jsonb`: un răspuns reluat are aceeași valoare JSON, nu neapărat aceeași spațiere.

Clientul web generează cheia la deschiderea dialogului de confirmare, nu la apăsarea butonului, deci un dublu clic sau o reîncercare automată trimit aceeași cheie.

### 1.4 Paginare, sortare și filtrare

Listele mari (săli, ocurențe, discuții, notificări, audit, rulări) folosesc **paginare pe cursor**: `?limit=50&cursor=<opac>`, cu `limit` între 1 și 200 (implicit 50).

```json
{ "items": [ … ], "nextCursor": "eyJrIjoiMjAyNi0xMS0wNVQxMDowMDowMFoiLCJpZCI6IjAxOTMuLi4ifQ", "hasMore": true }
```

Cursorul este un șir opac care codifică valoarea cheii de sortare și identificatorul ultimului element (paginare *keyset*), deci paginile rămân stabile când se inserează rânduri noi și nu cer `OFFSET`. Listele ordonate după mai multe chei (săli, discipline, oferte, profesori) folosesc un cursor compus, versionat, cu cel mult 8 chei tipate și cel mult 1 024 de caractere; un cursor emis pentru altă ordine sau alterat dă `400 request.malformed`. Listele mici și mărginite (facultățile, perioadele unui semestru, plasările unei versiuni) se întorc întregi.

**Sortarea** se cere prin `sort=câmp` sau `sort=-câmp` (descendent), doar pe câmpurile listate pentru fiecare resursă. **Filtrarea** folosește parametri expliciți, numiți ca proprietățile resursei; filtrele repetate se combină prin „sau” (`status=open&status=voting`), iar filtre diferite prin „și”. Dotările sălilor au o sintaxă dedicată: `feature=projector` (boolean), `feature=pcs>=24` (comparație numerică), `feature=os:linux` (enumerare). Gramatica unei expresii `feature` este `cheie`, `cheie>=n`, `cheie<=n`, `cheie=n` (dotare numerică, `n` între 0 și 100 000) sau `cheie:valoare` (enumerare sau text); o cerere poartă cel mult 16 expresii, combinate prin „și”, spre deosebire de `type` și `building`, care se combină prin „sau”. O cheie din afara catalogului dă `400 spaces.room.unknown_feature`, cu cele mai apropiate chei ca sugestii. Exemplu: `GET /rooms?minCapacity=50&floor=2&feature=projector&feature=pcs>=24`; sălile libere într-un interval se cer prin `GET /rooms/availability`, cu aceleași filtre. `GET /rooms` ia și `purpose` (`planning` implicit, `events`, `all`), `includeVirtual` (implicit `false`) și `sort` ∈ `capacityFit`, `number`, `name`.

### 1.5 Operațiile asincrone

Operațiile care durează mai mult de câteva secunde (rulări, importuri, exporturi, reparări în masă) răspund `202 Accepted` cu `Location` spre o resursă de urmărire (`/runs/{id}`, `/imports/{id}`, `/exports/{id}`). Starea se citește prin `GET` pe acea resursă și, pentru rulări, se primește în timp real prin SignalR (§5). Resursele de urmărire au aceleași reguli de autorizare ca operația care le-a creat. Până când execuția trece pe worker, importurile rulează sincron: `POST /imports/{kind}` și `POST /imports/{id}/commit` întorc `202` cu jobul deja în starea finală, cu același contract ca la o operație asincronă. Politica de limitare a importurilor permite, implicit, 10 previzualizări pe oră și utilizator; aplicarea (`commit`) și reluarea unei încărcări cu aceeași `Idempotency-Key` nu consumă din ea, ca un client care și-a pierdut răspunsul să afle rezultatul.

### 1.6 Limitarea ratei

Limitarea folosește middleware-ul de limitare a ratei din ASP.NET Core, cu partiții pe utilizator (sau pe token, la căile publice). Răspunsul la depășire este `429 Too Many Requests`, cu antetul `Retry-After` și codul `rate_limit.exceeded`.

| Politică | Se aplică la | Limită inițială | Partiție |
|----------|--------------|-----------------|----------|
| `whatif` | harta de fezabilitate și evaluarea *what-if* | 10 cereri pe secundă, plus semaforul global al micro-solverului | utilizator |
| `whatif-suggest` | propunerile *what-if* | cel mult 2 cereri concurente; peste limită, `429` sau coada `solver` | utilizator |
| `runs` | pornirea rulărilor | 5 pe minut, plus o singură rulare activă pe orar | facultate |
| `publish` | publicarea și publicarea parțială | 3 pe minut, plus serializarea pe semestru | facultate |
| `imports` | încărcările de import care rulează o previzualizare (nu aplicarea, nu reluările idempotente) | 10 pe oră; fișier de cel mult 10 MB | utilizator |
| `action-token` | cererile paginii de confirmare a acțiunilor din email | 10 pe minut; cel mult 5 încercări eșuate pe token, după care tokenul este invalidat | IP; token |
| `ics` | fluxurile ICS | 60 pe oră pe token, 600 pe oră pe IP | token; IP |
| `messages` | mesajele din discuții | 30 pe minut | utilizator |
| `auth-sensitive` | atribuirea rolurilor, invitațiile | 30 pe minut | utilizator |
| `anon` | rutele publice (datele instituției pentru ecranul de autentificare) | 120 pe minut | IP |
| `hook` | hook-ul furnizorului de identitate | 600 pe minut | IP |
| `default` | celelalte căi autentificate | 600 pe minut | utilizator |

Utilizatorii autentificați sunt partiționați după revendicarea `sub` validată, ceilalți după adresa conexiunii, corectată din antetele `X-Forwarded-*` doar când vin de la o rețea de încredere. Limitele sunt ținute în memoria fiecărei instanțe API, ceea ce se potrivește unei instalări cu un singur nod API; dacă API-ul trece pe mai multe instanțe, limitele relevante pentru securitate trec pe un limitator cu stare în Redis.

### 1.7 Corelarea și observabilitatea

Fiecare cerere primește sau propagă contextul W3C `traceparent`. Identificatorul de urmă este întors în câmpul `traceId` al erorilor și în antetul `X-Correlation-Id`, este scris în jurnalul de audit, este transmis joburilor Hangfire ca parametru și apare în evenimentele SignalR produse de cerere. Astfel, o mutare din editor poate fi urmărită de la clic până la emailul trimis.

### 1.8 Cache-ul și cererile condiționate

Cache-ul este organizat pe trei niveluri, astfel încât un ecran să ceară cât mai puține date și niciodată aceleași date de două ori (T-12, N-10, ADR-0015):

- **Cererile condiționate.** GET-urile care întorc `ETag` acceptă `If-None-Match`: dacă resursa nu s-a schimbat, răspunsul este `304 Not Modified`, fără corp. Mecanismul este același `ETag` folosit la concurența optimistă (§1.2). Atât `200`, cât și `304` poartă `Cache-Control: private, no-cache` și `Vary: Authorization`: doar cache-ul propriu al clientului poate păstra răspunsul și îl revalidează la fiecare folosire; celelalte răspunsuri ale API-ului au `no-store`.
- **Cache-ul pe server.** Datele de referință care se schimbă rar (calendarul semestrului, grilele orare, clădirile și catalogul dotărilor, structura academică) stau în `HybridCache`: un nivel în memoria procesului API (30 de secunde) și un al doilea în Redis (10 minute). Intrările poartă etichete (`ref:calendar:…`, `ref:time-grids`, `ref:spaces`, `ref:academic:…`), invalidate după commit la scrierea datelor respective; o eroare a cache-ului nu oprește cererea, care se răspunde din baza de date. Sălile nu se țin în cache: căutarea și citirea lor rulează direct în SQL, pe indexurile tabelei `room`, deci văd mereu rândurile confirmate. Invalidarea este logică pe instanța curentă și în Redis, deci, cu mai multe instanțe API, memoria locală a celorlalte poate servi o valoare veche cel mult 30 de secunde. Răspunsurile care nu depind de utilizator, adică fluxurile ICS și orarele publicate consultate cu cont, trec prin *output caching*. Toate răspunsurile se comprimă Brotli. Căile citite des folosesc proiecții directe în obiectele de transfer, citiri fără urmărirea modificărilor (`AsNoTracking`), interogări compilate și paginare după cheie (§1.4).
- **Cache-ul în browser.** Aplicația web ține datele în TanStack Query, cu o durată de valabilitate (`staleTime`) declarată într-un singur loc pentru fiecare tip de resursă. Datele încărcate pe serverul Next.js se transmit în cache-ul clientului, deci nu se cer a doua oară. Invalidarea vine din evenimentele SignalR (§5.4): un eveniment subțire marchează învechite exact interogările atinse, care se recitesc prin REST; nu există interogare periodică (*polling*).
- **Preîncărcarea.** Legăturile vizibile se preîncarcă implicit. Pentru ecranele grele (editorul, generarea, discuția de conflict), datele se cer deja la intenția de navigare (trecerea mouse-ului sau focusul pe legătură), astfel încât deschiderea lor nu mai așteaptă o cerere nouă.

Orarul propriu al profesorului și al studentului se păstrează în plus local, în IndexedDB, ca să poată fi citit fără rețea (N-11); fără rețea, aplicația nu trimite nicio scriere.

## 2. Autentificarea și autorizarea cererilor

### 2.1 Autentificarea

Toate căile versionate cer `Authorization: Bearer <JWT>`, emis de furnizorul de identitate — Supabase Auth sau orice furnizor OpenID Connect. API-ul validează **local** semnătura asimetrică a tokenului [Jones et al., 2015] cu cheile publicate de furnizor (JWKS), ținute în cache, și verifică emitentul (`iss`), audiența (`aud = authenticated`) și expirarea (`exp`); nu apelează furnizorul la fiecare cerere.

Tokenul identifică doar utilizatorul (`sub`). **Rolurile nu stau în token**, ci în baza aplicației, de unde se încarcă la fiecare cerere, cu un cache Redis de cel mult 60 de secunde, invalidat explicit după commitul fiecărei schimbări de rol sau de stare. O schimbare de rol are deci efect imediat, fără reautentificare, iar conexiunile de timp real ale utilizatorului se închid (§5.1). O identitate autentificată la furnizor, dar fără cont provizionat în aplicație (personal fără invitație validă, adresă din afara domeniilor permise, cont suspendat sau dezactivat, email schimbat față de contul aplicației), primește `403 identity.not_provisioned`; emailul din token se compară cu domeniile permise la fiecare cerere. Personalul este invitat de aplicație; studenții de pe domeniul studenților primesc contul la prima autentificare, cu rolul `student` și fără grupă, iar până la legarea de o grupă nu vede niciun orar (`GET /me` raportează `state = student_without_group`; ADR-0017; [Securitate](11-securitate.md)).

**Al doilea factor.** Pentru conturile administratorilor și ale secretariatului general, endpoint-urile de administrare, aprobarea forței majore și atribuirea rolurilor cer o sesiune cu al doilea factor (revendicarea `aal` = `aal2`). Nivelul `aal2` ridică privilegiile: într-o sesiune `aal1`, rolurile `admin` și `general_secretariat` nu se numără printre rolurile efective, iar răspunsul este `403 auth.mfa_required`, nu `auth.forbidden`; interfața deschide dialogul de verificare a codului. `GET /me` raportează `mfa = { required, aal }`.

**Căile fără JWT** sunt puține și au fiecare propriul mecanism:

| Cale | Credențiala |
|------|-------------|
| `GET /ics/{token}.ics` | tokenul aleator al fluxului de calendar, revocabil (§8) |
| `POST /action-tokens/inspect`, `POST /action-tokens/confirm` | tokenul de acțiune din email, în corpul cererii (§7.4) |
| `POST /webhooks/resend` | semnătura furnizorului de email |
| `POST /auth/hooks/before-user-created` | semnătura *Standard Webhooks* a furnizorului de identitate (hook intern, absent din contractul OpenAPI) |
| `GET /institution` | — (anonim: numele instituției, sigla și domeniile permise, pentru ecranul de autentificare) |
| `GET /health/live`, `GET /health/ready` | — (fără date) |

Pentru SignalR, același JWT se transmite ca parametru `access_token` în adresa de conectare — singurul mod posibil pentru WebSocket în browser —, acceptat doar pe calea hubului și eliminat din jurnalele *reverse proxy*-ului și ale API-ului (§5.1).

### 2.2 Autorizarea

Autorizarea are două niveluri:

1. **politica de rol**, declarată pe endpoint (de exemplu „doar secretariatul general” sau „secretariatul facultății”);
2. **verificarea pe resursă**, după încărcarea obiectului: facultatea care deține orarul, seria, formația sau discuția trebuie să fie în domeniul rolului utilizatorului; pentru discuții, utilizatorul trebuie să fie participant, secretariatul general sau decanatul unei facultăți implicate (care citește și comentează, fără să voteze).

**Regula de răspuns:** dacă utilizatorul nu are drept de *citire* asupra resursei, răspunsul este `404` — existența orarelor, discuțiilor sau rezervărilor altor facultăți nu se dezvăluie; dacă o poate citi, dar nu are dreptul la acțiunea cerută, răspunsul este `403`. Securitatea la nivel de rând din baza de date rămâne un strat secundar ([Modelul de date](05-modelul-de-date.md#17-securitatea-datelor-rls-defensiv)).

## 3. Resursele principale

### 3.1 Harta resurselor

Resursele sunt grupate pe cele paisprezece module ale API-ului. Săgețile continue indică ierarhia căilor, iar cele punctate legăturile principale dintre resurse din module diferite.

```mermaid
flowchart LR
    subgraph ID["Identity"]
        ME["/me"]
        USR["/users"]
        INST["/institution · /search"]
    end
    subgraph CAL["Calendar"]
        SEM["/semesters"]
        SEMW["weeks · delivery-periods · exceptions · phases · archive"]
        TG["/time-grids"]
    end
    subgraph SPC["Spaces"]
        ROOM["/buildings · /rooms"]
    end
    subgraph BKG["Bookings"]
        BOOK["/bookings"]
    end
    subgraph ACA["Academic"]
        OFF["/faculties · /programs · /groups · /courses · /offerings"]
        SER["/couplings · /series"]
    end
    subgraph AVL["Availability"]
        TCH["/teachers"]
        TCHX["availability · unavailabilities"]
    end
    subgraph RUL["Rules"]
        RULE["/rules · /engine-profiles"]
    end
    subgraph TTB["Timetabling"]
        TT["/timetables"]
        RUN["/runs"]
        VER["/versions"]
        WI["/what-if"]
    end
    subgraph PBL["Publishing"]
        PUB["/versions/id/publish"]
        OCC["/occurrences"]
    end
    subgraph CNF["Conflicts"]
        THR["/conflicts · /proposals"]
    end
    subgraph OVRM["Overrides"]
        OVR["/overrides"]
    end
    subgraph NTF["Notifications"]
        NOT["/me/notifications · /action-tokens"]
    end
    subgraph EXC["Exchange"]
        IMP["/imports · /exports"]
        ICS["/me/ics-feeds · /ics"]
    end
    subgraph AUD["Audit"]
        AUDE["/audit-events"]
    end
    SEM --> SEMW
    TCH --> TCHX
    TT --> RUN
    TT --> VER
    VER --> PUB
    RUN -.->|"produce"| VER
    PUB -.->|"deschide"| THR
    PUB -.->|"materializează"| OCC
    THR -.->|"validate de"| WI
    OVR -.->|"justificat de"| THR
    BOOK -.->|"poate deschide"| THR
    TCHX -.->|"deschide"| THR
    NOT -.->|"votează în"| THR
    OCC -.->|"alimentează"| ICS
```

### 3.2 Catalogul pe domenii

Tabelul prezintă endpoint-urile principale, grupate pe domenii. Antetele `ETag`/`If-Match` se aplică tuturor resurselor editabile; erorile generale (`401`, `404`, `412`, `428`, `429`, `validation.failed`) se aplică peste tot.

| Domeniu (modul) | Endpoint-uri principale | Roluri |
|-----------------|-------------------------|--------|
| Identitate (`Identity`) | `GET/PATCH /me`, `GET /me/schedule?from=&to=`, `GET /me/conflicts`; `GET /users`, `GET /users/{id}`, `GET /users/invitations`, `POST /users/invitations` (1–500 de rânduri, cu rezultat pe rând și `signInUrl`; și `…/revoke`), `PUT /users/{id}/roles` (cu `If-Match`; cel puțin un rol rămâne), `POST /users/{id}/suspend`, `…/reactivate`, `…/deactivate`, `…/anonymize`; `GET /groups/{groupId}/students`, `POST /groups/{groupId}/students` (rezultat `linked`, `pending`, `already_linked` sau `already_pending`), `DELETE /groups/{groupId}/students/{userId}`, `POST /groups/{groupId}/students/pending/remove` (adresa în corp, niciodată în URL); `GET /institution` (anonim), `PUT /institution`; `GET /search` | toți (`/me`); AD și SG (utilizatori; SG fără conturile `admin` și `general_secretariat`); SF invită doar profesori ai facultății proprii și gestionează studenții grupelor facultății proprii; studenții unei grupe îi citesc și decanatul facultății și SG, iar îi modifică doar SF-ul facultății și administratorul |
| Calendar (`Calendar`) | `GET/POST /academic-years`, `GET/POST /semesters`, `GET/PATCH /semesters/{id}` (deschiderea planificării și datele), `GET/PUT /semesters/{id}/weeks`, `GET/PUT /semesters/{id}/delivery-periods`, `GET/POST /semesters/{id}/exceptions`, `DELETE /semesters/{id}/exceptions/{exceptionId}`, `GET/PUT /semesters/{id}/phases`, `GET/POST /time-grids`, `GET/PATCH /time-grids/{id}`, `GET /semesters/{id}/dashboard`, `GET /semesters/{id}/occupancy-heatmap`, `POST /semesters/{id}/reminders`, `POST /semesters/{id}/archive` | SG scrie; ceilalți citesc |
| Spații (`Spaces`) | `GET/POST/PATCH /buildings`, `GET/POST /rooms`, `GET/PATCH /rooms/{id}`, `PUT /rooms/{id}/composition` (săli divizibile), `GET /rooms/availability?from=&to=&minCapacity=` (în modulul `Bookings`; SG, SF și administratorul), `GET /rooms/{id}/occupancy?week=`, `GET /room-features`, `PUT /room-features/{key}` | SG scrie (cu al doilea factor); SF filtrează și citește |
| Rezervări (`Bookings`) | `GET/POST /bookings`, `POST /bookings/{id}/confirm`, `…/reject`, `…/cancel` | SG; SF poate cere o rezervare |
| Structură academică și cuplaje (`Academic`) | `GET/POST /faculties`, `GET /faculties/{id}/checklist?semester=` (lista de verificare a pregătirii facultății, în modulul `Exchange`), `/departments`, `/programs`, `/groups` (arbore), `/courses`, `/offerings` (și `POST /offerings/generate`), `/offerings/{id}/components`, `/offerings/{id}/sections`, `/offerings/{id}/audience`, `POST /offerings/{id}/audience/{groupId}/accept`, `…/reject`, `…/comment`, `GET /couplings`, `GET /series/{id}`, `POST /series/{id}/anchor` | SF scrie; SG, administratorul și decanatul citesc |
| Profesori și disponibilitate (`Availability`) | `GET/POST /teachers`, `GET/PATCH /teachers/{id}`, `PUT /teachers/{id}/affiliations`, `GET/PUT /teachers/{id}/availability` (cu `editedOnBehalf`, care la citire spune dacă ultima înlocuire a fost făcută de secretariat în numele profesorului; lista `affectedPublishedOccurrences` e vidă cât timp nu există orare publicate), `POST /teachers/{id}/unavailabilities/preview`, `POST /teachers/{id}/unavailabilities`, `…/{uid}/withdraw`, `GET /teachers/{id}/schedule?from=&to=` | PR (propria disponibilitate); SF (profesorii afiliați, în numele lor) |
| Reguli și profiluri (`Rules`, `Timetabling`) | `GET/POST /rules`, `GET/PATCH/DELETE /rules/{id}`, `GET /rule-types` (cele 17 tipuri, cu schema parametrilor), `GET/POST/PATCH /engine-profiles` | SF; SG pentru profilurile instituției (`PATCH`) |
| Rulări (`Timetabling`) | `GET /timetables/{id}/preflight`, `POST /timetables/{id}/runs`, `GET /timetables/{id}/runs`, `GET /runs/{id}`, `GET /runs/{id}/progress`, `DELETE /runs/{id}` (anulare), `GET /runs/{id}/snapshot` (depanare) | SF; DE citește; AD doar snapshot-ul |
| Orare, versiuni, plasări (`Timetabling`) | `GET /timetables?faculty=&semester=`, `GET/POST /timetables/{id}/versions`, `GET /versions/{id}`, `POST /versions/{id}/discard`, `GET /versions/{id}/placements`, `PATCH /versions/{id}/placements/{seriesId}` (mutarea din editor), `POST /versions/{id}/placements/batch`, `POST /versions/{id}/lock`, `GET /versions/{id}/compare/{otherId}`, `GET /versions/{id}/conflicts`, `GET/PUT /versions/{id}/reconciliation…` | SF |
| What-if și micro-solver (`Timetabling`) | `POST /what-if/feasibility-map` (harta verde/galben/roșu a unei serii), `POST /what-if/evaluate` (efectele unei liste de modificări), `POST /what-if/suggest` (propunerile A/B/C pentru o țintă), `GET /what-if/jobs/{id}` (sugestii asincrone) | SF |
| Publicare (`Publishing`) | `POST /versions/{id}/publish-report`, `POST /versions/{id}/publish`, `POST /versions/{id}/publish-partial`, `POST /semesters/{id}/faculties/{facultyId}/partial-publish-permission`, `GET /versions/{id}/diff` | SF; SG acordă permisiunea de publicare parțială |
| Ocurențe (`Publishing`) | `GET /occurrences`, `GET /occurrences/{id}`, `POST /occurrences/{id}/reschedule`, `…/substitute`, `…/cancel` | SF |
| Conflicte (`Conflicts`) | `GET/POST /conflicts`, `GET /conflicts/{id}`, `GET/POST /conflicts/{id}/messages`, `POST /conflicts/{id}/read`, `PUT/DELETE /conflicts/{id}/watch`, `POST /conflicts/{id}/proposals`, `POST /proposals/{id}/votes`, `POST /proposals/{id}/withdraw`, `POST /conflicts/{id}/escalate`, `POST /conflicts/{id}/decide`, `POST /conflicts/{id}/participants` | participanții; SG decide la escaladare; DE citește, scrie mesaje și urmărește |
| Forță majoră (`Overrides`) | `GET/POST /overrides`, `GET /overrides/{id}`, `POST /overrides/{id}/approve`, `…/reject`, `…/revoke`, `GET /overrides/report` | SF cere; SG (și DE, dacă instituția configurează dubla aprobare) decide |
| Notificări (`Notifications`) | `GET /me/notifications`, `POST /me/notifications/{id}/read`, `GET/PUT /me/notification-preferences`, `POST /action-tokens/inspect`, `POST /action-tokens/confirm` | toți; tokenurile de acțiune fără JWT |
| Push (`Notifications`) | `GET /push/vapid-public-key` (cheia publică VAPID a instalării), `POST /me/push-subscriptions` (abonarea dispozitivului curent: `endpoint`, cheile `p256dh` și `auth`, eticheta dispozitivului), `DELETE /me/push-subscriptions/{id}` (revocarea unui dispozitiv); abonamentele respinse de serviciul de push (`404`/`410`) se șterg automat | toți, fiecare pentru propriile dispozitive |
| Ecrane-tablou (agregate) | `GET /dashboards/sg?semester=` (tabloul SG), `GET /dashboards/faculty/{id}?semester=` (tabloul facultății), `GET /me/week?from=` (săptămâna profesorului și ziua studentului): tot ce afișează ecranul la prima încărcare, într-o singură cerere; interogările independente rulează în paralel pe server, fiecare cu propriul context de persistență; răspund cu `ETag` și `304` | SG; SF și decanatul facultății; profesorii și studenții |
| Calendar personal (`Exchange`) | `GET/POST /me/ics-feeds`, `POST /me/ics-feeds/{id}/rotate`, `DELETE /me/ics-feeds/{id}`, `GET /ics/{token}.ics` | toți; fluxul fără JWT |
| Import și export (`Exchange`) | `GET /imports/templates/{kind}`, `POST /imports/{kind}`, `GET /imports/{id}`, `POST /imports/{id}/commit`, `POST /imports/itc2019`, `POST /imports/ectt`, `POST /exports`, `GET /exports/{id}`, `GET /exports/{id}/file` | SG și AD (săli, utilizatori), SF (profesori, planuri, discipline, grupe; doar în facultatea proprie), AD (instanțe standard) |
| Audit (`Audit`) | `GET /audit-events`, `GET /audit-events/export` | SG, AD; SF și DE pentru facultatea proprie |
| Administrare | `GET /admin/system`, `GET /admin/jobs`, `POST /admin/email-test`, `GET /health/live`, `GET /health/ready`, `POST /webhooks/resend` | AD; sănătatea și webhook-ul fără JWT |

### 3.3 Câteva contracte cu semantică specială

**Pornirea unei rulări** (`POST /timetables/{id}/runs`, cu `Idempotency-Key`) rulează întâi diagnosticul de fezabilitate (*preflight*) pe datele curente; dacă are probleme blocante, răspunsul este `422 timetabling.preflight.blocking`, cu raportul. Altfel, răspunsul este `202 Accepted` cu reprezentarea rulării și `Location: /runs/{id}`. O a doua rulare activă pe același orar primește `409 timetabling.run.already_active`.

**Mutarea din editor** (`PATCH /versions/{id}/placements/{seriesId}`, cu `If-Match`) este reevaluată în tranzacție, chiar dacă harta de fezabilitate o arăta verde: dacă ar crea un conflict hard nou, răspunsul este `409 timetabling.placement.hard_conflict`, nimic nu se salvează, iar corpul conține conflictele noi. Rezultatele evaluărilor *what-if* poartă o amprentă a stării (`stateFingerprint`), care permite detectarea unei hărți sau a unei propuneri învechite fără recalcul.

**Publicarea** are două cereri. `POST /versions/{id}/publish-report` nu scrie nimic și întoarce raportul de prepublicare împreună cu amprenta lui (`reportHash`); este `POST` pentru că este un calcul costisitor, care nu trebuie pus în cache de intermediari. `POST /versions/{id}/publish` retrimite amprenta ca `expectedReportHash`, împreună cu `If-Match` (eticheta versiunii) și `Idempotency-Key`, și rulează sub lacătul pe semestru. Răspunsurile posibile sunt:

| Răspuns | Când |
|---------|------|
| `200` | publicare reușită, cu numărul de ocurențe și angajamente și diferențele |
| `409 publishing.publish.concurrent_change` | raportul recalculat diferă de cel văzut de utilizator; corpul conține raportul nou |
| `409 publishing.publish.internal_conflicts` | au apărut conflicte interne facultății |
| `409 publishing.publish.coupling_pending` | un cuplaj la care facultatea este parte este încă nedecis; corpul conține cuplajele |
| `409 publishing.publish.conflicts_found` | conflicte cu alte facultăți; discuțiile au fost deschise, iar corpul conține identificatorii lor |
| `409 publishing.publish.already_published` | versiunea a fost publicată între timp de o cerere concurentă |
| `409 publishing.version.needs_reconciliation` | versiunea are reconciliere nefinalizată |
| `412 concurrency.precondition_failed` | eticheta versiunii este depășită |

**Calendarul** are câteva reguli care nu se văd din formele cererilor.

- `GET /academic-years` ascunde anii ale căror semestre sunt toate în pregătire (`setup`), sau care nu au încă semestre, pentru cei care nu sunt administratori sau secretariatul general.
- `POST /academic-years` creează anul și semestrele lui într-o singură tranzacție (`{ label, startDate, endDate, copyFrom?, semesters[] }`, cu vacanțele fiecărui semestru): sistemul propune săptămânile didactice din luni în luni, omite o săptămână doar când toate zilele de luni până vineri sunt în vacanță și transformă zilele de vacanță din săptămânile parțiale în zile fără cursuri. `Location` arată spre `/semesters?academicYear={id}`. Datele sunt cuprinse între anii 1900 și 2200, iar un membru necunoscut în corp dă `400`.
- Un semestru stă în interiorul anului său (altfel `422 validation.failed`), iar două semestre ale aceluiași an nu au nicio zi comună: crearea anului cu semestre care se suprapun, crearea unui semestru peste altul și mutarea datelor unui semestru peste altul dau `409 calendar.semester.overlaps`, fără nicio scriere. Același număr de semestru de două ori rămâne `409 calendar.semester.already_exists`. Ambele reguli sunt păzite și în baza de date, pentru scrierile concurente.
- Un semestru are cel mult 63 de săptămâni (`422 calendar.semester.too_many_weeks`); perioadele implicite `FULL`, `M1` și `M2` (aceasta din urmă de la 8 săptămâni) se generează la creare, iar `FULL` nu se editează și nu apare în corpul `PUT …/delivery-periods`.
- Un semestru nou are starea `setup` și nu e vizibil celor fără rol. `PATCH` poate doar să-l deschidă pentru planificare (`planning`); trecerea în `teaching` se face singură, la data de început, după ora instituției. Repetarea stării curente nu face nimic.
- Structura (săptămânile didactice și perioadele de predare) se blochează când o facultate a publicat (`409 calendar.semester.has_published_timetables`); zilele libere, datele semestrului și fazele rămân editabile. O perioadă folosită de o ofertă nu se șterge și nu pierde săptămâni (`409 calendar.delivery_period.in_use`); mărirea ei e permisă. Regula e păzită și în baza de date, ca o ofertă adăugată concurent să nu scape verificării. Un `PUT …/weeks` care ar lăsa o zi liberă în afara oricărei săptămâni didactice e refuzat cu `422 calendar.week_outside_semester`, iar corpul numește zilele libere afectate.
- Fazele (0–5) se salvează în ordine; ferestrele se pot suprapune, dar nu merg înapoi. Nu blochează nicio acțiune.
- Grilele orare (`/time-grids`) se validează cu aceeași regulă ca motorul: pas multiplu de 5 minute, ferestre pe zile ISO 1–7, ore de start care se încadrează în fereastră. Nu se șterg; o grilă modificată rămâne în uz, iar plasările existente se revalidează în fazele care le creează.
- O scriere care eșuează la validare întoarce `422 validation.failed` cu `errors` (de exemplu `phases[3]`, `startTimes[1]`). Până când rolurile sunt legate de autentificare, scrierile Calendarului răspund `403`.

**Structura academică și ofertele** au câteva reguli care nu se văd din formele cererilor.

- O creare (`POST /faculties`, `/departments`, `/programs`, `/groups`, `/courses`, `/offerings`) răspunde `201` cu `Location` spre resursa creată (`/faculties/{id}` etc.), adresa pe care se face `PATCH`; facultățile, departamentele, programele și grupele se citesc prin liste.
- `PATCH /faculties/{id}` golește clădirea principală cu `clearHomeBuilding: true`, iar `PATCH /departments/{id}` facultatea gazdă cu `clearHomeFaculty: true`; o valoare nouă și golirea în aceeași cerere dau `422`.
- O grupă care primește un copil își păstrează mărimea ca suprascriere doar dacă ea diferă de suma copiilor; atunci răspunsul la `POST /groups` are în `warnings` avertismentul `academic.group.size_override_kept`. Dacă mărimea e egală cu suma, se golește și urmează copiii.
- Starea ofertei urmează tranzițiile din modelul UML: `draft` → `ready` sau `cancelled`, `ready` → `cancelled`; o ofertă anulată rămâne anulată (`409 academic.offering.invalid_transition`).
- O perioadă de predare nouă e refuzată cât o plasare a ofertei are săptămâni în afara ei, iar o regenerare a seriilor e refuzată cât o plasare n-ar mai încăpea în săptămânile sau în durata seriei ei (`409 academic.series.regeneration_conflict`, verificat și de baza de date).
- O formație conține doar grupe din audiența acceptată a ofertei sau noduri de sub ele (`422 academic.section.group_not_in_audience`); o grupă nu iese din audiență cât e într-o formație (`409 academic.audience.group_in_section`).
- `audienceLevel` al unei componente spune la ce nivel a împărțit generarea formațiile; schimbarea lui nu reface formațiile, care se schimbă doar prin `PUT /offerings/{id}/sections`.
- Răspunsul audienței arată avertismentul de capacitate imediat după adăugarea unei grupe: o grupă care nu e încă în nicio formație a unei componente cu o singură formație se adună la ea, iar dacă suma depășește cea mai mare sală eligibilă, avertismentul apare pe grupă și pe grupele formației.
- Înlocuirile de colecții (formațiile, audiența, o componentă cu seriile ei) se serializează pe ofertă: două cereri cu aceeași etichetă nu scriu amândouă, a doua primește `412`.

**Votul și aplicarea** unei propuneri sunt două tranzacții succesive: votul se înregistrează mereu, iar dacă a completat acordul tuturor participanților obligatorii, aplicarea urmează sub lacătul pe semestru, cu reverificare. O reverificare eșuată nu pierde votul; propunerea devine `invalid` (`409 conflicts.apply.revalidation_failed`), iar discuția revine în votare.

**Disponibilitatea profesorului** (`PUT /teachers/{id}/availability`) reușește chiar dacă noile intervale acoperă ore deja publicate; răspunsul le listează în `affectedPublishedOccurrences[]`, iar reprogramarea lor urmează fluxul de conflict. Declararea unei indisponibilități punctuale are o previzualizare fără efect (`…/unavailabilities/preview`).

## 4. Joburile și cozile

### 4.1 Cozile

Joburile durabile rulează pe Hangfire 1.8 cu stocare PostgreSQL, în schema `hangfire` a aceleiași baze. Un job primește **doar identificatori** ca parametri și citește tot ce îi trebuie din baza de date, în starea de la momentul execuției: un job reluat după o oră nu lucrează pe date învechite serializate în coadă, iar parametrii joburilor nu conțin date personale.

| Coadă | Procesată de | Fire | Conținut | Reîncercări |
|-------|--------------|------|----------|-------------|
| `generation` | workerul de generare | 1–2 pe instanță, configurat explicit | rulările complete ale motorului | niciuna |
| `solver` | workerul de generare | 4 pe instanță | sugestii asincrone, reparări în masă, propuneri pentru indisponibilități mari | niciuna; rezultatul este recalculabil |
| `default` | API | după nucleele API-ului | importuri, exporturi, materializări mari, sincronizarea drafturilor, joburi periodice | după job |
| `notifications` | API | 4 | trimiterea emailurilor și a notificărilor push din outbox, rezumatele | prin starea din outbox (§7.3) |

Numărul de fire se configurează explicit, pentru că valoarea implicită a Hangfire este gândită pentru joburi limitate de intrare-ieșire, nu pentru calcul. Workerul nu procesează cozile API-ului și invers, ca o rulare de cinci minute să nu blocheze un export sau trimiterea unui email. Stocarea fiecărui proces este configurată cu invizibilitate glisantă (`UseSlidingInvisibilityTimeout`, 5 minute): serverul care execută un job îi reîmprospătează preluarea, deci un job lung nu este preluat a doua oară cât timp rulează, iar jobul unui proces căzut redevine vizibil după cel mult 5 minute.

### 4.2 Catalogul joburilor

| Job | Coadă | Declanșare | Efect |
|-----|-------|------------|-------|
| `GenerationRunJob` | `generation` | rândul de outbox scris la pornirea unei rulări sau la repunerea ei în coadă | versiune de lucru nouă și plasări; evenimentele de final |
| `SuggestJob` | `solver` | propuneri *what-if* cerute asincron | rezultatul în Redis, 15 minute |
| `UnavailabilityRepairJob` | `solver` | declararea unei indisponibilități cu multe ocurențe afectate | propunerile discuțiilor de reprogramare |
| `HolidayMakeupJob` | `default` | o zi liberă adăugată după publicare | ocurențe marcate `holiday` și discuții de recuperare |
| `RebaseDraftsJob` | `default` | o publicare care schimbă orarul unei facultăți | versiunile de lucru sincronizate, lista de reconciliere |
| `ImportValidateJob`, `ImportCommitJob` | `default` | încărcarea, respectiv confirmarea unui import | raportul de validare; datele importate, într-o tranzacție |
| `ExportJob` | `default` | `POST /exports` | fișierul exportat |
| `EmailDispatchJob` | `notifications` | commitul tranzacției care a scris în outbox | emailul trimis |
| `OutboxSweepJob` | `notifications` | la fiecare minut | emailurile pierdute sau de reîncercat, repuse în coadă |
| `DigestJob` | `notifications` | zilnic, la 07:00 ora instituției | un email-rezumat pe utilizator |
| `StaleRunDetectorJob` | `default` | la fiecare minut | rulările fără heartbeat trec în `interrupted` și sunt repuse în coadă (cel mult de 3 ori); rândurile de outbox neprocesate sunt puse în coadă |
| `ThreadEscalationJob` | `default` | la 15 minute | discuțiile cu termenul depășit trec în `escalated`, cu notificarea SG |
| `SemesterTeachingStartJob` | `default` | programat pentru data de început a semestrului | semestrul intră în perioada didactică |
| `HeldExpiryJob` | `default` | la 15 minute | rezervările și angajamentele provizorii expirate |
| `IdempotencyCleanupJob` | `default` | orar | cheile de idempotență expirate |
| `RetentionJob` | `default` | zilnic, la 02:00 | anonimizările și ștergerile din politica de retenție |
| `RegistryIntegrityJob` | `default` | zilnic, la 03:00 | raportul de abateri dintre angajamente și ocurențe |

Fiecare job este **idempotent**: o a doua execuție nu are efect suplimentar, fie printr-o tranziție de stare condiționată, fie pentru că rezultatul este o funcție de starea curentă. Joburile recurente se înregistrează cu fusul orar al instituției, deci ora rezumatului nu se mută la schimbarea orei de vară.

### 4.3 Contractul unei rulări

```mermaid
sequenceDiagram
    autonumber
    actor SF as Secretariat facultate
    participant API as API
    participant PG as PostgreSQL
    participant HF as Hangfire, coada generation
    participant W as Worker
    participant R as Redis
    SF->>API: POST /timetables/{id}/runs cu Idempotency-Key
    API->>PG: preflight pe datele curente
    alt probleme blocante
        API-->>SF: 422 timetabling.preflight.blocking
    else preflight fără blocante
        API->>PG: BEGIN REPEATABLE READ, citește datele și ocuparea externă
        API->>PG: INSERT rulare queued, snapshot comprimat cu amprentă, rând de outbox
        alt orarul are deja o rulare activă
            API->>PG: ROLLBACK
            API-->>SF: 409 timetabling.run.already_active
        else rularea creată
            API->>PG: COMMIT
            API->>HF: după commit, Enqueue GenerationRunJob(runId)
            API-->>SF: 202 cu Location /runs/{id}
        end
    end
    W->>HF: preluare exclusivă din coadă
    HF-->>W: GenerationRunJob(runId)
    W->>PG: UPDATE status running, attempt + 1, doar dacă era queued și attempt sub 4
    alt niciun rând modificat
        W-->>HF: oprire fără efect, job duplicat
    else rularea preluată
        W->>PG: citește snapshotul și verifică amprenta
        par evoluție
            loop generații
                W->>R: citește semnalul de anulare
                W-)R: PUBLISH progres, cel mult 4 pe secundă
            end
        and heartbeat
            loop la fiecare 5 s
                W->>PG: heartbeat_at, progres, citește cererea de anulare
            end
        end
        alt rezultat obținut
            W->>PG: versiune draft, plasări în lot, rularea succeeded
            W-)R: PUBLISH run:{id}:done
        else anulare observată
            W->>PG: versiune draft din cel mai bun individ, rularea cancelled
            W-)R: PUBLISH run:{id}:done
        else excepție
            W->>PG: rularea failed, cu codul și mesajul erorii
            W-)R: PUBLISH run:{id}:failed
        end
    end
```

Regulile contractului:

1. **Intrarea este snapshot-ul**, nu baza de date vie. Workerul verifică amprenta conținutului înainte de a porni; o nepotrivire trece rularea în `failed`, cu codul `run.snapshot_corrupt`.
2. **Cel mult o rulare activă pe orar**, garanție dată de un index unic parțial în baza de date.
3. **Preluarea este condiționată.** Un job preluat a doua oară, pus de două ori în coadă sau relivrat pentru o rulare deja tratată nu modifică niciun rând și se oprește fără efect.
4. **Progresul circulă prin Redis**, la cel mult 4 evenimente pe secundă; ultima stare se salvează în baza de date odată cu heartbeatul, la 5 secunde, ca o pagină reîncărcată să o aibă.
5. **Ieșirea este scrisă într-o singură tranzacție**: versiunea nouă, plasările ei (inserate în lot) și starea finală a rulării. Workerul nu modifică nimic altceva.
6. **Eșecul nu se reîncearcă automat**: o rulare eșuată se investighează pe snapshot, cu același seed (N-08).

### 4.4 Anularea, întreruperea și reluarea

```mermaid
stateDiagram-v2
    [*] --> queued: POST runs, preflight fără blocante / snapshot și outbox salvate
    queued --> running: preluare condiționată / attempt + 1
    queued --> cancelled: anulare sau arhivarea semestrului / fără versiune
    running --> succeeded: oprire normală sau buget expirat / versiune draft scrisă
    running --> cancelled: anulare observată / cel mai bun individ salvat ca versiune draft
    running --> failed: excepție / fără reîncercare automată
    running --> interrupted: oprire grațioasă sau 5 min fără heartbeat
    interrupted --> queued: reconciliere, cel mult 3 reluări / același snapshot și seed
    interrupted --> failed: a patra întrerupere / too_many_interruptions
    interrupted --> cancelled: anulare sau arhivarea semestrului / fără versiune
    succeeded --> [*]
    failed --> [*]
    cancelled --> [*]
```

- **Anularea** (`DELETE /runs/{id}`, doar SF) se scrie în baza de date, sursa de adevăr, și se semnalează în Redis (`run:{id}:cancel`) pentru reacție rapidă. O rulare `queued` sau `interrupted` trece direct în `cancelled`, fără versiune. O rulare `running` este oprită de worker între generații — sau, dacă Redis este indisponibil, la următorul heartbeat —, iar cel mai bun individ găsit se salvează întotdeauna ca versiune de lucru; una nedorită se aruncă cu `POST /versions/{id}/discard`. La arhivarea semestrului, orice rulare activă devine `cancelled`, fără versiune.
- **Oprirea grațioasă** a workerului (la un *deploy*) termină generația curentă și trece rularea în `interrupted`. O cădere fără oprire grațioasă este detectată de `StaleRunDetectorJob` după 5 minute fără heartbeat.
- **Reluarea** pornește de la zero, cu același snapshot și același seed: motorul nu salvează puncte de control intermediare, pentru că o rulare durează minute, iar determinismul este mai valoros decât minutele recuperate. Repunerea în coadă o face întotdeauna jobul de reconciliere din API, nu workerul, deci nu există două surse care să pună aceeași rulare în coadă. După a patra întrerupere, rularea trece în `failed` cu codul `too_many_interruptions`, iar secretariatul și administratorul sunt anunțați.

### 4.5 Evenimentul de progres

Workerul publică pe canalul Redis `run:{id}:progress`, iar API-ul îl retransmite ca eveniment SignalR `RunProgress`:

```json
{ "runId": "…", "generation": 412, "elapsedMs": 61240,
  "best": { "hard": 0, "soft": 37, "scoreUi": 97.84 },
  "bestIsland": 3,
  "islands": [ { "index": 0, "hard": 0, "soft": 41 }, … ],
  "avgFitness": 91.2, "feasibleShare": 0.85,
  "hardByType": { "H2": 0, "H3": 0 },
  "heat": [[0,0,1,2,0], …] }
```

Scorul este lexicografic: `best.hard` (numărul de conflicte hard ale celui mai bun individ), apoi `best.soft`; `scoreUi`, indicatorul de 0–100 %, este nul cât timp cel mai bun individ este infezabil. Nu există un scor scalar unic: `avgFitness` este media lui `scoreUi` peste indivizii **fezabili** ai tuturor insulelor (nul dacă nu există), însoțită de `feasibleShare`, fracția indivizilor fezabili. `hardByType` defalcă conflictele hard pe tip de constrângere ([Algoritmul](06-algoritmul.md)), iar `heat` este harta de căldură a conflictelor pe zile și intervale. Ecranul de rulare desenează conflictele hard și scorul în două panouri separate ([Interfața](09-interfata.md)).

Insulele motorului scriu instantanee într-un canal mărginit în memorie, cu eliminarea celui mai vechi element, iar un singur consumator publică în Redis: un consumator lent pierde eșantioane vechi în loc să încetinească evoluția.

## 5. Timp real (SignalR)

### 5.1 Hubul și transportul

Există un singur hub autentificat, `/hubs/genesis`, tipizat, cu protocolul JSON. Transportul este **exclusiv WebSocket** (clientul se conectează fără negociere), ceea ce permite mai multe instanțe API fără sesiuni lipicioase (*sticky sessions*) la distribuitorul de încărcare.

- **Autentificarea**: același JWT ca la REST, transmis ca `access_token` în adresa de conectare, acceptat doar pe calea hubului; valoarea nu ajunge în jurnalele API-ului sau ale proxy-ului și nici în urmele de telemetrie.
- **Revocarea accesului**: la schimbarea rolurilor, la suspendarea sau dezactivarea contului, conexiunile utilizatorului se închid pe toate instanțele API (mesaj Redis); clientul se reconectează cu același token, iar reconectarea e refuzată (`403 identity.not_provisioned`) doar dacă contul nu mai e activ. Fără Redis, revocarea ajunge doar la instanța care a făcut schimbarea. A șasea conexiune a unui utilizator pe aceeași instanță este închisă.
- **Expirarea tokenului** închide conexiunea; clientul își reîmprospătează sesiunea și se reconectează (§5.6).
- **Keep-alive**: serverul trimite un ping la 15 s; clientul consideră conexiunea pierdută după 30 s fără mesaje.
- **Dimensiunea mesajelor**: cel mult 32 KB pe mesaj primit de server; cel mult 5 conexiuni pe utilizator și pe instanță API (cu N instanțe, cel mult 5 × N; numărătoarea comună în Redis vine odată cu a doua instanță). Evenimentele trimise sunt „subțiri” și rareori depășesc 1 KB, cu excepția progresului rulării (harta de căldură, aproximativ 4 KB).

### 5.2 Metodele hubului

| Metodă | Parametri | Descriere |
|--------|-----------|-----------|
| `Subscribe` | `{ kind: "run" / "version" / "faculty" / "thread", id }` | intră într-un grup, după autorizare; întoarce `{ ok, reason? }` |
| `Unsubscribe` | `{ kind, id }` | iese din grup |
| `UpdatePresence` | `{ versionId, seriesId?, mode: "viewing" / "dragging" }` | prezența în editor, difuzată colegilor |
| `ClearPresence` | `{ versionId }` | ieșirea din editor |

Grupul personal `user:{id}` nu se cere: serverul adaugă automat conexiunea în el la conectare.

### 5.3 Grupurile și autorizarea lor

```mermaid
flowchart LR
    subgraph SRC["Surse de evenimente"]
        WRK["Worker<br/>progres"]
        MOD["Module API<br/>evenimente de domeniu după commit"]
    end
    RED[("Redis<br/>progres, final, backplane")]
    subgraph HUB["Hub /hubs/genesis"]
        GR["run:id"]
        GV["version:id"]
        GF["faculty:id"]
        GT["thread:id"]
        GU["user:id"]
    end
    SF["SF al facultății"]
    SG["SG"]
    PR["Profesor sau participant"]
    DE["Decanat"]
    ANY["Orice utilizator"]
    WRK -->|"PUBLISH"| RED
    RED -->|"releu unic per rulare"| GR
    MOD --> GV
    MOD --> GF
    MOD --> GT
    MOD --> GU
    SF -->|"Subscribe"| GR
    SF -->|"Subscribe"| GV
    SF -->|"Subscribe"| GF
    SG -->|"Subscribe"| GF
    SG -->|"Subscribe"| GT
    PR -->|"Subscribe"| GT
    DE -->|"Subscribe"| GF
    DE -->|"Subscribe, citire"| GT
    ANY -->|"automat la conectare"| GU
```

| Grup | Cine poate intra | Verificare |
|------|------------------|------------|
| `run:{id}` | SF al facultății rulării, SG, DE al facultății | rularea aparține unui orar al unei facultăți din domeniul rolului |
| `version:{id}` | SF al facultății (editare și prezență), SG (citire); DE doar pentru versiunile publicate sau înlocuite | ca la `GET /versions/{id}` |
| `faculty:{id}` | SF și DE ai facultății, SG | domeniul rolului conține facultatea |
| `thread:{id}` | participanții, SG, decanatul unei facultăți implicate (citire și mesaje, fără vot) | ca la `GET /conflicts/{id}` |
| `user:{id}` | doar utilizatorul însuși | automat |

Autorizarea se face la intrarea în grup, cu aceleași servicii de politică ca API-ul REST. La schimbarea rolurilor unui utilizator, la suspendarea sau dezactivarea contului ori la ieșirea dintr-o discuție, serverul îi închide conexiunile, iar clientul se reconectează și își recere abonamentele, care sunt reautorizate. Închiderea se face pe server, nu printr-un mesaj către client (care ar putea fi ignorat de un client compromis): fiecare instanță API ține registrul conexiunilor ei, iar evenimentul intern `UserAccessChanged`, publicat prin Redis, face fiecare instanță să-și închidă conexiunile locale ale utilizatorului.

### 5.4 Evenimentele server → client

Toate evenimentele au același plic:

```json
{ "eventId": "0193a6c2-…", "type": "PlacementChanged", "occurredAt": "2026-11-12T09:41:07.120Z",
  "correlationId": "4bf92f3577b34da6a3ce929d0e0e4736", "data": { … } }
```

| Eveniment | Grup | Conținut (`data`) | Reacția clientului |
|-----------|------|-------------------|--------------------|
| `RunProgress` | `run:{id}` | progresul complet (§4.5) | actualizează graficul; nu recitește REST |
| `RunCompleted` | `run:{id}`, `user:{inițiator}` | `runId`, starea (`succeeded` sau `cancelled`), versiunea rezultată | invalidează rulările și versiunile |
| `RunFailed` | `run:{id}`, `user:{inițiator}` | `runId`, codul și mesajul erorii | idem |
| `RunQueuePosition` | `run:{id}` | poziția în coadă | afișează poziția |
| `PlacementChanged` | `version:{id}` | cine a mutat, poziția veche și cea nouă (zi, oră, sală, mască), noul `ETag` | actualizează cardul; invalidează conflictele versiunii |
| `PlacementsBulkChanged` | `version:{id}` | numărul de plasări și motivul (blocare, sincronizare, propunere aplicată) | recitește plasările |
| `PresenceChanged` | `version:{id}` | utilizatorii prezenți și cardurile „ținute” | marchează cardurile |
| `VersionStatusChanged` | `version:{id}`, `faculty:{id}` | versiunea, starea nouă, cine a schimbat-o | invalidează versiunile |
| `TimetablePublished` | `faculty:{id}` al fiecărei facultăți afectate | orarul, versiunea, săptămâna de la care se aplică, dacă e o republicare parțială | invalidează ocupările și orarele |
| `CouplingRequested` | `faculty:{primitoare}` | oferta, grupele, facultatea inițiatoare | invalidează cuplajele |
| `ConflictOpened` | `faculty:{id}` al fiecărei facultăți implicate | discuția, tipul, originea, termenul | invalidează lista de conflicte |
| `ThreadUpdated`, `MessagePosted`, `ProposalAdded`, `VoteCast` | `thread:{id}` | identificatorul obiectului schimbat | recitește partea afectată a discuției |
| `ThreadStatusChanged` | `thread:{id}`, `faculty:{id}` | starea veche și cea nouă, propunerea acceptată | invalidează discuția și lista |
| `NotificationCreated` | `user:{id}` | notificarea, tipul, titlul, legătura, prioritatea | crește contorul, afișează un mesaj scurt |

Exemplu: o secretară mută, în versiunea de lucru, un seminar de marți la joi.

```json
{ "eventId": "0193a6c2-5b1e-7c44-9a1d-3f6e2b0c9d11", "type": "PlacementChanged",
  "occurredAt": "2026-11-12T09:41:07.120Z", "correlationId": "4bf92f3577b34da6a3ce929d0e0e4736",
  "data": { "versionId": "0193a5f0-…", "seriesId": "0193a1b2-…",
            "by": { "userId": "0193…", "displayName": "Andrei S." },
            "from": { "dayOfWeek": 2, "startTime": "11:30", "roomId": "0193…", "weekMask": 16383 },
            "to":   { "dayOfWeek": 4, "startTime": "10:00", "roomId": "0193…", "weekMask": 16383 },
            "etag": "\"8121977\"" } }
```

Principiul evenimentelor subțiri — identificatorul și ce s-a schimbat; clientul invalidează cache-ul TanStack Query și recitește prin REST — păstrează o singură cale de autorizare pentru citiri și împiedică SignalR să devină un al doilea API. Are o singură excepție deliberată, `RunProgress`, care poartă datele complete: progresul nu există în baza de date, deci clientul nu ar avea ce reciti.

### 5.5 Frecvențe și coalescență

- `RunProgress` este limitat la sursă, în worker, la cel mult 4 evenimente pe secundă.
- `PlacementChanged` se emite după commitul fiecărei mutări; dacă într-o fereastră de 100 ms apar mai multe pe aceeași versiune (de exemplu, la aplicarea unei propuneri cu un lanț de mutări), se trimite un singur `PlacementsBulkChanged`.
- `PresenceChanged` se emite cel mult de două ori pe secundă pe utilizator activ; prezența se ține în Redis cu o durată de viață de 30 s, reîmprospătată de client, deci un utilizator care închide brusc fereastra dispare singur.
- Celelalte evenimente sunt rare (zeci pe oră pe facultate) și nu au limite.

### 5.6 Reconectarea

```mermaid
sequenceDiagram
    autonumber
    participant C as Client web
    participant H as Hub /hubs/genesis
    participant Q as TanStack Query
    participant API as API REST
    C->>H: conectare WebSocket cu access_token
    H-->>C: conectat, adăugat în grupul personal
    C->>H: Subscribe(version, v42)
    H-->>C: ok
    H-)C: PlacementChanged(v42, s17)
    C->>Q: invalidează conflictele versiunii v42
    Q->>API: GET /versions/v42/conflicts
    Note over C,H: rețeaua cade
    C->>C: reconectare automată la 0 s, 2 s, 10 s, 30 s
    opt token expirat
        C->>C: reîmprospătează sesiunea
    end
    C->>H: reconectare
    H-->>C: conexiune nouă, grupurile vechi s-au pierdut
    C->>H: Subscribe pentru fiecare abonament activ
    C->>Q: invalidează toate interogările active
    Q->>API: recitire
```

Evenimentele pierdute în timpul întreruperii **nu se reiau**: pentru că sunt subțiri și starea se recitește prin REST, invalidarea tuturor interogărilor active după reconectare aduce clientul în starea corectă. După încercările automate, clientul continuă la 60 s și afișează un indicator „deconectat”; editorul rămâne utilizabil (mutările merg prin REST), doar fără actualizările colegilor.

### 5.7 Backplane-ul și releul progresului

Magistrala de mesaje dintre instanțele API (*backplane*), peste pub/sub-ul Redis, este activă de la început, chiar și pe o singură instanță, ca trecerea la mai multe instanțe să nu schimbe comportamentul. Releul progresului ridică o problemă specifică: dacă fiecare instanță s-ar abona la canalul de progres al unei rulări și l-ar retrimite în grup, prin backplane fiecare client ar primi evenimentul de N ori. De aceea releul este **unic pe rulare**: instanța care obține cheia `run:{id}:relay` în Redis (cu durată de viață de 30 s, reîmprospătată cât timp rularea este activă) este singura care retrimite progresul; dacă ea cade, cheia expiră și o altă instanță o preia în cel mult 30 s.

Dacă Redis este indisponibil, progresul live și evenimentele în timp real se opresc, dar nimic durabil nu se pierde: rularea continuă, starea ei se citește prin `GET /runs/{id}` (din heartbeatul din baza de date), iar notificările rămân în tabelul lor.

## 6. Evenimentele de domeniu

Modulele API-ului comunică prin interfețe interne și prin **evenimente de domeniu în proces**, nu prin HTTP și nu printr-un broker de mesaje. Un agregat înregistrează evenimentele în timpul unei comenzi; la salvare, un dispecer le livrează în două faze, separate de granița tranzacției.

```mermaid
flowchart TD
    CMD["Comandă API<br/>de exemplu publicarea"] --> AGG["Agregatul modifică starea<br/>și înregistrează evenimentele"]
    subgraph TX["Tranzacția PostgreSQL"]
        AGG --> SAVE["Salvare"]
        SAVE --> H1["Faza 1 · gestionari în tranzacție<br/>notificări, outbox de email, audit,<br/>stări derivate în alte module"]
    end
    H1 --> COMMIT{"Commit reușit?"}
    COMMIT -- nu --> RB["Rollback: nimic din faza 1 nu rămâne,<br/>evenimentele se aruncă"]
    COMMIT -- da --> H2["Faza 2 · gestionari după commit"]
    H2 --> SR["SignalR<br/>evenimente subțiri"]
    H2 --> JOB["Hangfire<br/>trimiterea emailurilor, sincronizarea drafturilor,<br/>reparări, rulări din outbox"]
    H2 --> CACHE["Redis<br/>invalidarea cache-ului"]
    JOB -. "pierdut la o cădere?" .-> SWEEP["Joburi de recuperare<br/>care lucrează pe stare"]
```

- **Faza 1 (în tranzacție)** aplică ideea de *outbox* tranzacțional [Kleppmann, 2017] și conține tot ce trebuie să fie atomic cu modificarea: notificările în aplicație, rândurile din outbox-ul de email, evenimentele de audit și efectele în alte module (de exemplu, invalidarea propunerilor care ating o serie mutată). Dacă tranzacția eșuează, nimic din toate acestea nu rămâne: nu se poate trimite un email despre o publicare care nu a avut loc.
- **Faza 2 (după commit)** conține efectele care nu pot participa la tranzacție: mesajele SignalR, punerea joburilor în coadă, invalidarea cache-ului. Ele sunt *best effort*, dar fiecare are o plasă de siguranță: evenimentele SignalR sunt subțiri și clientul recitește la reconectare; joburile pierdute la o cădere între commit și punerea în coadă sunt recuperate de joburile recurente care lucrează pe stare (emailurile `pending` scadente, rulările blocate, rândurile neprocesate din outbox-ul de joburi, termenele discuțiilor); cache-ul are durată de viață scurtă.

Nu există un outbox generic de evenimente: toate efectele fazei 2 sunt fie tolerante la pierdere, fie recuperabile din starea durabilă scrisă în faza 1, iar un outbox generic ar adăuga un consumator, o ordonare și o retenție de întreținut fără să crească garanțiile. Singurul outbox de joburi este cel al rulărilor, pentru că o rulare fără job ar rămâne blocată.

## 7. Notificări și email

### 7.1 Matricea notificărilor

Fiecare eveniment de domeniu care interesează utilizatorii produce o notificare în aplicație și, după caz, un email și o notificare push. „Imediat” și „rezumat” (*digest*) sunt valorile implicite; preferințele fiecărui utilizator pot trece orice email imediat pe rezumat, cu excepția celor marcate **obligatorii** de instituție. Coloana „Email” dă și canalul push: implicit, un utilizator abonat primește push pentru evenimentele marcate „imediat” (paragraful **Push** de mai jos).

| Eveniment de domeniu | Destinatari | Email |
|----------------------|-------------|-------|
| `ConflictThreadOpened` (discuție deschisă) | participanții obligatorii; decanatul facultăților implicate (informare) | imediat, cu propunerile A/B/C și butoane de vot |
| `ProposalAdded` (propunere nouă) | participanții obligatorii; urmăritorii | imediat |
| `VoteCast`, `MessagePosted` (vot, mesaj) | participanții; urmăritorii | rezumat |
| `ThreadEscalated` (escaladare) | SG și participanții; decanatul facultăților implicate; urmăritorii | imediat, obligatoriu pentru SG |
| `ThreadResolved` (rezolvare) | participanții; decanatul facultăților implicate; urmăritorii (studenții află rezultatul din notificările de modificare a orarului) | imediat |
| `CouplingRequested`, `CouplingDecided` | secretariatul primitor, respectiv cel inițiator | imediat |
| `AnchorConfirmationRequested` (plasarea unui curs cuplat, de confirmat) | secretariatele facultăților primitoare | imediat, cu buton de confirmare |
| `OverrideRequested` (cerere de forță majoră) | aprobatorii, în paralel: SG și, dacă instituția cere, decanatul fiecărei facultăți ale cărei grupe suportă excepția | imediat, obligatoriu pentru aprobatori |
| `OverrideDecided` (decizie) | solicitantul, participanții discuției, aprobatorii, decanatele implicate | imediat, cu motivul sistemului când decizia nu aparține unui aprobator |
| `TimetablePublished` (orar publicat sau republicat) | profesorii și studenții afectați; decanatul facultății | imediat, cu „ce s-a schimbat pentru tine” |
| `OccurrenceRescheduled`, `OccurrenceSubstituted`, `OccurrenceCancelled` (oră mutată, profesor înlocuitor, oră anulată) | profesorul (și înlocuitorul), studenții grupelor, cu banner pe ecranul „Azi” | imediat, obligatoriu |
| `TeacherAvailabilityChanged` | profesorul și celelalte facultăți de afiliere | rezumat |
| `TeacherUnavailabilityDeclared` | secretariatele facultăților afectate; decanatele (informare) | imediat, prin discuțiile deschise |
| `SemesterOpenedForPlanning`, `PhaseDeadlineApproaching` | toate secretariatele de facultate; cele cu acțiuni restante | imediat |
| `BookingRequested`, `BookingDecided`, `BookingNeedsResolution` | SG; secretariatul solicitant; secretariatele ocurențelor afectate | imediat |
| `RunCompleted`, `RunFailed` | cine a pornit rularea | doar dacă nu este conectat |
| `UserInvited` | utilizatorul invitat | imediat, obligatoriu |

Destinatarii se calculează în faza 1, pe starea din tranzacție: pentru o publicare, de exemplu, din diferența la nivel de ocurență se obțin profesorii și grupele-frunză afectate, iar din grupe studenții cu cont; fiecare primește **un singur** email cu modificările lui, nu câte unul pe ocurență.

**Push.** Notificările push sunt al treilea canal, lângă aplicație și email, pentru utilizatorii care s-au abonat de pe un dispozitiv (ADR-0015). Implicit, push primește evenimentele marcate „imediat” în coloana Email; utilizatorul alege din preferințe, pe fiecare tip de eveniment, dacă îl vrea și pe push. Notificarea conține doar titlul evenimentului și legătura spre ecranul lui (de exemplu „Ora de luni 10:00 s-a mutat · Deschide orarul”), fără datele personale ale altor persoane; detaliile se văd în aplicație, după autentificare. O notificare „imediată” pleacă în cel mult un minut de la eveniment (N-11).

**Decanatul.** Notificările automate ale decanatului sunt informări și fiecare se poate dezactiva din preferințe. Decanatul nu este participant în discuții: le citește și scrie mesaje, iar dacă alege să urmărească o discuție (`PUT /conflicts/{id}/watch`; renunță cu `DELETE`), primește și notificările ei de activitate, până la renunțare.

### 7.2 Șabloanele

Șabloanele se scriu în React Email (JSX), se **exportă la build** ca HTML cu marcaje Liquid și se randează în .NET cu biblioteca Fluid (ADR-0012 în [Arhitectura](04-arhitectura.md#adr-0012--email-șabloane-react-email-exportate-randate-în-net)). Fiecare șablon are o variantă în română și una în engleză, aleasă după limba destinatarului, și un fișier de date de exemplu, folosit de testul din integrarea continuă care verifică randarea și definirea tuturor variabilelor.

| Șablon | Subiect (română) | Acțiuni |
|--------|------------------|---------|
| `invitation` | Invitație în GENESIS | legătura de autentificare |
| `conflict-opened` | Conflict de orar: {titlu} | „Aprob A / B / C”, „Discută în aplicație” |
| `vote-requested` | Propunere nouă în conflictul {titlu} | „Aprob”, „Discută” |
| `thread-digest` | Rezumatul conflictelor tale | legături |
| `thread-resolved`, `thread-escalated` | Conflict rezolvat / escaladat la secretariatul general | legătură |
| `coupling-requested`, `coupling-decided` | Cerere de cuplaj / Răspuns la cuplaj | legătură |
| `anchor-confirmation` | {facultate} propune ora cursului cuplat {disciplină} | „Acceptă”; „Propun altă oră” și „Respinge” deschid aplicația |
| `override-requested`, `override-decided` | Cerere de forță majoră / Decizie | legătură |
| `timetable-published` | Orarul {facultate} a fost publicat | „Orarul meu” |
| `occurrence-rescheduled`, `occurrence-substituted`, `occurrence-cancelled` | {disciplină}: oră mutată / profesor înlocuitor / oră anulată | legătură |
| `run-finished` | Generarea orarului s-a încheiat | legătură spre versiune |
| `availability-changed`, `planning-opened`, `phase-reminder`, `booking-requested`, `booking-decided`, `email-test` | — | legătură |

Logica din șabloane rămâne la nivelul Liquid (condiții, bucle): textele calculate („Prof. X începe la 08:30 în loc de 10:00”) se produc în .NET, de evaluatorul care a calculat efectele, și ajung în șablon ca șiruri.

### 7.3 Livrarea

- **Outbox.** Emailul există întâi ca rând `pending` în outbox, scris în tranzacția evenimentului. `EmailDispatchJob` îl trece în `sending`, randează șablonul și îl trimite prin SDK-ul .NET al Resend, cu identificatorul din outbox drept cheie de idempotență; la succes, rândul devine `sent`, cu identificatorul mesajului la furnizor.
- **Reîncercări.** O eroare tranzitorie trece rândul în `retrying`, cu următoarea încercare după 2^n minute (plafonat la 6 ore); după 8 încercări, `failed` și alertă de operare. Jobul de trimitere nu are reîncercări proprii; ele sunt toate în outbox.
- **Webhook-uri.** `POST /webhooks/resend` verifică semnătura furnizorului și actualizează starea după identificatorul mesajului (respins, reclamat); o adresă respinsă definitiv apare în alerta de operare, iar destinatarul primește în continuare notificările în aplicație.
- **Rezumate.** Rândurile marcate pentru rezumat se adună zilnic într-un singur email pe utilizator, cu antetul `List-Unsubscribe` spre preferințele de notificare.
- **Push.** Notificarea push trece prin același outbox, scris în tranzacția evenimentului. Un job din coada `notifications` o trimite prin protocolul standard Web Push, criptată pentru fiecare dispozitiv abonat și semnată cu cheile VAPID ale instalării, păstrate ca secret ([Instalare și operare](12-instalare-si-operare.md)), cu aceleași reîncercări. Un abonament la care serviciul de push răspunde `404` sau `410` (abonament expirat sau revocat de browser) se șterge. Pe iOS, push funcționează doar pentru aplicația instalată pe ecranul principal.
- **Domeniul de trimitere** al universității are SPF, DKIM și DMARC configurate.

### 7.4 Tokenurile de acțiune din email

Butoanele din email („Aprob B”, „Acceptă” pe plasarea unui curs cuplat) permit acțiunea fără autentificare, deci tokenul este credențiala și se tratează ca atare, după cerințele de gestiune a tokenurilor din OWASP ASVS [OWASP Foundation, 2021].

| Proprietate | Realizare |
|-------------|-----------|
| Format | opac, `<id>.<random>.<kid>.<semnătură>`: identificatorul rândului, 256 de biți aleatori, identificatorul cheii și o semnătură HMAC-SHA-256; nu este un JWT și nu poartă revendicări |
| Semnare | un token cu semnătură sau cheie invalidă este respins cu `404 notifications.action_token.invalid` înainte de orice acces la bază |
| Scop | un singur scop pe token: `vote`, `confirm_anchor` sau `open_thread` |
| Legare | destinatarul, discuția, propunerea și starea discuției la emitere |
| Expirare | cel mai devreme dintre termenul discuției și 7 zile de la emitere |
| Unică folosință | consumat printr-o actualizare condiționată în tranzacția acțiunii; o a doua folosire primește `410 Gone` |
| Invalidare | orice schimbare de stare a discuției sau a propunerii invalidează tokenurile discuției |
| Fără efect la deschidere | legătura `/actiune#t=<token>` poartă tokenul în fragmentul adresei, care nu ajunge la server; pagina îl trimite în corpul cererii `POST /action-tokens/inspect` (previzualizare, fără efect) și, după clicul utilizatorului, `POST /action-tokens/confirm`; scanerele de legături din clienții de email nu pot vota |
| Stocare | doar amprenta SHA-256; tokenul în clar există numai în email |

```mermaid
sequenceDiagram
    autonumber
    actor P as Profesor
    participant WEB as Pagina de confirmare
    participant API as API Notifications
    participant CF as Conflicts
    participant PG as PostgreSQL
    P->>WEB: deschide legătura din email, cu tokenul în fragmentul adresei
    WEB->>API: POST /action-tokens/inspect cu tokenul în corp
    API->>API: verifică semnătura și cheia
    alt semnătură invalidă
        API-->>WEB: 404 notifications.action_token.invalid
    else token folosit, expirat sau invalidat
        API-->>WEB: 410 cu starea actuală a discuției
    else token valid
        API-->>WEB: 200 previzualizare (ce se aprobă, efectele)
        P->>WEB: Confirm
        WEB->>API: POST /action-tokens/confirm
        API->>PG: consumă tokenul condiționat
        API->>CF: înregistrează votul, canal email
        API->>PG: COMMIT
        opt toți participanții obligatorii au aprobat
            CF->>PG: lacătul pe semestru, reverificare, aplicare atomică
        end
        API-->>WEB: 200 votul înregistrat sau propunerea aplicată
    end
```

## 8. Fluxurile ICS

Fiecare utilizator își poate genera unul sau mai multe fluxuri de calendar personale (`/me/ics-feeds`), pentru orarul propriu sau pentru un profesor ori o sală pe care le poate vedea. Fluxul are adresa `/ics/{token}.ics`, cu un token de 128 de biți aleatori, stocat doar ca amprentă. Tokenul nu este semnat, ci aleator: un flux trebuie să fie revocabil oricând și să trăiască un semestru întreg, proprietăți pe care le dă căutarea în bază, nu o semnătură. Tokenul apare o singură dată, la creare; pierderea lui se rezolvă prin rotație. Nu există fluxuri publice fără proprietar: orarul se consultă doar cu cont.

Conținutul respectă standardul iCalendar [Desruisseaux, 2009] și cuprinde ocurențele reale, inclusiv mutările punctuale, de acum 14 zile până la sfârșitul semestrului (și semestrul următor, dacă este publicat):

- `UID` derivă din identitatea logică a ocurenței, (serie, săptămână), nu din identificatorul rândului: o reprogramare creează o ocurență nouă în baza de date, dar în calendarul abonatului evenimentul se **mută**, nu apare un al doilea;
- `SEQUENCE` este contorul de revizie al ocurenței, care crește la fiecare modificare;
- ocurențele anulate rămân în flux 30 de zile, cu `STATUS:CANCELLED`, ca clienții să le elimine;
- fiecare ocurență este un eveniment separat, **fără reguli de recurență**: măștile de săptămâni nu se pot exprima fidel prin reguli `RRULE`, iar ocurențele materializate conțin deja toate excepțiile;
- fluxul nu conține date despre studenți (doar grupe) și nici motivul indisponibilităților.

Răspunsul are `ETag`, `Last-Modified` și `Cache-Control: private, max-age=900`; cererile condiționate primesc `304`. Conținutul se generează la prima cerere după o modificare și se ține în cache, invalidat de publicări și reprogramări. Antetele fluxului cer o reîmprospătare pe oră, dar clienții de calendar își aleg singuri intervalul, de aceea emailul și notificările push rămân canalele pentru schimbările urgente.

## 9. Importul și exportul

### 9.1 Importul

Importurile au două etape, previzualizare și aplicare, separate de confirmarea utilizatorului. Un fișier corectat se încarcă ca job nou. Până când execuția trece pe worker, starea `uploaded` nu se scrie: jobul se scrie o singură dată, la sfârșitul previzualizării, deja în starea ei (`validated`, `invalid` sau `failed`), în aceeași tranzacție cu cheia de idempotență, deci o cerere întreruptă nu lasă niciun job în urmă. Aplicarea trece jobul în `committing` în tranzacția care aplică rândurile; lacătul pe rândul jobului ține până la sfârșitul ei, așa că o a doua aplicare concurentă așteaptă și apoi primește `409 exchange.job.invalid_state` (sau răspunsul memorat, dacă are aceeași `Idempotency-Key`). O anulare a tranzacției readuce jobul în starea dinainte.

```mermaid
stateDiagram-v2
    [*] --> uploaded: POST imports / fișier salvat
    uploaded --> validating: validarea preluată
    validating --> validated: fără erori blocante / previzualizare
    validating --> invalid: erori pe rând / raport
    validating --> failed: excepție
    invalid --> committing: POST commit / rândurile cu erori se sar
    invalid --> expired: 7 zile fără confirmare
    validated --> committing: POST commit
    committing --> committed: tranzacție reușită / audit
    committing --> failed: eroare / rollback complet
    validated --> expired: 7 zile fără confirmare
    committed --> [*]
    failed --> [*]
    expired --> [*]
```

Previzualizarea nu modifică datele aplicației: citește fișierul, aplică fiecare rând într-o tranzacție care se anulează, îl pune în corespondență cu entitățile existente, verifică regulile și produce un raport cu erorile și avertismentele pe rând (de exemplu, „dotare necunoscută: «tablă smart»”, cu sugestia `smartboard`; „clădirea nu există și se creează la confirmare”). Raportul conține contoarele (`rows`, `valid`, `errors`, `warnings`, `unchanged`), problemele (rând, coloană, severitate, cod, mesaj, sugestie, valoare; cel mult 1 000, cu `truncated`), pentru fiecare rând modificat vechea și noua valoare pe coloană (`changes`), corespondența rând → entitate (`mapping`: `created`, `updated`, `unchanged`, `skipped`) și o amprentă a clasificării rândurilor.

Aplicarea rulează într-o singură tranzacție. **Rândurile cu erori nu se importă**: cele valide se aplică, cele cu erori și cele care depind de ele se sar și rămân în raport. Un rând care coincide exact cu registrul este `unchanged` și nu scrie nimic, deci un al doilea import al aceluiași fișier nu schimbă nimic. Dacă amprenta recalculată la aplicare diferă de cea din previzualizare, importul se oprește cu `409 exchange.import.stale`, fără nicio scriere; avertismentele cer `acceptWarnings`. Un eșec neașteptat anulează întreaga tranzacție (`exchange.import.failed`, cu rândul la care s-a produs în `report.failure.row`); un eșec trecător al bazei de date (blocaj reciproc, serializare, așteptare peste `lock_timeout`, conexiune pierdută) lasă jobul neschimbat și răspunde `503` cu `Retry-After`, ca aplicarea să poată fi reluată. Fișierul încărcat conține date personale: se șterge când jobul e aplicat, eșuează sau e găsit expirat, iar fiecare încărcare șterge și un lot de fișiere și de chei de idempotență expirate (curățarea programată vine cu workerul). Fișierul are cel mult 10 MB și 5 000 de rânduri, iar o foaie `.xlsx` cel mult 5 001 × 64 de celule (verificat înainte ca biblioteca să încarce foaia); antetul are forma `ro / en`, dar coloanele se recunosc după cheia lor în `snake_case` englez; o celulă goală lasă valoarea curentă neschimbată, iar celulele-formulă se refuză.

Șabloanele se descarcă din aplicație (`GET /imports/templates/{kind}`), au o foaie de instrucțiuni bilingvă și liste de validare pentru câmpurile cu valori închise. Textul importat se păstrează așa cum a fost scris, iar orice fișier pentru foi de calcul produs de aplicație (acum șabloanele, apoi exporturile) neutralizează valorile care încep cu `=`, `+`, `-`, `@`, tab sau CR, ca să nu fie luate drept formule; CSV-ul este acceptat cu aceleași coloane, în UTF-8, cu separatorul `;`, `,` sau tab (detectat sau cerut prin `separator`). Importurile unei facultăți (`teachers`, `curricula`, `courses`, `groups`) cer `facultyId` și sunt făcute de secretariatul ei; `rooms` și `users` sunt ale secretariatului general și ale administratorului; `groups` cere și `semesterId`, din care vine anul universitar.

| Șablon | Conținut | Validări principale |
|--------|----------|---------------------|
| `rooms` | clădire, număr, nume, etaj, capacitate, tip, dotări (`cheie=valoare`), facultatea cu prioritate, politica | clădire existentă sau nouă (se creează doar cu `createMissingBuildings`); capacitate lipsă doar la sala virtuală; dotări din catalog; unicitatea (clădire, număr) |
| `teachers` | nume, titlu, email, facultatea principală, departament, afiliere | email valid și unic; un profesor existent este afiliat, nu duplicat |
| `curricula`, `courses` | aceleași coloane (program, cod, denumire, denumire în engleză, an, semestru, ore de curs, seminar, laborator și proiect, credite, opțională, departament); `courses` cuprinde o singură disciplină | program existent; ore întregi ≥ 0; credite 0–30; cod unic în program |
| `groups` | program, an, cod, nivel, codul părintelui, numărul de studenți | arbore coerent, pe nivelul imediat inferior; număr de studenți la fiecare nod nou |
| `users` | email, nume, rol, facultate, program, grupă (doar studenți) | rol valid; facultatea obligatorie la secretariate și decanat; personalul nou primește o invitație, fără email trimis; numele nu se stochează |

### 9.2 Exporturile

Toate exporturile sunt asincrone (`POST /exports` → `202` → `GET /exports/{id}`, apoi `GET /exports/{id}/file`), pentru că o facultate întreagă înseamnă sute de pagini; fișierele expiră după 7 zile.

| Export | Format | Notă |
|--------|--------|------|
| Orarul | PDF, Excel | ținta (facultate, grupă, profesor, sală), forma (șablonul semestrului sau o săptămână anume) și versiunea (implicit cea publicată). PDF-ul are fonturi cu diacritice, insignele de recurență (`S`, `I`, `P`, `M1`, `M2`, `×2`, „forță majoră”) și legenda lor pe fiecare pagină; Excelul are o grilă pe țintă și o foaie-listă, o activitate pe rând |
| Rapoartele de semestru | asincron | ocuparea sălilor, forțele majore, reprogramările (orele mutate sau anulate, cu recuperarea); se exportă înainte de arhivare |
| Datele unui utilizator | JSON | contul propriu sau, pentru administrator, un cont dezactivat, la cererea responsabilului cu protecția datelor; auditat |
| Jurnalul de audit | fișier asincron (`GET /audit-events/export`) | filtrat pe facultate și interval |
| Instanța problemei | XML ITC-2019 | §9.3 |

### 9.3 Schimbul de instanțe ITC-2019 și CB-CTT

Cerința T-11 cere ca o problemă să poată fi exportată și importată în formatele competițiilor internaționale de orare, pentru *benchmark*-uri publice, experimente pe instanțele competițiilor și comparații cu solvere externe. Exportul și importul instanțelor standard sunt rezervate administratorului și lucrează pe semestre de test.

**Exportul ITC-2019** produce, în formatul XML al competiției ITC-2019 [Müller et al., 2018], instanța problemei unei facultăți sau a universității. Corespondența este directă, pentru că formatul folosește aceleași concepte de bază: intervale de 5 minute (288 pe zi, egal cu pasul motorului) și un șir de biți pentru săptămâni, echivalentul măștii.

| Element ITC-2019 | Sursa în GENESIS 2.0 | Observații |
|------------------|----------------------|------------|
| `<problem nrDays nrWeeks slotsPerDay>` | semestrul: numărul de săptămâni didactice | cel mult 63 de săptămâni |
| `<room>` | sălile, fără cele virtuale | identificatori numerici, cu tabel de corespondență păstrat separat (anonimizare) |
| indisponibilitățile sălilor | rezervările SG și ocuparea externă a sălii | ocuparea externă devine indisponibilitate |
| `<course>`, `<config>`, `<subpart>` | oferta, o singură configurație, componenta | repartizarea pe formații este înghețată |
| `<class>` | seria de întâlniri | limita este mărimea formației |
| `<time days start length weeks>` | domeniul seriei: zile × ore de start × opțiunile de mască | masca devine șirul `weeks`: poziția *k* (numerotată de la 0) este săptămâna *k+1*; plasările blocate au o singură opțiune |
| `<distribution type="SameAttendees" required="true">` | profesorul comun și grupele-frunză comune | formatul nu are profesori; conflictele lor devin distribuții obligatorii |
| `SameDays`, `Precedence`, `MaxDayLoad`, `MaxBreaks` | regulile corespunzătoare ale secretariatelor | regulile soft devin distribuții neobligatorii, cu penalizarea egală cu ponderea |
| `<student>` | fiecare grupă-frunză ca student sintetic | păstrează caracterul hard al suprapunerilor de grupă |
| `<solution>` (opțional) | plasările unei versiuni | pentru validarea cu validatorul oficial |

Forța majoră aprobată se exportă prin eliminarea distribuției `SameAttendees` pentru perechea și săptămânile respective. Indisponibilitatea profesorilor și ocuparea externă a profesorilor și grupelor nu au entități corespunzătoare în format, deci sunt eliminate din domeniul de timp al claselor afectate. Limitele formatului sunt documentate în raportul exportului, ca rezultatele unui solver extern să fie interpretate corect.

**Importul ITC-2019** (`POST /imports/itc2019`) este **parțial**: repartizarea studenților se îngheață în grupe-frunză; clasele cu un singur tipar de zile devin serii, cu combinațiile de timpi neadmise excluse printr-o regulă hard; penalizările de timp și de sală devin reguli soft; clasele ale căror timpi au tipare de zile diferite și constrângerile de distribuție fără echivalent se exclud. Importul produce, pentru fiecare instanță, un raport de pierderi cu fracțiile claselor importate exact, aproximate și excluse.

**Importul `.ectt`** (`POST /imports/ectt`) citește instanțele de orar bazat pe curriculum (CB-CTT) [Bonutti et al., 2012] și creează un semestru de test cu o singură săptămână didactică: zilele și perioadele devin o grilă orară, sălile devin săli (cu situl ca clădire), cursurile devin oferte cu o componentă de curs, o formație și atâtea serii săptămânale câte prelegeri are cursul, curricula devin grupe-frunză, iar restricțiile de indisponibilitate, de sală, de zile minime de lucru și de prelegeri duble devin reguli ale secretariatului.

## 10. Erorile

### 10.1 Formatul

Toate erorile au formatul **Problem Details** (RFC 9457) [Nottingham et al., 2023], cu tipul de conținut `application/problem+json` și două extensii: `code`, codul de eroare al domeniului, stabil și documentat, și `traceId`, identificatorul de corelare.

```json
{
  "type": "https://orar.universitate.ro/errors/publishing.publish.conflicts_found",
  "title": "Orarul are conflicte cu resursele altor facultăți",
  "status": 409,
  "detail": "3 conflicte cross-facultate; publicarea nu a avut loc.",
  "instance": "/api/v1/versions/0193…/publish",
  "code": "publishing.publish.conflicts_found",
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01",
  "report": { "internal": 0, "crossFaculty": 3, "threadIds": ["0193…", "0193…"] }
}
```

`title` este localizat după `Accept-Language` (română implicit, engleză); `code` nu se traduce și este singurul câmp pe care clientul îl folosește în logică. Erorile de validare adaugă `errors`, un dicționar câmp → listă de mesaje.

### 10.2 Codurile de stare

| Stare | Când |
|-------|------|
| `200`, `201`, `204` | citire; creare (cu `Location` și `ETag`); acțiune fără corp de răspuns |
| `202 Accepted` | operație asincronă pusă în coadă; `Location` indică resursa de urmărire |
| `304 Not Modified` | `If-None-Match` coincide (citiri cu cache, fluxuri ICS) |
| `400 Bad Request` | cerere malformată |
| `401 Unauthorized` | JWT lipsă, expirat sau invalid |
| `403 Forbidden` | resursa este vizibilă, dar acțiunea nu este permisă |
| `404 Not Found` | resursa nu există sau nu este vizibilă utilizatorului |
| `409 Conflict` | starea resursei nu permite operația (regulă de domeniu) |
| `410 Gone` | token de acțiune expirat, folosit sau invalidat; fișier de export expirat |
| `412 Precondition Failed` | `If-Match` nu mai corespunde; corpul conține starea curentă |
| `413`, `415` | fișier prea mare; tip de conținut neacceptat |
| `422 Unprocessable Content` | validare de domeniu eșuată; cheie de idempotență refolosită cu alt corp |
| `428 Precondition Required` | `If-Match` lipsă pe o resursă editabilă |
| `429 Too Many Requests` | limită de rată sau capacitatea micro-solverului depășită; antet `Retry-After` |
| `503 Service Unavailable` | o dependență critică este indisponibilă; antet `Retry-After` |

### 10.3 Codurile de domeniu

Codurile au forma `<modul>.<obiect>.<motiv>`, cu prefixul modulului care emite eroarea; codurile transversale ale infrastructurii au două segmente, `<categorie>.<motiv>`. Selecția de mai jos acoperă codurile pe care un client trebuie să le trateze explicit.

| Cod | Stare | Semnificație |
|-----|-------|--------------|
| `validation.failed` | 422 | reguli de validare încălcate, cu `errors` pe câmp |
| `auth.mfa_required` | 403 | acțiunea cere al doilea factor |
| `identity.not_provisioned` | 403 | identitate fără cont provizionat, cont suspendat sau dezactivat ori email schimbat |
| `identity.invitation.domain_not_allowed` | 422 | invitația de personal pe un domeniu de student, sau adăugarea într-o grupă a unei adrese care nu e pe domeniul studenților |
| `identity.invitation.not_pending` | 409 | revocarea unei invitații care nu mai e în așteptare |
| `identity.concurrent_change` | 409 | o cerere simultană scrie aceleași rânduri (de exemplu, aceeași adresă invitată de două ori deodată) și reîncercarea s-a lovit din nou de cheie; cererea se poate repeta |
| `identity.user.invalid_transition` | 409 | tranziție de stare nepermisă pentru contul respectiv |
| `identity.user.role_not_assignable` | 403 | rol sau cont pe care apelantul nu îl poate atribui, retrage sau gestiona (SG pentru `admin` și `general_secretariat`) |
| `concurrency.precondition_required` / `concurrency.precondition_failed` | 428 / 412 | `If-Match` lipsă / depășit |
| `idempotency.key_reused` / `idempotency.in_progress` | 422 / 409 | aceeași cheie cu alt corp / operație încă în curs |
| `calendar.semester_archived` | 409 | semestrul este arhivat, doar citire |
| `calendar.semester.has_published_timetables` | 409 | modificarea structurii calendarului după ce o facultate a publicat |
| `calendar.semester.too_many_weeks` | 422 | semestrul ar avea mai mult de 63 de săptămâni didactice |
| `calendar.semester.invalid_transition` | 409 | trecere de stare nepermisă a semestrului |
| `calendar.semester.already_exists` | 409 | anul are deja un semestru cu acest număr |
| `calendar.semester.overlaps` | 409 | datele semestrului se suprapun cu ale altui semestru din același an |
| `calendar.semester_busy` | 409 | semestrul e modificat de altă cerere; operația se poate relua |
| `calendar.academic_year.label_taken` | 409 | eticheta anului academic există deja |
| `calendar.delivery_period.in_use` | 409 | perioada de predare e folosită de o ofertă |
| `calendar.exception.already_exists` | 409 | ziua liberă există deja pentru acel domeniu |
| `calendar.time_grid.name_taken` | 409 | numele grilei orare există deja |
| `calendar.week_outside_semester` | 422 | săptămâna sau ziua cade în afara săptămânilor didactice ale semestrului |
| `calendar.still_referenced` | 409 | rândul e încă referit de date din afara calendarului și nu se poate modifica sau șterge |
| `spaces.room.has_published_occurrences` | 409 | dezactivarea, micșorarea, schimbarea tipului sau trecerea „doar evenimente” a unei săli cu ocurențe publicate de azi încolo (ziua instituției) sau cu rezervări de evenimente ori examene viitoare |
| `spaces.room.unknown_feature` | 422 / 400 | dotare în afara catalogului: 422 pe corpul unei scrieri, 400 pe `feature` dintr-o căutare |
| `spaces.room_feature.in_use` | 409 | tipul unei dotări sau o opțiune a ei e folosit încă de săli |
| `spaces.room.composition_invalid` | 422 | părțile unei săli divizibile încalcă regulile compoziției (inclusiv o parte care aparține deja altei săli, ori dezactivarea unei săli care e parte sau întreg) |
| `spaces.building.has_active_rooms` | 409 | dezactivarea unei clădiri care mai are săli active; sălile se dezactivează întâi, fiecare cu verificarea ei |
| `spaces.room.busy` · `availability.teacher.busy` | 409 | datele sălilor, respectiv ale profesorului, sunt blocate de altă cerere (lacăt sau impas); cererea se poate relua |
| `spaces.room.duplicate`, `spaces.building.duplicate` | 409 | numărul sălii în clădire, respectiv codul clădirii, există deja |
| `request.payload_too_large` | 413 | corpul sau fișierul încărcat depășește limita (10 MB la importuri) |
| `bookings.booking.slot_taken` | 409 | intervalul este deja ocupat |
| `academic.group.has_commitments` | 409 | ștergerea unei grupe sau adăugarea de copii sub o frunză, când rezervări, formații, audiențe sau studenți o referă |
| `academic.group.has_children` · `academic.group.invalid_level` · `academic.group.size_required` | 409 · 422 · 422 | nod cu copii; copil care nu are nivelul imediat inferior părintelui; nod nou fără mărime |
| `academic.*.duplicate` | 409 | cheia naturală (facultate, departament, program, grupă, disciplină, ofertă) există deja |
| `academic.series.regeneration_conflict` | 409 | regenerarea seriilor ar retrage serii la care se referă plasări sau ocurențe, ar schimba săptămânile sau durata unei serii plasate astfel încât plasarea ei nu mai încape, sau o perioadă de predare nouă ar lăsa o plasare în afara ei; `errors.series` numește exact seriile care blochează, iar nimic nu se scrie |
| `academic.section.has_placements` · `academic.section.scheduling_faculty_invalid` | 409 · 422 | formație cu plasări; facultate planificatoare care nu face parte din audiența ofertei |
| `academic.section.group_not_in_audience` | 422 | formația conține o grupă care nu e în audiența acceptată a ofertei, nici sub o grupă din ea (o grupă a altei facultăți intră în formații doar după ce facultatea ei o acceptă) |
| `academic.audience.group_in_section` | 409 | o grupă scoasă din audiență, sau un nod de sub ea, e încă într-o formație a ofertei; se scoate întâi din formație |
| `academic.offering.invalid_transition` | 409 | starea ofertei nu poate trece în cea cerută: `draft` → `ready` sau `cancelled`, `ready` → `cancelled`; o ofertă anulată rămâne anulată |
| `academic.offering.busy` | 409 | oferta e modificată de altă cerere care îi ține rândurile; cererea se poate relua |
| `academic.coupling.not_proposed` · `academic.coupling.reason_required` | 409 · 422 | decizie pe un cuplaj care nu mai e propus; respingere fără motiv |
| `rules.type.invalid` · `rules.target.not_found` · `rules.params.invalid` · `rules.params.unknown_member` · `rules.strength.fixed` · `rules.weight.invalid` · `rules.alternate_with.invalid` | 422 | scrierea unei reguli încalcă catalogul tipurilor, ținta sau schema parametrilor |
| `rules.rule.busy` | 409 | altă cerere ține lacătul de care are nevoie scrierea regulii; cererea se poate relua |
| `availability.teacher.not_affiliated` | 403 / 422 | editarea disponibilității unui profesor neafiliat facultății (403); alocarea la o formație sau atașarea la o regulă a unui profesor neafiliat (422) |
| `timetabling.preflight.blocking` | 422 | rularea nu pornește din cauza problemelor blocante |
| `timetabling.run.already_active` | 409 | orarul are deja o rulare activă |
| `timetabling.placement.out_of_domain` | 422 | mască în afara perioadei, oră în afara grilei, sală neeligibilă |
| `timetabling.placement.locked` | 409 | mutarea unei plasări blocate |
| `timetabling.placement.hard_conflict` | 409 | mutarea ar crea un conflict hard nou; nimic nu se salvează |
| `timetabling.whatif.capacity_exceeded` | 429 | micro-solverul este ocupat; cererea poate fi trimisă asincron |
| `publishing.publish.*` | 409 / 403 | rezultatele publicării (§3.3); publicarea parțială fără permisiune primește `403` |
| `conflicts.proposal.invalid` | 409 | propunerea creează conflicte noi |
| `conflicts.vote.not_participant` | 403 | votantul nu este participant obligatoriu |
| `conflicts.apply.revalidation_failed` | 409 | reverificarea de la aplicare a eșuat; propunerea a devenit invalidă |
| `overrides.override.type_not_allowed` | 422 | tip de forță majoră neaprobabil (sală sau profesor în două locuri) |
| `overrides.override.in_use` | 409 | revocarea definitivă a unei forțe majore care încă acoperă angajamente |
| `publishing.occurrence.in_past` | 409 | reprogramarea unei ocurențe deja ținute |
| `notifications.action_token.*` | 404 / 410 | token invalid, expirat, folosit sau invalidat |
| `exchange.import.invalid` | 422 | fișierul nu are niciun rând de date sau niciun rând valid |
| `exchange.import.invalid_format` · `exchange.import.too_many_rows` · `exchange.import.missing_column` | 422 | fișier ilizibil sau peste limita de siguranță (un tip de fișier necunoscut e tot 422); peste 5 000 de rânduri; coloană cerută lipsă |
| `exchange.import.stale` | 409 | datele s-au schimbat între previzualizare și aplicare; nimic nu s-a scris |
| `exchange.import.warnings_not_accepted` | 422 | previzualizarea are avertismente pe care aplicarea nu le-a acceptat |
| `exchange.job.invalid_state` · `exchange.job.expired` | 409 · 410 | jobul nu poate fi aplicat în starea lui (sau e aplicat chiar acum); jobul a expirat, iar fișierul lui se șterge |
| `exchange.import.failed` | 503 | un eșec trecător al bazei de date a oprit importul; nimic nu s-a scris, jobul e neschimbat și cererea se poate relua după `Retry-After` |
| `exchange.import.*` (probleme pe rând) | — | `duplicate_in_file`, `depends_on_row`, `reference_not_found`, `not_an_integer`, `account_conflict`, `formula_not_allowed`, `building_created` (avertisment), `unknown_column` (avertisment): apar în raport, nu ca răspuns de eroare |
| `identity.user.last_admin` | 409 | suspendarea, dezactivarea sau retragerea rolului de la ultimul administrator activ |
| `rate_limit.exceeded` | 429 | limita de rată a politicii respective |
| `platform.dependency_unavailable` | 503 | o dependență critică este indisponibilă |

Același prefix de modul se folosește și pentru tipurile de notificare (de exemplu `conflicts.thread_opened`, `publishing.timetable_published`).

## 11. Versionarea și evoluția contractului

- **Versiunea majoră** este parte din cale: `/api/v1` este prima. În interiorul unei versiuni majore se fac doar schimbări **aditive**: câmpuri noi în răspunsuri, parametri opționali noi, valori noi în enumerări, endpoint-uri noi. Clienții trebuie să trateze o valoare de enumerare necunoscută ca „altă stare”.
- **O schimbare incompatibilă** cere o versiune majoră nouă, servită în paralel cu cea veche cel puțin un semestru; endpoint-urile retrase primesc antetele `Deprecation` și `Sunset`.
- **Verificarea automată.** Documentul OpenAPI, schema evenimentelor și vectorii de test ai măștilor sunt generați la build și versionați în depozit, deci orice modificare de contract apare în *pull request* lângă codul care a produs-o. Integrarea continuă regenerează documentul, eșuează dacă acesta diferă de cel din depozit și îl compară cu versiunea de pe ramura principală, semnalând modificările incompatibile nedeclarate.
- **Căile din afara versiunii** (hubul, fluxurile ICS, webhook-urile, sănătatea) au contracte stabile proprii: o adresă de flux ICS dată unui calendar extern nu se schimbă la o versiune majoră nouă a API-ului.
- **Contractul dintre API și worker** este snapshot-ul problemei, care poartă propria versiune de schemă (`schema_version`), independentă de versiunea API-ului public.

Strategia de testare a contractului — testele de contract, verificate față de documentul OpenAPI, testele șabloanelor de email, testele de concurență pe perechile de operații care scriu în registru — este descrisă în [Testare și evaluare](13-testare-si-evaluare.md).
