# 12. Instalare și operare

Capitolul descrie cum ajunge GENESIS 2.0 din repository în funcțiune și cum este ținut în funcțiune: variantele de găzduire, cerințele de sistem, componentele care rulează, configurarea, secretele, baza de date și migrațiile, integrarea și livrarea continuă, backupul și restaurarea, observabilitatea, actualizările și procedurile de operare. Se adresează administratorului IT al universității și dezvoltatorului care pregătește o instalare. Arhitectura componentelor este descrisă în [Arhitectura](04-arhitectura.md), măsurile de securitate pe care operarea le aplică în [Securitate](11-securitate.md), iar testele care alimentează pipeline-ul în [Testare și evaluare](13-testare-si-evaluare.md).

> **Stadiu:** procedurile de instalare și operare sunt proiectate și se finalizează odată cu codul. Încă nu există imagini publicate; numele imaginilor, ale fișierelor din șablonul de deploy și ale utilitarelor de administrare sunt cele din proiectare și se confirmă la primul *release*. Fragmentele de configurare și de comenzi din acest capitol sunt marcate **(planificat)** și au rol ilustrativ.

Abrevieri: SG — secretariatul general; SF — secretariatul unei facultăți; GA — algoritmul genetic al motorului de generare; CI/CD — integrarea și livrarea continuă; PITR — recuperarea la un moment dat (*point-in-time recovery*); WAL — jurnalul de scriere anticipată al PostgreSQL (*write-ahead log*); RPO — pierderea maximă de date admisă; RTO — timpul maxim de revenire; SLO — obiectivul de nivel de serviciu; SBOM — inventarul componentelor software; DPA — acordul de prelucrare a datelor.

## 1. Principii de găzduire

GENESIS 2.0 este *single-tenant*: o instalare servește o singură universitate, cu toate facultățile ei. O universitate nouă înseamnă o instalare nouă, cu aceeași versiune de cod. Patru principii guvernează instalarea și operarea:

1. **Aceleași imagini și aceeași configurație** în toate mediile și în toate variantele de găzduire; diferă doar locul în care rulează containerele și serviciile administrate care le înlocuiesc. Imaginile nu conțin nicio valoare specifică unei instalări.
2. **Imaginile se construiesc o singură dată**, la integrarea în ramura principală; preproducția (*staging*) și producția rulează exact aceleași imagini, referite prin *digest*. Un *release* nu reconstruiește nimic, doar promovează.
3. **Revenirea nu atinge baza de date**: migrațiile lasă schema compatibilă cu versiunea anterioară a aplicației, deci o versiune poate fi retrasă fără restaurare.
4. **Configurația specifică universității stă în baza de date**, nu în cod: grilele orare, regulile de aprobare a forței majore, paleta de culori, sigla, domeniile de email instituțional. Două instalări diferă doar prin date și prin variabilele de mediu.

## 2. Componentele instalării

*Tabelul 12.1 — Componentele unei instalări.*

| Componentă | Rol | Observații |
|------------|-----|------------|
| `web` | aplicația Next.js (interfața) | fără stare proprie; cere datele de la API |
| `api` | API-ul ASP.NET Core, hubul de timp real SignalR, joburile ușoare (notificări, exporturi), micro-solverul *what-if* | stare doar în baza de date |
| `worker` | generarea orarelor (procesul de calcul, motorul GA) | fără stare; primește instantanee fără date personale; nu expune porturi |
| `migrator` | migrațiile bazei de date și schema cozii de joburi | job unic, rulat înaintea fiecărui deploy |
| PostgreSQL | baza de date a aplicației (schema `genesis`) și coada de joburi Hangfire (schema `hangfire`) | singura sursă de adevăr |
| Furnizorul de identitate | emite JWT OIDC; autentificare cu emailul instituțional (parolă sau cod pe email), doar de pe domeniile permise; opțional, SSO-ul universității | Supabase Auth sau orice furnizor OIDC |
| Redis | evenimente de progres, anularea rapidă a rulărilor, *backplane* SignalR, *cache*-ul scurt al rolurilor | doar date efemere; persistență dezactivată |
| `caddy` | proxy invers și TLS automat | singurul punct expus pe internet în varianta *self-hosted* |
| `otel-collector` | colectarea telemetriei (trasări, metrici, jurnale) | filtrează datele sensibile înainte de export |
| Email | trimiterea notificărilor | Resend sau, în varianta *self-hosted*, serverul SMTP al universității |

Coada de joburi stă în PostgreSQL, nu în Redis: o repornire a lui Redis nu pierde nimic durabil, iar rulările continuă (workerul nu depinde de Redis pentru calcul).

## 3. Mediile

*Tabelul 12.2 — Mediile proiectului.*

| Mediu | Scop | Topologie | Date |
|-------|------|-----------|------|
| Local | dezvoltare și depanare | Aspire 17 pornește PostgreSQL 18, Redis 8, `api`, `worker`, `web` și tabloul de bord Aspire (jurnale, trasări, metrici) dintr-o singură comandă (`aspire run`) | date sintetice și setul mic anonimizat |
| CI | testele automate | runner-e găzduite, containere de test pentru PostgreSQL și Redis | seturile de test |
| Preproducție (*staging*) | teste end-to-end, demonstrații, acceptanța cu secretariatele | varianta A la scară mică, cu proiect separat la furnizorul bazei de date | doar date anonimizate și utilizatori de test |
| Performanță | verificarea țintelor N-01…N-03 și campania experimentală | mașină cu 8 vCPU dedicate, creată la cerere; PostgreSQL pe mașină separată | seturile de evaluare |
| Pilot | pilotul „în umbră” cu facultățile pilot | topologia preproducției, într-o instalare separată | date reale, cu DPA semnat |
| Producție | o instalare per universitate | varianta A sau B | datele reale ale tuturor facultăților |

Până la pilot, preproducția rulează pe planuri gratuite: aplicația web pe Vercel, un proiect Supabase în UE și o singură mașină virtuală cu Docker Compose și Caddy pentru API, worker și Redis, cu imaginile din GHCR etichetate `sha-<commit>`. Planurile plătite se adoptă înainte de pilot. Preproducția are adrese proprii: aplicația web la `https://genesis-schedule.app` (`www` redirecționează la domeniul simplu) și API-ul la `https://api.genesis-schedule.app`, cu certificat Let's Encrypt obținut de Caddy; vechiul alias Vercel mai e acceptat doar ca origine secundară în lista CORS și în lista de redirecționări a furnizorului de autentificare. Emailurile de autentificare (coduri, confirmări, resetarea parolei) pleacă prin SMTP-ul Resend, de la `no-reply@genesis-schedule.app`, nu prin serviciul de email încorporat al furnizorului. Secretele stau doar în variabile de mediu sau în depozitele de secrete ale platformelor, niciodată în repository; cheia secretă a furnizorului de autentificare nu se dă niciodată API-ului sau aplicației web.

Pentru că pilotul primește date reale, el rulează într-o instalare proprie, ca preproducția să rămână doar cu date anonimizate. Preproducția diferă de producție doar prin dimensiune și prin date; orice diferență de configurație între ele (altă versiune de PostgreSQL, alt mod de conexiune, alt furnizor de email) este tratată ca defect de infrastructură, pentru că invalidează testele end-to-end.

## 4. Variantele de găzduire

### 4.1 Varianta A — cloud administrat în UE

Varianta A este recomandată pentru pilot și pentru prima producție. Aplicația web rulează pe o platformă de găzduire Next.js (Vercel), API-ul, Redis și proxy-ul pe o mașină virtuală, workerul pe o mașină cu vCPU dedicate (Hetzner), iar baza de date și autentificarea la un furnizor administrat (Supabase), toate în regiuni din UE.

```mermaid
flowchart LR
    subgraph WEBH["Găzduirea aplicației web (UE)"]
        WEB["Next.js"]
    end
    subgraph APPN["Nodul aplicației (UE)"]
        CADDY["Caddy · TLS"]
        API["API ASP.NET Core"]
        RED[("Redis")]
        OTC["Colector OpenTelemetry"]
    end
    subgraph CMPN["Nodul de calcul (UE) · vCPU dedicate"]
        WRK["Worker GA"]
    end
    subgraph DBP["Baza de date și identitatea (UE)"]
        AUTH["Supabase Auth"]
        PG[("PostgreSQL")]
    end
    RS["Resend (UE)"]
    OBJ[("Stocare de obiecte (UE)<br/>copiile logice")]

    WEB -- "HTTPS" --> CADDY --> API
    API -- "SQL/TLS" --> PG
    WRK -- "SQL/TLS" --> PG
    API <--> RED
    WRK -- "rețea privată" --> RED
    WEB --> AUTH
    API -- "JWKS" --> AUTH
    API --> RS
    PG -.->|"copie logică zilnică"| OBJ
```

*Figura 12.1 — Topologia variantei A.*

*Tabelul 12.3 — Dimensionarea variantei A.*

| Nod | Servicii | Dimensionare inițială | Justificare |
|-----|----------|-----------------------|-------------|
| Aplicația web | platforma de găzduire Next.js, regiunea funcțiilor în UE | plan profesional | componente server care cer date de la API; fără stare proprie |
| Nodul aplicației | `caddy`, `api`, `redis`, `otel-collector`, în Docker Compose | 4 vCPU, 8 GB RAM, 80 GB SSD; vCPU dedicate în perioadele de planificare | API-ul este limitat de I/O, cu excepția micro-solverului, sensibil la vecinii unei mașini partajate (ținta N-02) |
| Nodul de calcul | `worker` | 8 vCPU **dedicate**, 32 GB RAM | rulările GA folosesc toate nucleele câteva minute; vCPU partajate dau durate imprevizibile (ținta N-01) |
| Baza de date și autentificarea | PostgreSQL și Supabase Auth administrate, regiunea Frankfurt | cea mai mică instanță care ține bugetul de conexiuni sub 70 % din limită | baza rămâne sub 10 GB după câțiva ani (§13.1) |
| Stocarea backupurilor proprii | stocare de obiecte compatibilă S3, în UE | 100 GB | copiile logice zilnice și lunare |
| Email | Resend, domeniul de trimitere în regiunea Irlanda | după volum | câteva mii de emailuri pe lună în perioada de planificare |
| Observabilitate | serviciu administrat (Grafana Cloud), regiune UE | nivelul de bază | §10 |

Avantajele variantei A sunt lipsa administrării bazei de date, backupul și TLS-ul gata făcute și deploy-ul din git. Dezavantajele sunt datele la terți (care cer DPA), un cost lunar recurent și faptul că versiunea PostgreSQL este cea oferită de furnizor; proiectul nu depinde de funcții exclusive ale celei mai noi versiuni.

### 4.2 Varianta B — complet *self-hosted*

Varianta B este pentru universitățile care cer ca datele să rămână în infrastructura proprie. Folosește Docker Compose (sau Kubernetes, dacă universitatea îl are deja), cu containerele `caddy`, `web` (Next.js în modul *standalone*), `api`, `worker`, `postgres:18`, `redis:8` și un furnizor de identitate propriu: Supabase Auth *self-hosted* (GoTrue), Keycloak sau direct Microsoft Entra ID, pentru că API-ul acceptă orice JWT OIDC standard.

*Tabelul 12.4 — Dimensionarea minimă a variantei B.*

| Nod | Containere | Dimensionare minimă | Observații |
|-----|-----------|---------------------|------------|
| Serverul aplicației | `caddy`, `web`, `api`, `auth`, `redis`, `otel-collector` | 8 vCPU, 16 GB RAM, 100 GB SSD | `web` și `auth` adaugă câte 1–2 GB față de varianta A |
| Serverul de calcul | `worker` | 8 nuclee dedicate (fără supraalocare în hipervizor), 32 GB RAM | poate fi o mașină fizică existentă; nu are stare |
| Serverul de baze de date | `postgres:18`, `pgbackrest` | 4 vCPU, 16 GB RAM, 200 GB SSD cu IOPS garantate | `shared_buffers` ≈ 25 % din memorie, `max_connections` = 100 |
| Stocarea de backup | depozit pgBackRest pe stocare externă (NAS sau S3 compatibil), în altă clădire sau la alt furnizor | 500 GB | regula 3-2-1: trei copii, două medii, una în afara locației |
| Observabilitatea | Prometheus, Loki, Tempo, Grafana (sau, minimal, Seq) | 2 vCPU, 8 GB RAM, 200 GB | poate sta pe serverul aplicației la o universitate mică |

La o universitate mică, serverul aplicației și cel de baze de date se pot combina (12 vCPU, 32 GB RAM), dar serverul de calcul rămâne separat: o rulare de generare care ocupă toate nucleele nu trebuie să încetinească API-ul sau baza de date. Doar proxy-ul este expus pe internet (porturile 80 și 443); pentru un domeniu intern, certificatul se emite de autoritatea de certificare a universității. Imaginile se oglindesc în registrul universității, ca o restaurare să nu depindă de un registru extern.

### 4.3 Varianta intermediară — workerul la universitate

Workerul nu păstrează stare, primește doar instantanee fără date personale și inițiază el toate conexiunile, deci poate rula pe un server al universității, cu restul platformei în cloud. Varianta este utilă dacă universitatea are deja hardware de calcul. Conexiunile workerului extern spre baza de date și spre Redis trec printr-un tunel (WireGuard), cu TLS; rețeaua universității nu trebuie să deschidă porturi de intrare.

### 4.4 Alegerea variantei

| Criteriu | Varianta A | Varianta B |
|----------|-----------|-----------|
| Unde stau datele | la furnizori din UE, cu DPA | în infrastructura universității |
| Administrarea bazei, a backupului, a furnizorului de identitate | de furnizori | de IT-ul universității |
| Timpul de administrare estimat | 2–4 ore/lună | 8–12 ore/lună |
| Cost direct | abonamente lunare (§13.2) | hardware existent sau amortizat |
| Deploy-ul aplicației web | din git, pe platforma de găzduire | imaginea `web` în Compose |

Diferența reală dintre variante nu este costul infrastructurii, ci timpul de administrare: varianta B mută în sarcina IT-ului backupul bazei, actualizările PostgreSQL și Redis, furnizorul de identitate și observabilitatea.

## 5. Cerințe

### 5.1 Software

- Linux pe 64 de biți, cu Docker Engine și pluginul Docker Compose v2, pe toate mașinile care rulează containere.
- Pe mașina administratorului: `git`, clientul PostgreSQL (`psql`, `pg_dump`, `pg_restore`, versiunea 18), `curl`, `openssl` și acces SSH la mașini.
- Versiunile stack-ului (.NET 11, ASP.NET Core 11, Next.js 16.5, PostgreSQL 18 în varianta B, Redis 8) sunt incluse în imagini; administratorul nu le instalează separat.
- Pentru dezvoltare locală: SDK-ul .NET 11.0.1xx fixat prin `global.json`, Aspire CLI 17, Docker sau OrbStack, Node.js 26 și Supabase CLI (`supabase start`). Comanda `aspire run` pornește PostgreSQL, Redis, API-ul, workerul și aplicația web, cu tabloul de bord Aspire.
- În varianta B: pgBackRest (inclus în compunerea bazei de date) și componentele de observabilitate.

### 5.2 Conturi și acorduri

*Tabelul 12.5 — Conturile necesare.*

| Serviciu | Pentru ce | Varianta |
|----------|-----------|----------|
| Furnizorul bazei de date și al autentificării (Supabase, plan profesional, regiunea Frankfurt) | PostgreSQL, autentificarea, backupul furnizorului, PITR | A |
| Furnizorul de mașini virtuale și stocare de obiecte (UE) | nodul aplicației, nodul de calcul, copiile logice | A |
| Platforma de găzduire a aplicației web | aplicația Next.js | A |
| Resend | emailul | A; opțional în B |
| Serviciul de observabilitate (UE) | metrici, jurnale, trasări | A, opțional |
| GitHub | accesul la imaginile din registry și mediile de deploy | A, B |
| Directorul universității (Entra ID sau Google Workspace), doar dacă instituția folosește SSO | SSO; drepturi de înregistrare a unei aplicații | A, B, opțional |
| Zona DNS a universității | domeniile aplicației, ale API-ului și ale emailului | A, B |

Datele personale se găzduiesc în UE. Înainte de a încărca date reale, universitatea semnează acorduri de prelucrare a datelor cu fiecare furnizor care le prelucrează (N-06; vezi [Securitate](11-securitate.md)).

### 5.3 Ce se pregătește înainte de instalare

- numele de domeniu: aplicația web, API-ul și adresa de trimitere a emailurilor;
- datele instituției: numele, sigla, fusul orar (`Europe/Bucharest`), limba implicită și regula de aprobare a forței majore (doar SG sau SG și decanatul facultății afectate);
- lista facultăților: cod, nume, culoare, clădirea principală;
- domeniile de email permise: cele ale personalului, pe care se trimit invitații, și cel al studenților, pe care studenții își creează singuri contul (la universitatea pilot, `rau.ro` și `stud.rau.ro`);
- adresele primului administrator și ale primului cont SG;
- un seif pentru secrete, accesibil doar administratorilor.

## 6. Etapele instalării

Figura 12.2 prezintă ordinea pașilor, comună celor două variante; în varianta B, serviciile administrate se înlocuiesc cu containerele proprii.

```mermaid
flowchart TD
    S((" ")) --> P["Conturile, domeniile<br/>și seiful de secrete"]
    P --> DB["Baza de date<br/>și furnizorul de identitate"]
    DB --> VM["Mașinile, rețeaua privată<br/>și firewall-ul"]
    VM --> ENV["Configurarea<br/>și secretele"]
    ENV --> MIG["Rolurile bazei<br/>și migrațiile"]
    MIG --> UP["Pornirea api, worker, web"]
    UP --> EM["Domeniul de email verificat"]
    EM --> INIT["Inițializarea instanței"]
    INIT --> AUTHCFG["Domeniile permise, emailul de test<br/>și, opțional, SSO"]
    AUTHCFG --> HC{"Verificările de sănătate<br/>trec?"}
    HC -- nu --> FIX["Corectarea configurației<br/>componentei raportate"]
    FIX --> HC
    HC -- da --> BK["Primul backup și<br/>primul test de restaurare"]
    BK --> F(((" ")))
```

*Figura 12.2 — Etapele instalării unei instanțe.*

### 6.1 Baza de date și autentificarea

În varianta A:

1. Se creează un proiect la furnizorul bazei de date, în regiunea Frankfurt.
2. Se activează cheile asimetrice de semnare a JWT; API-ul validează tokenurile local, cu cheile publice din endpoint-ul JWKS al proiectului.
3. În setările API-ului de date al furnizorului, schema `genesis` **nu** se expune. Aplicația nu folosește schema `public`, iar cheia `service_role` nu se configurează în niciun container.
4. Conexiunile folosesc fie *pooler*-ul furnizorului (Supavisor) în *session mode* (portul 5432), fie conexiunea directă. *Transaction mode* (portul 6543) **nu** se folosește: reutilizează conexiunea serverului între tranzacțiile unor clienți diferiți, ceea ce este incompatibil cu instrucțiunile pregătite automat de Npgsql [Npgsql, f.a.] și cu interogările de durată ale cozii de joburi [Hangfire, f.a.-b].
5. Conexiunile folosesc TLS cu verificarea completă a certificatului (`SSL Mode=VerifyFull`), cu certificatul rădăcină al furnizorului.
6. În setările de autentificare: metodele email și parolă și cod pe email activate; parole de minimum 12 caractere, cu litere mici, mari și cifre; confirmarea emailului obligatorie; *hook*-ul HTTP de dinaintea creării utilizatorului, care refuză adresele din afara domeniilor permise ale instituției (înscrierea rămâne posibilă doar pe ele, ADR-0017); limitele de rată pentru autentificare și pentru trimiterea codurilor; adresa aplicației web în lista de redirecționări permise; factorul secundar TOTP activat. Respingerea parolelor compromise, durata maximă a sesiunii (7 zile) și timpul de inactivitate (12 ore) sunt funcții ale planului plătit al furnizorului: se activează la trecerea pe el. Toate setările de mai sus se aplică reversibil, cu scriptul `deploy/supabase/configure-auth.sh` (§6.6).

În varianta B, se pornește containerul PostgreSQL cu depozitul pgBackRest, se configurează `shared_buffers` și `max_connections` ca în Tabelul 12.4 și se alege furnizorul de identitate, configurat apoi prin variabilele `Auth__*` (§7.1).

### 6.2 Mașinile și rețeaua

Mașinile stau într-o rețea privată, cu autentificare SSH doar prin chei. Pe nodul aplicației, firewall-ul permite intrarea doar pe porturile 80 și 443 (și SSH din rețeaua administratorilor); pe nodul de calcul, nicio intrare publică în afară de SSH. Redis ascultă doar în rețeaua privată. Domeniul API-ului se îndreaptă spre adresa publică a nodului aplicației.

### 6.3 Rolurile bazei de date și migrațiile

Aplicația folosește trei roluri dedicate, niciunul superutilizator sau cu drept de ocolire a politicilor RLS: `genesis_api` (API-ul), `genesis_worker` (workerul) și `genesis_migrator` (proprietarul tabelelor, folosit doar de migrații și de copia logică). Drepturile lor și motivul acestei separări sunt descrise în [Securitate](11-securitate.md). Schema se instalează și evoluează cu imaginea `genesis-migrator`, care are patru comenzi: `bootstrap` (o singură dată, cu rolul de administrare al bazei de date, fără drept de superutilizator: creează rolurile, schemele `genesis`, `genesis_meta` și `hangfire` și extensiile; parolele rolurilor se setează într-un pas separat, din secretele instalării), `migrate` (cu rolul `genesis_migrator`, **înainte** de pornirea fiecărei noi versiuni de API și worker; §9.4), `init --file` (o singură dată: scrie instituția, facultățile, domeniile de email permise și invitația primului administrator dintr-un fișier al operatorului, care rămâne în afara depozitului; `deploy/init/example.json` conține doar date fictive) și `verify` (după migrare: verifică activarea RLS pe toate tabelele, numărul de politici, proprietarii și drepturile rolurilor). Migrațiile sunt migrații EF Core scrise de mână, în SQL, și rămân neschimbate după publicare: o modificare ulterioară înseamnă o migrație nouă. Istoricul lor stă în schema `genesis_meta`, la care rolurile de rulare nu au acces. În dezvoltarea locală, Aspire le rulează automat. La instalare, instituția nou creată nu are niciun domeniu de email permis până la rularea comenzii `init`.

### 6.4 Pornirea serviciilor

Repository-ul conține un șablon de deploy (planificat), cu fișierele Compose pentru nodurile fiecărei variante, un fișier de exemplu cu toate variabilele documentate și fără valori secrete, configurația proxy-ului (TLS automat, rutarea spre `web`, `api`, hubul de timp real și fluxurile ICS, cu eliminarea tokenurilor din jurnale), configurația de observabilitate, configurația de backup și lista de verificare a instalării (DNS, certificate, SPF/DKIM/DMARC, domeniile de email permise și *hook*-ul de autentificare, SSO dacă instituția îl folosește, primul backup, primul test de restaurare).

Fragmentul următor arată forma pornirii în varianta B; numele fișierelor și ale serviciilor se confirmă la primul *release*.

```bash
# (planificat) varianta B — pe serverul aplicației
docker compose -f compose/app.yml --env-file .env run --rm migrator
docker compose -f compose/app.yml --env-file .env up -d caddy web api auth redis otel-collector
# (planificat) pe serverul de calcul
docker compose -f compose/worker.yml --env-file .env up -d worker
```

În varianta A, aplicația web se construiește de platforma de găzduire din același commit, iar producția ei se promovează în aceeași fereastră cu deploy-ul API-ului.

### 6.5 Inițializarea instanței

Inițializarea se face o singură dată, după primul deploy, cu un utilitar de linie de comandă inclus în imaginea API-ului (planificat), idempotent. Pornește de la un fișier care descrie instituția, facultățile și primele conturi și execută, în ordine:

1. verifică conexiunile la PostgreSQL (cu rolul migratorului), Redis, JWKS și email;
2. rulează migrațiile;
3. creează rândul unic al instituției (nume, siglă, fus orar, limba implicită, regula de aprobare a forței majore);
4. creează facultățile;
5. creează grila orară implicită și catalogul inițial de dotări ale sălilor;
6. invită primul administrator și primul cont SG;
7. rulează verificările de sănătate și afișează pașii rămași din lista de verificare.

Rulat a doua oară, utilitarul refuză crearea unei a doua instituții și nu dublează facultățile. Domeniul de email trebuie să fie verificat înainte de inițializare, pentru că aceasta trimite invitații. Primul administrator și primul cont SG își înrolează la prima autentificare al doilea factor (TOTP), obligatoriu pentru rolurile lor.

### 6.6 Configurarea autentificării

Metodele de autentificare sunt emailul instituțional cu parolă, ca metodă principală, și codul de 6 cifre trimis pe email, ca variantă secundară (ADR-0017). Configurarea are trei pași:

1. în setările instituției se trec domeniile de email permise (`allowed_email_domains`) și, dintre ele, domeniile studenților (`student_email_domains`); într-o instalare de demonstrație, `ura.example` și `stud.ura.example`;
2. în furnizorul de identitate se activează *hook*-ul HTTP care refuză crearea unui utilizator din afara acestor domenii; API-ul repetă verificarea la fiecare cerere, pentru că hook-ul nu rulează la conturile create din administrare sau la schimbarea adresei;
3. se verifică livrarea emailurilor de autentificare (codurile și confirmările), care trec prin același domeniu de trimitere ca restul emailurilor (§6.7).

**Scriptul de configurare a furnizorului.** `deploy/supabase/configure-auth.sh` aplică prin API-ul de management al furnizorului adresele de site și de redirecționare, regulile parolei, codul de 6 cifre cu expirare de 10 minute, TOTP, șabloanele de email cu cod, SMTP-ul Resend (gazda `smtp.resend.com`, portul 465, expeditorul `no-reply@genesis-schedule.app`, cu limita de emailuri ridicată în consecință) și hook-ul. Înainte de orice modificare salvează configurația curentă într-un fișier local, în afara oricărui repository; `--restore <fișier>` o reface (fără secrete: API-ul de management le întoarce doar ca amprente, deci parola SMTP și secretul hook-ului rămân cele curente, iar dacă a doua cerere a restaurării eșuează, scriptul spune ce s-a restaurat deja), `--dry-run` arată diferențele fără să scrie, `--check` verifică invarianții (de câteva ori, pentru că furnizorul citește configurația cu întârziere după o salvare; o eroare trecătoare a API-ului pică doar încercarea respectivă), iar `--without-hook` lasă hook-ul neatins până când API-ul care îl servește e livrat. Invarianții verificați țin de încrederea API-ului în emailul din token: confirmarea emailului și confirmarea schimbării adresei pe ambele căsuțe pornite, emailul singura metodă de autentificare (telefon, furnizori externi, SAML și legarea manuală a identităților oprite), reautentificarea cerută la schimbarea parolei, plus regulile parolei, TOTP, adresa site-ului, SMTP-ul și hook-ul. Deploy-ul pică dacă setările publice ale furnizorului (`/auth/v1/settings`) arată altă metodă de autentificare decât emailul, confirmarea automată a emailului sau a telefonului ori SAML; restul se verifică cu `--check`, pentru că jetonul de management nu stă în CI. Jetonul de management, cheia SMTP (o cheie Resend doar pentru trimitere, restrânsă la domeniu) și secretul hook-ului se citesc dintr-un fișier local de secrete și nu apar în ieșire, în repository sau în loguri. Secretul hook-ului ajunge la API ca `Auth__HookSecret`, dintr-un fișier de mediu al mașinii cu drepturi restrânse. Un student înscris cu o adresă din afara domeniilor trebuie refuzat chiar de furnizor; aceeași verificare se repetă în API.

**SSO-ul** este opțional, pentru o instituție care are director propriu; universitatea pilot nu îl folosește. Dacă se activează:

- **Microsoft Entra ID:** se înregistrează o aplicație *single-tenant* (doar conturile directorului universității), cu adresa de *callback* a furnizorului de identitate; secretul de client se păstrează în seif, cu data expirării; furnizorul Microsoft se activează în furnizorul de identitate; în setările instituției se verifică lista domeniilor de email acceptate. Politicile MFA ale conturilor SSO rămân în sarcina directorului universității.
- **Google Workspace:** se creează un client OAuth de tip aplicație web, cu aceeași adresă de *callback*, restricționat la domeniul universității.
- **SAML 2.0** este disponibil prin furnizorul de identitate, pe planurile care îl includ; în varianta B, aceeași configurare se face în GoTrue sau Keycloak.

**Testul:** autentificarea cu un cont de probă de pe un domeniu de personal (și, dacă e activat, din directorul universității); o adresă din afara domeniilor permise trebuie refuzată, iar o adresă de student trebuie să ajungă la mesajul că nu e încă legată de o grupă. Dacă API-ul respinge tokenul, jurnalul indică revendicarea greșită: emitentul (`iss`), audiența (`aud = authenticated`) sau algoritmul (trebuie să fie asimetric, ES256 sau RS256). Un cont de personal autentificat fără invitație vede mesajul că nu are încă acces — comportamentul este corect. Rotirea cheilor de semnare la furnizor nu cere repornirea API-ului.

### 6.7 Configurarea emailului

1. La furnizorul de email se adaugă domeniul de trimitere (domeniul universității sau un subdomeniu dedicat), în regiunea UE.
2. În zona DNS se adaugă exact înregistrările afișate de furnizor: SPF, DKIM și, dacă se cere, adresa de retur.
3. Se adaugă o politică DMARC pentru domeniu, începând cu o politică de monitorizare și trecând apoi la una restrictivă.
4. Se creează o cheie API restrânsă la trimitere și la domeniul verificat (o a doua cheie, tot doar pentru trimitere, servește SMTP-ul furnizorului de autentificare) și se configurează *webhookul* pentru respingeri (*bounce*) și reclamații spre API, cu secretul lui de semnare.
5. Se trimite un email de test din setările administratorului.

Emailurile pleacă printr-un *outbox*: o eroare temporară a furnizorului nu pierde mesaje, iar reîncercările nu le dublează (cheia de idempotență este identificatorul din outbox).

### 6.8 Configurarea notificărilor push (planificat)

Notificările Web Push nu cer un cont la un furnizor: API-ul vorbește direct cu serviciile de push ale browserelor. Instalarea are nevoie doar de o pereche de chei VAPID, proprie instalării:

1. Se generează o singură dată perechea de chei VAPID (curba P-256), cu utilitarul de administrare din imaginea API-ului (planificat).
2. Cheia privată se furnizează ca secret (§7.2); cheia publică și adresa de contact a instalării (`mailto:` spre echipa IT a universității) se setează ca variabile obișnuite (§7.1).
3. Din setările administratorului se trimite o notificare de test pe dispozitivul propriu, abonat în prealabil din preferințe.

Perechea nu se rotește periodic: o pereche nouă invalidează toate abonamentele existente, iar utilizatorii trebuie să-și reaboneze dispozitivele. Se schimbă doar la compromiterea cheii private.

## 7. Configurarea

### 7.1 Variabilele de mediu

API-ul și workerul citesc configurarea standard .NET (fișierul `appsettings.json` din imagine, suprascris de variabilele de mediu cu separatorul `__`); aplicația web citește variabilele Next.js. Tabelul 12.6 descrie variabilele principale; lista completă, documentată, se livrează cu șablonul de deploy. Variabilele marcate ca secrete nu se scriu în fișierul de mediu, ci se furnizează ca secrete montate (§7.2).

*Tabelul 12.6 — Variabilele de configurare principale.*

| Variabilă | Container | Valoare / exemplu | Rol | Secret |
|-----------|-----------|-------------------|-----|:------:|
| `ConnectionStrings__Genesis` | api, worker | `Host=…;Port=5432;Username=genesis_api;…` (rolul diferă pe container) | conexiunea aplicației la PostgreSQL | da |
| `ConnectionStrings__Hangfire` | api, worker | aceeași bază, schema `hangfire` | coada de joburi | da |
| `Redis__Configuration` | api, worker | `redis:6379,ssl=true,abortConnect=false` (cu parola) | progres, anulare, *backplane* SignalR, cache | da |
| `Redis__SnapshotSigningKey` | api | 32 de octeți aleatori, în base64, aceiași pe toate instanțele API | semnătura HMAC a instantaneelor apelantului păstrate în Redis; fără ea, fiecare proces semnează cu o cheie aleatorie proprie și instanțele nu își împart *cache*-ul | da |
| `Auth__Authority`, `Auth__Audience`, `Auth__JwksUrl` | api | emitentul OIDC, `authenticated`, adresa JWKS | validarea JWT | nu |
| `Cors__AllowedOrigins` | api | originea exactă a aplicației web | CORS limitat la frontend | nu |
| `Web__BaseUrl` | api | adresa publică a aplicației web (în preproducție, `https://genesis-schedule.app`) | adresa paginii de autentificare din răspunsul invitațiilor | nu |
| `Auth__HookSecret` | api | secretul *Standard Webhooks* al hook-ului de dinaintea creării utilizatorului | semnătura hook-ului; fără el, hook-ul refuză orice apel | da |
| `ForwardedHeaders__KnownProxies__0` (sau `ForwardedHeaders__KnownNetworks__0`) | api | adresa fixă a proxy-ului în rețeaua Docker (în preproducție, Caddy la `172.31.240.250`); o rețea întreagă, în CIDR, doar dacă proxy-ul nu are adresă fixă | antetele `X-Forwarded-*` sunt acceptate doar de la proxy, nu și de la celelalte containere ale rețelei; limitele de rată partiționează după adresa corectată | nu |
| `RateLimiting__DefaultPerMinute`, `…__AuthSensitivePerMinute`, `…__AnonPerMinute`, `…__HookPerMinute` | api | `600`, `30`, `120`, `600` | limitele politicilor de limitare a ratei | nu |
| `App__PublicBaseUrl` | api | adresa publică a aplicației | linkurile din emailuri și din fluxurile ICS | nu |
| `Email__From`, `Email__ReplyTo` | api | adresa de trimitere a universității | domeniul de trimitere cu SPF, DKIM, DMARC | nu |
| cheia API a furnizorului de email, secretul webhookului | api | — | trimiterea și primirea evenimentelor de livrare | da |
| cheia SMTP a furnizorului de email | furnizorul de autentificare | — | emailurile de autentificare (coduri, confirmări); doar în setările furnizorului și în fișierul local de secrete | da |
| cheia de semnare a tokenurilor de acțiune (cu identificator de versiune) | api | — | linkurile de vot din email | da |
| `Push__VapidPublicKey`, `Push__VapidSubject` | api | cheia publică VAPID; `mailto:` spre echipa IT a universității | identificarea instalării la serviciile de push; cheia publică e servită clienților prin `GET /push/vapid-public-key` (planificat) | nu |
| `Push__VapidPrivateKey` | api | — | semnarea cererilor Web Push (planificat) | da |
| `Hangfire__Queues`, `Hangfire__WorkerCount` | api, worker | api: `default,notifications`; worker: `generation,solver`, cu 1–2 pe `generation` | cozile procesate și concurența | nu |
| `Engine__MaxThreads` | worker | `8` | plafonul de fire al unei rulări | nu |
| `Solver__MaxConcurrent` | api | numărul de nuclee − 1 | semaforul micro-solverului | nu |
| `DOTNET_PROCESSOR_COUNT` | worker | numărul de vCPU dedicate (`8`) | numărul de procesoare raportat runtime-ului | nu |
| `DOTNET_gcServer` | worker | `0` | colectorul de memorie *Workstation* concurent (§7.3) | nu |
| `OTEL_EXPORTER_OTLP_ENDPOINT`, `OTEL_SERVICE_NAME`, `OTEL_RESOURCE_ATTRIBUTES` | api, worker | `http://otel-collector:4317`, `genesis-api`, `deployment.environment=production,service.version=…` | telemetria | nu |
| `NEXT_PUBLIC_SUPABASE_URL`, `NEXT_PUBLIC_SUPABASE_PUBLISHABLE_KEY` | web | adresa proiectului, cheia publică | sesiunea în browser; cheia este publică prin natura ei | nu |
| `API_BASE_URL`, `NEXT_PUBLIC_API_BASE_URL` | web | adresa internă și cea publică a API-ului | apelurile din componentele server și din browser | nu |

Cheia `service_role` a furnizorului de identitate nu se setează în niciun container.

### 7.2 Secretele

Niciun secret nu stă în repository, în imagini sau în fișierele Compose. Secretele de rulare sunt *Docker secrets* (sau secretele orchestratorului), montate ca fișiere și citite de configurarea .NET prin furnizorul `KeyPerFile`, cu numele fișierului egal cu numele variabilei; sursa lor sunt fișiere criptate (SOPS), decriptate doar pe mașină, la deploy. În varianta A, aplicația web folosește variabilele de mediu criptate ale platformei de găzduire, iar secretele pipeline-ului stau în mediile protejate ale CI-ului, cu aprobare pentru producție. Printre ele se află cheia privată VAPID a notificărilor push (planificat), furnizată ca orice alt secret montat. În preproducție, mediile CI sunt restrânse la ramura principală, iar credențialul de administrare al bazei de date stă într-un mediu separat, cu aprobare, folosit doar de fluxul manual de pregătire a bazei; deployul automat nu îl poate citi. Tot în preproducție, până la trecerea la secrete montate, conexiunile la bază ale API-ului și workerului stau pe mașina virtuală într-un fișier separat, folosit doar la interpolarea fișierului Compose, deci fiecare container primește doar conexiunea rolului său. Inventarul secretelor și calendarul de rotație sunt în [Securitate](11-securitate.md#7-secretele).

### 7.3 Firele, procesoarele și colectorul de memorie

Workerul plafonează numărul de fire la numărul de procesoare raportat de runtime, care respectă limitele containerului; `DOTNET_PROCESSOR_COUNT` se setează explicit egal cu numărul de vCPU dedicate. Motorul are 8 insule logice fixe: cu `WorkerCount` = 1, o rulare folosește toate cele 8 fire; cu `WorkerCount` = 2, fiecare rulare primește 4 fire, iar insulele se multiplexează pe ele, cu rezultat identic datorită determinismului (vezi [Algoritmul](06-algoritmul.md)). O singură instanță de worker rulează pe o mașină.

Colectorul de memorie diferă între procese. Workerul folosește colectorul *Workstation* concurent: varianta *Server* creează un heap și un fir de colectare per procesor logic, care ar concura cu insulele pentru aceleași nuclee, iar bucla motorului alocă aproape nimic; *Server GC* se activează doar dacă măsurătorile pe mediul de performanță o justifică. API-ul folosește colectorul implicit al ASP.NET Core, potrivit pentru multe cereri scurte și concurente, cu o limită de memorie a containerului de 3 GB după care runtime-ul își dimensionează heapul.

### 7.4 Conexiunile la serviciile de date

**PostgreSQL.** Suma poolurilor tuturor proceselor rămâne sub 70 % din limita disponibilă, cu rezervă pentru migrator, administrare și backup.

*Tabelul 12.7 — Bugetul de conexiuni la PostgreSQL.*

| Proces | Pool de acces la date | Pool al cozii de joburi | Total |
|--------|:---------------------:|:-----------------------:|:-----:|
| `api` | 20 | 5 | 25 |
| `worker` | 6 | 4 | 10 |
| `migrator` (doar la deploy) | 2 | — | 2 |
| Administrare, backup, monitorizare | — | — | 5 |
| **Total maxim** | | | **42** |

Parametrii conexiunii includ un nume de aplicație distinct pe proces (`genesis-api`, `genesis-worker`), ca vizualizarea activității bazei să arate cine ține conexiunile, un timp de comandă de 30 s (60 s pentru serviciul de publicare) și `SSL Mode=VerifyFull`.

**Coada de joburi.** Stă în schema separată `hangfire`. API-ul procesează cozile `default` și `notifications`, workerul cozile `generation` și `solver`; `WorkerCount` pe `generation` se fixează explicit la 1–2, pentru că valoarea implicită este nepotrivită pentru joburi limitate de CPU. Rulările de generare nu se reîncearcă automat (o rulare eșuată se investighează pe instantaneul ei); reîncercările emailurilor sunt gestionate de outbox, cu cel mult 8 încercări la intervale exponențiale, plafonate la 6 ore. Tabloul de bord al cozii este accesibil doar rolului `admin`, prin autentificarea aplicației. Crearea automată a schemei este dezactivată; schema este gestionată de migrator.

**Redis.** Transportă doar date efemere, cu persistența dezactivată și memoria plafonată (`maxmemory 512mb`, politica `volatile-lru`, care evacuează doar cheile cu durată de viață). Procesele pornesc și când Redis nu este încă disponibil. Canalele au prefixul `genesis:`, pentru cazul unei instanțe Redis comune cu alte aplicații ale universității. **La căderea lui Redis**, platforma se degradează controlat: rulările continuă, anularea funcționează prin baza de date, rolurile se citesc direct din bază, iar ecranul de rulare trece automat pe interogarea periodică a stării, la 5 s, în locul evenimentelor în timp real.

## 8. Integrarea și livrarea continuă

### 8.1 Pipeline-ul

Pe ramura principală se intră doar prin *pull request*. Figura 12.3 prezintă pipeline-ul de la cererea de integrare la producție (planificat, pe GitHub Actions).

```mermaid
flowchart TD
    S((" ")) --> PR["Pull request spre main"]
    PR --> CHK["Verificări pe PR<br/>build .NET și web, lint, tipuri, teste unitare,<br/>de componentă, de integrare, contract OpenAPI,<br/>benchmark scurt al motorului, scanarea secretelor"]
    CHK --> REV{"Porți trecute și<br/>revizie aprobată?"}
    REV -- Nu --> PR
    REV -- Da --> MRG["Merge pe main<br/>mesaj Conventional Commits"]
    MRG --> BLD["Build imagini api, worker, web, migrator<br/>SBOM, atestare, scanare"]
    BLD --> REG[("Registrul de imagini")]
    MRG --> VPRE["Build web pentru preproducție"]
    REG --> SIGS{"Semnătura și proveniența<br/>sunt valide?"}
    SIGS -- Nu --> STOP["Deploy refuzat, alertă"]
    SIGS -- Da --> MIGS["Preproducție: migrator"]
    MIGS --> DSTG["Preproducție: actualizarea containerelor<br/>worker oprit grațios"]
    VPRE --> DSTG
    DSTG --> SMK["Test de fum: sănătate, autentificare,<br/>o rulare scurtă pe setul mic"]
    SMK --> E2E["Teste end-to-end și de accesibilitate"]
    E2E --> OK{"Preproducția e verde?"}
    OK -- Nu --> RBS["Revenire la digestul anterior"]
    OK -- Da --> TAG["Tag de release vX.Y.Z"]
    TAG --> RSU["Suita de release: N-01…N-03 pe mediul de performanță,<br/>restaurare reușită în ultimele 30 de zile"]
    RSU --> APR{"Aprobare manuală<br/>pentru producție"}
    APR -- Da --> SIGP{"Semnătura și proveniența<br/>sunt valide?"}
    SIGP -- Nu --> STOP
    SIGP -- Da --> PRE["Producție: backup mai nou de 24 h<br/>și copie logică înainte de deploy"]
    PRE --> MIGP["Producție: migrator, faza expand"]
    MIGP --> DPRD["Producție: api, apoi worker oprit grațios,<br/>apoi web; aceleași digesturi ca pe preproducție"]
    DPRD --> MON["Monitorizare 30 min:<br/>erori 5xx, latență, rulări"]
    MON --> FIN{"Indicatori în prag?"}
    FIN -- Da --> REL["Release publicat, changelog"]
    FIN -- Nu --> RBP["Revenire la digesturile anterioare<br/>schema rămâne, e compatibilă"]
```

*Figura 12.3 — Pipeline-ul de integrare și livrare continuă.*

Producția are o poartă manuală, pentru că momentul unui deploy contează în calendarul universitar (§11.3). Fiecare imagine este etichetată cu commitul sursă (`sha-<commit>`), iar cele promovate primesc și eticheta *release*-ului (`vX.Y.Z`); producția le referă prin *digest*, nu prin etichetă, ca o etichetă mutată din greșeală să nu schimbe ce rulează.

### 8.2 Imaginile

*Tabelul 12.8 — Imaginile construite.*

| Imagine | Bază | Conținut | Observații |
|---------|------|----------|------------|
| `genesis-api` | imaginea ASP.NET Core 11 `resolute-chiseled-extra` (Ubuntu 26.04; fără *shell* și fără manager de pachete; include ICU și datele de fus orar necesare pentru limba română și `Europe/Bucharest`) | API-ul publicat în mod `Release`, șabloanele de email | utilizator neprivilegiat; sistem de fișiere doar pentru citire, cu `/tmp` în memorie; portul 8080 |
| `genesis-worker` | imaginea ASP.NET Core 11 `resolute-chiseled-extra` (pentru endpointurile de sănătate) | workerul, cu motorul și biblioteca de planificare | utilizator neprivilegiat; portul 8081 doar pentru `/health/*`, în rețeaua internă, nepublicat pe gazdă; perioadă de oprire de 120 s |
| `genesis-web` | Node.js 26 (`node:26-slim`), cu ieșirea *standalone* a Next.js | aplicația web | doar în varianta B |
| `genesis-migrator` | imaginea .NET 11 `resolute-chiseled-extra` | aplicația de migrare (`bootstrap`, `migrate`, `init`, `verify`), migrațiile SQL încorporate și crearea schemei cozii de joburi | rulează ca job unic înainte de fiecare deploy; sistem de fișiere doar în citire, fără capabilități suplimentare |

.NET 11 nu are imagini *chiseled* pe Ubuntu 24.04 (*noble*): Microsoft le publică doar pe Ubuntu 26.04 (*resolute*), de aceea API-ul, workerul și migratorul pornesc din `resolute-chiseled-extra`.

Pipeline-ul atașează fiecărei imagini SBOM-ul (CycloneDX, pentru componentele .NET și npm) și atestarea provenienței, o semnează cu identitatea OIDC a fluxului de CI și o scanează înainte de publicare (vezi [Securitate](11-securitate.md#67-dependențele-și-lanțul-de-aprovizionare)).

SBOM-ul este și inventarul licențelor (SRS-LEG-07), așa că nu rămâne doar un artefact de CI cu retenție limitată: la fiecare build pe `main`, jobul `sbom-attest` îl publică drept atestare semnată (`actions/attest`, predicat CycloneDX) legată de *digestul* imaginii, în API-ul de atestări GitHub și în GHCR, lângă imagine. SBOM-ul .NET se atașează imaginilor `genesis-api` și `genesis-worker`, iar cel npm imaginii `genesis-web`. Se verifică și se extrage cu:

```bash
gh attestation verify oci://ghcr.io/mihaigoctavian24/genesis-api@sha256:<digest> \
  --owner mihaigoctavian24 --predicate-type https://cyclonedx.org/bom \
  --format json --jq '.[0].verificationResult.statement.predicate'
```

### 8.3 Verificările pe cererea de integrare

O cerere de integrare se acceptă doar dacă este la zi cu ramura principală, deci verificările au rulat pe rezultatul combinat care ajunge pe ea, și dacă toate verificările automate trec (analiză statică, teste unitare și pe proprietăți, teste de componentă și de integrare pe PostgreSQL și Redis reale, contractul OpenAPI, mutația incrementală), documentul OpenAPI regenerat nu produce diferențe în clientul TypeScript, nicio dependență nouă nu are vulnerabilități critice sau ridicate, bugetele de performanță ale interfeței trec (Lighthouse CI pe ecranele „acasă” și pe editor: LCP ≤ 2,5 s, INP ≤ 200 ms, CLS ≤ 0,1; JavaScript la prima încărcare ≤ 200 KB comprimat pe rută, editorul ≤ 350 KB; N-10), iar mesajul de commit respectă Conventional Commits, cu identificatorul cerinței când este cazul (de exemplu `feat(publishing): publicare serializată (R-17)`). O cerere care adaugă o migrație declară explicit faza ei (`expand` sau `contract`).

### 8.4 Migrațiile și modelul expand → contract

Fiecare migrație lasă schema compatibilă cu versiunea anterioară a aplicației; schimbările incompatibile se descompun pe mai multe *release*-uri.

*Tabelul 12.9 — Modelul expand → contract, pe exemplul redenumirii unei coloane.*

| Release | Faza | Migrația | Aplicația |
|---------|------|----------|-----------|
| N | expand | adaugă coloana nouă (nulabilă), cu sincronizare sau completare în loturi | scrie în ambele coloane, citește din cea veche |
| N + 1 | migrare | completarea finală; coloana nouă devine `NOT NULL` | citește și scrie doar în coloana nouă |
| N + 2 | contract | elimină coloana veche | — |

Reguli suplimentare: o migrație nu ține blocări lungi pe tabelele mari (`commitment`, `session_occurrence`, `audit_event`), deci indexurile se creează cu `CREATE INDEX CONCURRENTLY`, ca pas separat, iar completările se fac în loturi; constrângerile noi pe date existente se adaugă `NOT VALID` și se validează separat; constrângerea de excludere a registrului de angajamente și triggerele forței majore se modifică doar împreună cu un test care rulează pe o bază migrată de la versiunea anterioară, nu doar pe una creată de la zero. O instalare poate rămâne cel mult o versiune minoră în urmă: sărirea peste o versiune cu fază *contract* cere aplicarea celei intermediare.

### 8.5 Oprirea grațioasă a workerului

Un deploy oprește aproape sigur workerul în timpul unei rulări, în perioada de planificare. La semnalul de oprire, workerul nu mai preia joburi noi, fiecare insulă termină generația curentă, iar rularea este marcată `interrupted`; un job periodic de supraveghere o repune în coadă, iar ea este reluată de la zero, cu același instantaneu și același *seed*. Dacă workerul este oprit forțat sau mașina cade, rularea rămasă `running` fără *heartbeat* mai mult de 5 minute este trecută automat în `interrupted`. După cel mult 3 reluări automate, rularea devine `failed`, cu cauza `too_many_interruptions`.

```mermaid
sequenceDiagram
    autonumber
    participant D as Docker / orchestrator
    participant H as Procesul worker
    participant HF as Serverul cozii de joburi
    participant E as Motorul (8 insule)
    participant PG as PostgreSQL
    participant SW as Job de supraveghere
    alt oprire grațioasă (cel mult 90 s)
        D->>H: SIGTERM
        H->>HF: nu mai preia joburi noi
        HF->>E: anulare cooperativă
        E->>E: fiecare insulă termină generația curentă
        E-->>HF: oprire fără rezultat final
        HF->>PG: rularea devine interrupted
        H-->>D: ieșire cu cod 0
    else oprire forțată sau căderea mașinii
        SW->>PG: rulare fără heartbeat peste 5 min devine interrupted
    end
    SW->>PG: interrupted devine queued (sau failed după 3 reluări)
    Note over HF,PG: un nou worker preia jobul, iar actualizarea condiționată garantează o singură execuție
```

*Figura 12.4 — Oprirea grațioasă a workerului la deploy și calea de rezervă la oprirea forțată.*

Valorile de configurare: timpul de oprire al procesului 90 s, perioada de oprire a containerului 120 s (mai mare, ca Docker să nu oprească forțat procesul prematur), *heartbeat* la 5 s, pragul de rulare orfană 5 minute. Reluarea cu același *seed* dă un rezultat identic cu al rulării neîntrerupte doar când criteriul de oprire este numărul de generații; cu buget de timp, rezultatul poate diferi, iar secretariatul vede în istoricul rulării că a fost întreruptă.

## 9. Backup și restaurare

### 9.1 Ținte

*Tabelul 12.10 — Obiectivele de recuperare (cerința N-09).*

| Perioada | RPO | RTO |
|----------|-----|-----|
| În afara perioadelor de planificare și publicare | 24 h | 4 h (în zilele lucrătoare) |
| În perioada de planificare și publicare | 15 min | 4 h |

În perioada de planificare se adaugă PITR, pentru că o zi de lucru pierdută în săptămâna publicării înseamnă ajustări refăcute de mai multe secretariate și notificări deja trimise care nu mai corespund bazei. RTO-ul de 4 ore este realist pentru o bază sub 10 GB și se verifică prin testul lunar de restaurare, care măsoară timpul efectiv.

### 9.2 Ce se salvează

*Tabelul 12.11 — Mecanismele de backup pe variantă.*

| Ce | Varianta A | Varianta B |
|----|-----------|-----------|
| Baza completă (schemele `genesis`, `hangfire`, `auth`) | backupul zilnic al furnizorului; PITR activat în perioadele de planificare | pgBackRest: backup complet săptămânal, diferențial zilnic, arhivare continuă a WAL |
| Copia logică proprie | `pg_dump` zilnic al schemelor `genesis` și `hangfire`, cu rolul proprietar `genesis_migrator`, criptat, în stocarea de obiecte din UE; 30 de copii zilnice și 12 lunare | același job, ca a doua cale, independentă de pgBackRest |
| Conturile furnizorului de identitate | export zilnic al perechilor identificator–email, criptat, alături de copia logică | baza furnizorului de identitate intră în backupul complet |
| Configurația instalării | fișierele de deploy și variabilele nesecrete în repository; secretele în seif | idem |
| Redis, telemetria | nu (date efemere sau cu retenție limitată) | nu |
| Imaginile | păstrate în registru pentru toate *release*-urile | idem, plus oglinda din registrul universității |

Copia logică proprie din varianta A există pentru că backupul furnizorului este legat de proiectul acestuia: o ștergere accidentală a proiectului, o problemă de facturare sau mutarea în varianta B cer o copie pe care universitatea o controlează. Ea rulează cu rolul proprietar, pentru că `pg_dump` dezactivează politicile RLS și eșuează pentru un rol supus lor; rolurile aplicației nu o pot face. La o restaurare într-un alt furnizor de identitate, conturile primesc alți identificatori, deci utilizatorii aplicației se remapează după emailul verificat, cu exportul de mai sus, înainte de redeschiderea accesului. Toate copiile sunt criptate înainte de a părăsi mașina care le produce, iar cheile sunt păstrate separat de backupuri.

### 9.3 Procedura de restaurare și testul lunar

Restaurarea nu este considerată funcțională până nu este exersată. Procedura din Figura 12.5 se folosește identic în testul lunar și într-o restaurare reală; diferă doar destinația.

```mermaid
flowchart TD
    S((" ")) --> SEL["Alege punctul de restaurare<br/>test: cel mai recent backup<br/>incident: momentul dinaintea problemei"]
    SEL --> ENV["Creează un mediu țintă izolat<br/>fără acces din producție"]
    ENV --> M2{" "}
    M2 --> RST["Restaurează<br/>A: backupul furnizorului, PITR sau copia logică<br/>B: pgBackRest la un moment dat"]
    RST --> MIG{"Versiunea schemei<br/>= versiunea aplicației?"}
    MIG -- Nu --> RUNM["Rulează migratorul versiunii curente"]
    MIG -- Da --> M1{" "}
    RUNM --> M1
    M1 --> VER["Verificări de integritate<br/>rânduri pe tabelele cheie,<br/>zero suprapuneri active în commitment,<br/>o singură versiune publicată per orar,<br/>constrângerile și triggerele prezente"]
    VER --> OKV{"Verificările trec?"}
    OKV -- Nu --> PREV["Punctul de restaurare anterior<br/>și deschiderea unui incident"]
    PREV --> M2
    OKV -- Da --> APP["Pornește api și worker pe baza restaurată<br/>cu outboxul de email suspendat"]
    APP --> SMK["Test de fum: autentificare, orar publicat,<br/>o rulare scurtă, un what-if"]
    SMK --> DEC{"Test sau incident?"}
    DEC -- Test --> REP["Raport: durata pașilor, RTO măsurat<br/>distrugerea mediului"]
    DEC -- Incident --> SW["Comutarea traficului pe baza restaurată<br/>reactivarea outboxului după revizie"]
    SW --> COM["Comunicarea ferestrei de date pierdute"]
    REP --> F(((" ")))
    COM --> F
```

*Figura 12.5 — Procedura de restaurare, comună testului lunar și restaurării reale. Romburile fără etichetă unesc ramurile.*

Două detalii sunt specifice domeniului. **Outboxul de email se suspendă** la pornirea pe o bază restaurată: mesajele din el ar putea anunța modificări care, după restaurare, nu mai există sau au fost deja trimise; ele se revizuiesc înainte de reactivare. **Registrul de angajamente se verifică explicit**, printr-o interogare de suprapuneri active, nu doar prin încrederea că constrângerea de excludere există: o restaurare parțială sau una de schemă fără constrângeri ar trece altfel neobservată.

Testul lunar este o procedură planificată (prima zi de luni a fiecărei luni), executată de administratorul IT, cu raport salvat. Un test eșuat sau neefectuat de peste 30 de zile blochează *release*-urile.

### 9.4 Scenariile de dezastru

*Tabelul 12.12 — Scenariile de dezastru și răspunsul.*

| Scenariu | Efect | Răspuns | Timp țintă |
|----------|-------|---------|-----------|
| Pierderea nodului sau a serverului aplicației | API indisponibil; datele intacte | mașină nouă din șablon, aceleași *digest*-uri, DNS sau IP flotant mutat | 1–2 h |
| Pierderea nodului de calcul | rulările se opresc; restul funcționează | rulările rămase trec în `interrupted`; mașină nouă sau worker temporar pe nodul aplicației, cu fire reduse | 1 h pentru un worker temporar |
| Corupere logică a datelor | date greșite, eventual propagate în notificări | oprirea scrierilor (modul doar-citire), PITR într-un mediu izolat, comparare, restaurare selectivă sau completă | 4 h |
| Indisponibilitatea furnizorului bazei de date (A) | aplicația indisponibilă | așteptarea furnizorului, dacă estimarea este sub RTO; altfel restaurare din copia logică pe un PostgreSQL temporar | 4 h |
| Compromiterea unor credențiale | risc de acces neautorizat | rotirea tuturor secretelor, invalidarea sesiunilor, analiza auditului și a jurnalelor, notificarea DPO în termenul legal, dacă este cazul | începerea răspunsului în 1 h |
| Pierderea regiunii furnizorului cloud | aplicația indisponibilă | restaurare în varianta B, pe infrastructura universității, din copia logică și imaginile din registru | 1–2 zile lucrătoare |

În toate scenariile, prima decizie este a responsabilului IT împreună cu SG: dacă incidentul cade în săptămâna publicării, SG poate amâna termenul de publicare, ceea ce reduce presiunea asupra RTO și riscul unei restaurări grăbite.

## 10. Observabilitate

### 10.1 Telemetria

API-ul și workerul sunt instrumentate cu OpenTelemetry pentru trasări, metrici și jurnale; jurnalele structurate sunt produse de Serilog și exportate tot prin OpenTelemetry. Procesele trimit telemetria prin OTLP spre un colector, care elimină tokenurile din adrese (inclusiv cel al conexiunii de timp real), anonimizează ultimul octet al adreselor IP, nu primește niciodată corpul cererilor și aplică eșantionarea. În varianta A, stocarea și vizualizarea sunt un serviciu administrat din UE; în varianta B, containere proprii (Prometheus, Loki, Tempo, Grafana) sau, minimal, Seq. Aplicația nu depinde de furnizor: schimbarea lui înseamnă doar altă configurare a colectorului. Jurnalele se păstrează 30 de zile, trasările 14. Aplicația web trimite pe același drum valorile reale de performanță măsurate în browserele utilizatorilor (LCP, INP, CLS, colectate cu `web-vitals`), comparate cu bugetele din N-10.

```mermaid
flowchart LR
    API["api"] -- "OTLP" --> OTC["Colector<br/>eliminarea tokenurilor,<br/>pseudonimizarea IP, eșantionare"]
    WRK["worker"] -- "OTLP" --> OTC
    WEB["web"] -- "OTLP" --> OTC
    OTC --> MET[("Metrici")]
    OTC --> LOG[("Jurnale · 30 de zile")]
    OTC --> TRC[("Trasări · 14 zile")]
    PGX["Exportatorul PostgreSQL"] --> MET
    HC["Sonde externe<br/>/health/live, /health/ready"] --> GRA
    MET --> GRA["Tablouri de bord și alerte"]
    LOG --> GRA
    TRC --> GRA
    GRA -- "email, chat IT" --> NOT["Canale de alertă"]
```

*Figura 12.6 — Drumul telemetriei de la procese la tablouri de bord și alerte.*

**Corelarea.** Fiecare cerere HTTP primește un `correlation_id` (preluat din antetul W3C `traceparent` sau generat), propagat în jurnale, în parametrii jobului de fundal, în mesajele publicate în Redis și în evenimentele SignalR. De la apăsarea butonului „Generează” până la evenimentul de încheiere a rulării se poate urmări un singur fir, chiar dacă trece prin trei procese și două cozi. Identificatorul apare și în răspunsurile de eroare, ca utilizatorul să-l poată transmite la raportarea unei probleme.

### 10.2 Metricile de produs

Pe lângă metricile standard (cereri, latențe, erori, conexiuni, memorie, colectorul de memorie, fire), aplicația publică metrici proprii, cu prefixul `genesis.`:

*Tabelul 12.13 — Metricile de produs.*

| Metrică | Tip | Ce arată |
|---------|-----|----------|
| `genesis.run.duration` | histogramă (s), pe facultate, mod și rezultat | durata rulărilor (N-01) |
| `genesis.run.generations_per_second` | histogramă | viteza motorului; o scădere indică o regresie sau o mașină supraîncărcată |
| `genesis.run.final_hard`, `genesis.run.final_soft` | histograme | calitatea rezultatelor în producție |
| `genesis.run.queue_wait` | histogramă (s) | timpul petrecut în coadă |
| `genesis.whatif.duration` | histogramă (ms), pe operație | latența *what-if* (N-02) |
| `genesis.publish.duration` | histogramă (s) | durata publicării (N-03) |
| `genesis.conflicts.open` | indicator, pe facultate și origine | conflictele deschise |
| `genesis.thread.resolution_time` | histogramă (h) | timpul de rezolvare a unui *thread* de conflict |
| `genesis.overrides.active` | indicator | forțele majore active în semestru |
| `genesis.email.outbox.pending`, `genesis.email.failed` | indicator / contor | starea livrării emailurilor |
| `genesis.backup.last_success_age` | indicator (h), pe tip | vechimea ultimului backup reușit |

### 10.3 Verificările de sănătate

API-ul expune două puncte de verificare (*health checks*), folosite de proxy, de sondele externe și de testul de fum din pipeline:

- `/health/live` — procesul rulează și răspunde; nu verifică dependențele, ca o problemă a bazei să nu ducă la reporniri inutile ale API-ului;
- `/health/ready` — PostgreSQL (o interogare simplă cu rolul aplicației), Redis, JWKS (cheile sunt în cache și au fost reîmprospătate în ultima oră) și furnizorul de email (doar ca stare *degradată*: emailurile se acumulează în outbox, iar aplicația rămâne utilizabilă).

Workerul nu are porturi; starea lui se vede din *heartbeat*-urile rulărilor și din serverele înregistrate în coada de joburi.

### 10.4 Alertele

*Tabelul 12.14 — Alertele și pragurile lor.*

| Alertă | Condiție | Severitate |
|--------|----------|:----------:|
| Rulare blocată | rulare `running` fără progres mai mult de 15 min | critică |
| Worker absent | niciun server pe coada `generation` mai mult de 5 min, în perioada de planificare | critică |
| Rulare eșuată | o rulare nouă încheiată cu eșec (excepție sau prea multe întreruperi) | critică |
| Coada `generation` plină | mai mult de 2 × capacitatea de procesare în așteptare, timp de 10 min | avertisment |
| Erori de email | peste 5 % eșecuri în 15 min, outbox cu peste 200 de mesaje mai vechi de 10 min sau orice adresă respinsă definitiv | avertisment |
| Backup eșuat | ultimul backup reușit mai vechi de 26 h sau arhivarea WAL întârziată peste 10 min (varianta B) | critică |
| Erori API | rata răspunsurilor 5xx peste 1 % timp de 5 min | critică |
| *What-if* lent | p95 peste 300 ms timp de 15 min | avertisment |
| Publicare lentă | p95 peste 5 s pe ultimele 10 publicări | avertisment |
| Conexiuni la bază | peste 80 % din bugetul din Tabelul 12.7, timp de 10 min | avertisment |
| Disc | peste 80 % pe orice volum | avertisment |
| Certificat TLS | expiră în mai puțin de 14 zile | avertisment |
| JWKS | reîmprospătare eșuată mai mult de o oră | critică |
| Sondă externă | `/health/ready` eșuat la 3 verificări consecutive | critică |

Alertele critice ajung prin email și pe canalul de chat al departamentului IT; avertismentele, doar prin email, grupate. În afara perioadelor de planificare, alertele legate de rulări coboară la avertisment. Alerta „Rulare eșuată” stă în spatele mesajului „Administratorul a fost anunțat”, pe care secretariatul îl vede la o rulare eșuată.

### 10.5 Tablourile de bord

Patru tablouri de bord, versionate ca fișiere în repository:

1. **Operare** — disponibilitatea, rata de erori și latențele API, conexiunile la bază, memoria și CPU pe noduri, starea Redis, vechimea backupurilor.
2. **Planificare** — stadiul fiecărei facultăți (faza, rulări, versiuni publicate), conflictele deschise pe facultate, timpul de rezolvare a *threadurilor*, forțele majore active; SG îl poate urmări împreună cu IT-ul în perioada de publicare.
3. **Motor** — durata rulărilor, generații pe secundă, calitatea finală, timpul în coadă, latențele *what-if*.
4. **Email și notificări** — outboxul, eșecurile pe șablon, respingerile și reclamațiile.

Instalările nu trimit telemetrie una alteia și nici proiectului: fiecare universitate își operează propria observabilitate, iar datele ei rămân la ea.

## 11. Operarea

### 11.1 Obiectivele de nivel de serviciu

Disponibilitatea contează diferit în cursul anului: în săptămânile de planificare și publicare, o oră de indisponibilitate blochează mai multe secretariate; în restul semestrului, utilizatorii principali sunt profesorii și studenții, iar orarul rămâne vizibil și din fluxurile ICS sincronizate în calendarele personale.

*Tabelul 12.15 — Obiectivele de nivel de serviciu.*

| Indicator | În perioada de planificare | În restul semestrului | Măsurare |
|-----------|---------------------------|----------------------|----------|
| Disponibilitatea | 99,5 % lunar, fără ferestrele de mentenanță anunțate | 99 % | sonda externă pe `/health/ready` |
| Latența citirilor (orare, liste) | p95 ≤ 500 ms | p95 ≤ 800 ms | durata cererilor HTTP |
| *What-if* | p95 ≤ 300 ms (N-02) | idem | `genesis.whatif.duration` |
| Durata generării | p95 ≤ 5 min pentru o facultate medie (N-01) | p95 ≤ 15 min (worker redus) | `genesis.run.duration` |
| Timpul în coadă al rulărilor | p95 ≤ 10 min | — | `genesis.run.queue_wait` |
| Publicarea | p95 ≤ 5 s (N-03) | idem | `genesis.publish.duration` |
| Livrarea emailurilor imediate | 95 % predate furnizorului în cel mult 5 min | idem | outboxul |

Bugetul de erori al disponibilității în perioada de planificare (0,5 % dintr-o lună, aproximativ 3,6 ore, adică circa 50 de minute pe săptămână) se urmărește pe tabloul de bord de operare, cu accent pe intervalul 08:00–20:00 al zilelor lucrătoare. Dacă bugetul săptămânii este consumat, deploy-urile care nu sunt corecții se suspendă până la sfârșitul perioadei.

### 11.2 Procedurile de operare

Fiecare procedură are un declanșator, pașii esențiali, verificarea și calea de revenire.

*Tabelul 12.16 — Procedurile de operare.*

| Procedură | Declanșator | Pași esențiali | Verificare | Revenire |
|-----------|-------------|----------------|------------|----------|
| Deschiderea semestrului | cu 6–8 săptămâni înaintea semestrului, la cererea SG | aplicarea actualizărilor cu cel puțin 2 săptămâni înaintea fazei de generare; SG configurează semestrul (săptămâni, perioade de predare, zile libere, faze); verificarea importurilor pe preproducție, apoi în producție; invitațiile utilizatorilor noi; planificarea ferestrelor de deploy | verificarea datelor fiecărei facultăți fără erori de calendar; testul de restaurare al lunii reușit | structura semestrului este editabilă până la prima publicare; după aceea API-ul o refuză (`409 calendar.semester.has_published_timetables`), iar zilele libere și datele fazelor rămân editabile |
| Perioada de planificare | începutul fazei de generare | nodul de calcul pe 8 vCPU dedicate și nodul aplicației pe vCPU dedicate (A); activarea PITR; severitate ridicată pentru alertele de rulare; înghețarea deploy-urilor de funcționalitate; urmărirea zilnică a tabloului de planificare cu SG | o rulare de fum pe setul mic; `DOTNET_PROCESSOR_COUNT` corespunde vCPU-urilor | mașina anterioară se păstrează oprită o săptămână |
| Rulare blocată sau worker absent | alertele respective | verificarea serverului cozii `generation`; jurnalele după identificatorul rulării; dacă procesul este blocat, descărcarea instantaneului și repornirea workerului, iar rularea se repune automat în coadă; administratorul nu anulează rulări (anularea aparține SF) | rularea reluată progresează; nu există două execuții ale aceleiași rulări | SF lucrează pe versiunea anterioară; orarul publicat nu este afectat |
| Coada `generation` plină | alerta de coadă | identificarea facultăților în așteptare; o a doua instanță temporară de worker sau `WorkerCount` = 2 cu fire înjumătățite; comunicarea estimării către SG | timpul în coadă revine sub prag | instanța suplimentară se oprește grațios |
| Eșecul emailurilor | alerta de email | starea furnizorului și răspunsurile din outbox; la credențiale greșite, rotirea cheii; la respingeri masive, verificarea SPF, DKIM, DMARC și a adreselor importate; outboxul reia singur trimiterea | outboxul se golește; un email de test ajunge | notificările din aplicație funcționează independent |
| Rotirea cheilor și parolelor | calendarul de rotație, plecarea unui administrator, suspiciune de compromitere | valoarea nouă în seif; pentru parolele bazei, parolă nouă pe rol, actualizarea secretului, repornirea proceselor, invalidarea parolei vechi; pentru cheia tokenurilor de acțiune, cheie nouă activă, cea veche doar pentru validare 7 zile | verificările de sănătate trec; un email de test cu acțiune funcționează; operația apare în audit | valoarea veche rămâne validă până la confirmarea celei noi (cu excepția compromiterii) |
| Patch de securitate în 72 de ore | aviz critic sau ridicat pentru Next.js, React, .NET, Npgsql, PostgreSQL, Redis sau imaginile de bază | evaluarea expunerii în ziua avizului (SBOM-ul ajută); cererea de integrare cu actualizarea; suita completă de teste și testele end-to-end pe preproducție; *release* de corecție cu aprobare manuală, chiar în perioada de înghețare | scanările nu mai raportează vulnerabilitatea; testul de fum în producție | imaginile anterioare, doar dacă actualizarea introduce o regresie mai gravă decât vulnerabilitatea |
| Arhivarea semestrului | sfârșitul semestrului, la cererea SG | backup logic dedicat, păstrat separat; SG exportă rapoartele (ocuparea sălilor, forțele majore, reprogramările) și arhivează: ce era deschis se închide, orarele devin doar pentru citire, instantaneele rulărilor fără versiuni publicate se programează pentru ștergere la 90 de zile; verificarea dimensiunii bazei | scrierile pe semestrul arhivat sunt refuzate; rapoartele sunt complete | arhivarea este definitivă în aplicație; refacerea se face doar de administrator, prin restaurarea backupului dedicat |
| Datele unui cont dezactivat | cererea DPO | exportul datelor (job asincron) sau anonimizarea contului, cu referința cererii ca motiv | operația apare în audit, cu motivul | exportul se poate repeta; anonimizarea este definitivă |

### 11.3 Ferestrele de schimbare

Calendarul universitar dictează când se poate face un deploy:

| Perioada | Ce este permis |
|----------|----------------|
| Fazele de pregătire | deploy-uri obișnuite, în zilele lucrătoare |
| Fazele de cuplaje, generare și publicare | doar corecții și patch-uri de securitate, în afara intervalului 08:00–20:00, anunțate SG cu o zi înainte (cu excepția patch-urilor de securitate urgente) |
| Prima săptămână a semestrului | înghețare completă, cu excepția corecțiilor critice |
| Exploatarea semestrului | deploy-uri obișnuite, seara |

### 11.4 Actualizările

Toate instalările se actualizează din același tag de *release*. Notele de *release* separă clar modificările de schemă (cu faza lor), variabilele noi (cu valoarea implicită), acțiunile manuale (rare, marcate explicit) și patch-urile de securitate. Pașii unei actualizări în producție sunt: citirea notelor; verificarea ferestrei de schimbare; verificarea backupului (mai nou de 24 de ore) și o copie logică; rularea migratorului (faza *expand*); actualizarea `api`, apoi a `worker` (oprit grațios), apoi a `web`; monitorizarea timp de 30 de minute a erorilor, a latenței și a rulărilor; revenirea la imaginile anterioare dacă indicatorii ies din prag, fără a atinge schema.

În varianta A, pipeline-ul execută acești pași după aprobarea manuală. În varianta B, administratorul îi execută; forma comenzilor este:

```bash
# (planificat) actualizarea în varianta B
export GENESIS_VERSION=<vX.Y.Z>
docker compose -f compose/app.yml --env-file .env pull
docker compose -f compose/app.yml --env-file .env run --rm migrator
docker compose -f compose/app.yml --env-file .env up -d api web
docker compose -f compose/worker.yml --env-file .env pull
docker compose -f compose/worker.yml --env-file .env up -d worker
curl -fsS https://api.<domeniu>/health/ready
```

### 11.5 Depanarea

*Tabelul 12.17 — Simptome frecvente, cauze și rezolvări.*

| Simptom | Cauza probabilă | Rezolvare |
|---------|-----------------|-----------|
| Toate cererile API răspund 401 | emitentul sau audiența greșite; JWKS inaccesibil | verificarea `Auth__Authority`, `Auth__Audience`, `Auth__JwksUrl` și a alertei JWKS |
| Utilizatorii văd mesajul că nu au încă acces | lipsa invitației (personal), email neverificat de furnizor sau adresă din afara domeniilor permise | trimiterea invitației; verificarea domeniilor de email din setări și a *hook*-ului de autentificare |
| Un cont autentificat primește brusc 403 `identity.not_provisioned` | contul a fost suspendat sau dezactivat, ori emailul din token nu mai corespunde celui al contului | starea contului în lista de utilizatori; reactivarea unui cont suspendat (un cont dezactivat rămâne dezactivat) sau corectarea adresei de către administrator |
| Hook-ul refuză orice înscriere (503 în jurnalul furnizorului) | `Auth__HookSecret` lipsește din API sau diferă de secretul din furnizor | același secret în ambele locuri (`configure-auth.sh --check`) |
| Invitațiile au adresa de autentificare greșită | `Web__BaseUrl` nesetat | adresa publică a aplicației web în `Web__BaseUrl` |
| Studenții nu își văd orarul după înscriere | contul nu e încă legat de o grupă | legarea de grupă de către secretariatul facultății, manual sau din importul grupelor |
| Erori de tip *prepared statement* sau joburi blocate | conexiune prin *transaction mode* | *session mode* sau conexiune directă |
| Generările durează mult mai mult decât de obicei | vCPU partajate; `DOTNET_PROCESSOR_COUNT` greșit; colectorul *Server* activat | verificarea tipului mașinii și a variabilelor workerului |
| Rularea rămâne în coadă | worker oprit sau absent din coada de joburi | procedura „Rulare blocată sau worker absent”; jurnalele și conexiunea workerului |
| Rularea devine eșuată cu `too_many_interruptions` | workerul a căzut sau a fost oprit forțat de mai mult de 3 ori în aceeași rulare | jurnalele, memoria și repornirile workerului; după remediere, secretariatul repornește rularea |
| Progresul nu apare în timp real, dar rularea se termină | Redis indisponibil sau conexiunea de timp real blocată | verificarea Redis; ecranul trece singur pe reîmprospătare periodică |
| Emailurile nu ajung sau ajung în spam | domeniu neverificat, SPF/DKIM/DMARC incomplete, cheie expirată | procedura „Eșecul emailurilor”; înregistrările DNS |
| Linkurile din emailuri duc la o adresă greșită | `App__PublicBaseUrl` greșit | corectarea variabilei și repornirea API-ului |
| Erori CORS în aplicația web | `Cors__AllowedOrigins` nu conține originea web | adăugarea originii exacte (schemă și domeniu) |
| Alerta de conexiuni la bază | scurgere de conexiuni sau pool supradimensionat | activitatea bazei grupată după numele aplicației; comparația cu Tabelul 12.7 |
| Disc aproape plin | date de rulare vechi, jurnale | arhivarea semestrelor încheiate; extinderea volumului |
| Migratorul eșuează la deploy | migrație incompatibilă sau versiune sărită | nu se pornește versiunea nouă; se aplică *release*-urile intermediare; restaurare doar dacă schema a rămas într-o stare parțială |

Pentru orice problemă raportată de un utilizator se cere identificatorul de corelare afișat sub mesajul de eroare: el leagă cererea de jurnalele, trasările și joburile implicate.

### 11.6 Scoaterea din funcțiune

Scoaterea din funcțiune a unei instalări urmează pașii: stabilirea, împreună cu SG și cu DPO, a ce se păstrează și cât timp; arhivarea semestrelor active și exportul rapoartelor finale; o copie logică finală, criptată, verificată printr-o restaurare de test; oprirea scrierilor și apoi a `web`, `api` și `worker` (fluxurile ICS încetează odată cu API-ul); revocarea integrărilor (aplicația OAuth, cheia furnizorului de email, accesul la registru); ștergerea resurselor și a înregistrărilor DNS; distrugerea secretelor și închiderea acordurilor de prelucrare.

## 12. De la o universitate la mai multe

Pentru ca o instalare nouă să rămână ieftină, tot ce ține de ea este standardizat: șablonul de deploy (fișierele Compose, fișierul de variabile documentat, configurația proxy-ului, a observabilității și a backupului, lista de verificare a instalării) și utilitarul de inițializare. Configurația specifică stă în baza de date. Toate instalările se actualizează din același tag de *release*; o instalare poate rămâne cel mult o versiune minoră în urmă.

## 13. Capacitate și costuri

### 13.1 Capacitatea

*Tabelul 12.18 — Estimarea creșterii datelor pentru o universitate medie.*

| Date | Pe semestru | După 4 ani (8 semestre) | Observații |
|------|-------------|-------------------------|------------|
| `commitment` | 100 000–250 000 de rânduri | ≈ 1 GB | partiționabil pe semestru, la nevoie |
| `session_occurrence` | 30 000–70 000 de rânduri | ≈ 0,3 GB | |
| `placement` (toate versiunile) | 300 000–600 000 de rânduri | ≈ 1,5 GB | versiunile abandonate mai vechi de un semestru se pot elimina |
| Instantaneele de generare | 300–800 de rulări × 0,2–1 MB comprimat | ≈ 2–4 GB fără curățare | se păstrează doar cele ale rulărilor cu versiuni publicate sau înlocuite |
| `audit_event` | 200 000–500 000 de rânduri | ≈ 2 GB | se păstrează (N-05); partiționare pe an |
| Coada de joburi | sub 100 MB | constant | joburile reușite expiră după 7 zile |
| **Total** | | **≈ 6–9 GB** | o singură instanță PostgreSQL |

Singura resursă critică este nodul de calcul: cu 1–2 rulări concurente și cel mult 5 minute pe rulare, o mașină cu 8 vCPU servește 12–24 de rulări pe oră, suficient pentru 5–10 facultăți care generează în aceeași zi. API-ul și baza de date au rezervă mare la volumele estimate; testul de anduranță la de două ori volumele estimate marchează limita verificată.

### 13.2 Costurile estimate

Costurile de mai jos sunt **estimări orientative** la sfârșitul anului 2026, pe baza listelor publice de prețuri ale furnizorilor, fără TVA, în euro; se reconfirmă la achiziție. Structura lor contează mai mult decât cifra exactă.

*Tabelul 12.19 — Costul lunar estimat al variantei A.*

| Componentă | În afara planificării (€/lună) | În perioada de planificare (€/lună) |
|------------|:------------------------------:|:-----------------------------------:|
| Găzduirea aplicației web (plan profesional, un membru) | 20 | 20 |
| Nodul aplicației | 10–20 (vCPU partajate) | 30–40 (vCPU dedicate) |
| Nodul de calcul | 15–25 (mașină mai mică sau pornită la cerere) | 60–75 |
| Baza de date și autentificarea (plan profesional) | 25–40 | 25–40 |
| PITR (7 zile) | — | 90–100 |
| Stocarea de obiecte pentru backup | 5–10 | 5–10 |
| Email | 0–20 | 20 |
| Observabilitate | 0–20 | 0–20 |
| Domeniu, diverse | 5 | 5 |
| **Total** | **≈ 80–160** | **≈ 255–330** |

Cu două perioade de planificare pe an, de aproximativ 6 săptămâni fiecare, costul anual al variantei A este de ordinul a 1 500–2 500 €. Elementul cel mai scump în perioada de planificare este PITR-ul; dacă universitatea acceptă un RPO de 24 de ore și în această perioadă, costul scade la nivelul nodului de calcul. În varianta B, serverele nu au cost direct dacă rulează pe infrastructura existentă (altfel, un server de calcul cu 8–16 nuclee se amortizează în ordinul a 50–100 €/lună pe 5 ani), la care se adaugă stocarea de backup în afara locației și, mai ales, cele 8–12 ore lunare de administrare.
