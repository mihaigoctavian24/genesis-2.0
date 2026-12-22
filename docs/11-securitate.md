# 11. Securitate

Capitolul descrie cum protejează GENESIS 2.0 identitatea utilizatorilor, orarele facultăților și datele personale. Prezintă modelul de amenințări din care decurg măsurile, autentificarea, rolurile și matricea de permisiuni, autorizarea în API și apărarea în adâncime din baza de date, securitatea aplicației web și a API-ului, gestiunea secretelor, protecția datelor personale potrivit GDPR și jurnalul de audit. Capitolul se adresează celor care evaluează sau extind platforma și administratorilor care o instalează; arhitectura generală pe care o presupune este descrisă în [Arhitectura](04-arhitectura.md), registrul de angajamente în [Modelul de date](05-modelul-de-date.md), iar fluxurile de conflict și publicare în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

> **Stadiu:** măsurile sunt proiectate complet și decurg din modelul de amenințări de mai jos. Verificarea lor pe implementare (testele automate de autorizare, testele politicilor din baza de date, scanările dinamice și testul de penetrare dinaintea pilotului) se face odată cu codul, iar rezultatele se adaugă atunci.

Abrevieri folosite: SG — secretariatul general; SF — secretariatul unei facultăți; JWT — *JSON Web Token*; JWKS — *JSON Web Key Set*, setul de chei publice al furnizorului de identitate; RLS — *Row Level Security*, politicile de acces pe rânduri din PostgreSQL; SSO — autentificarea unică instituțională (*single sign-on*); MFA — autentificarea multifactor; OIDC — *OpenID Connect*; CSP — *Content Security Policy*, politica de securitate a conținutului; XSS — *cross-site scripting*; BFF — *backend for frontend*; DPO — responsabilul cu protecția datelor; DPIA — evaluarea impactului asupra protecției datelor.

## 1. Obiective și principii

### 1.1 Ce se protejează

GENESIS 2.0 este o platformă *single-tenant*: o instalare servește o singură universitate, cu toate facultățile ei. Facultățile sunt autonome — fiecare își construiește și își publică propriul orar —, dar folosesc resurse comune: săli, profesori care predau la mai multe facultăți, grupe implicate în cuplaje. De aici rezultă șase obiective de securitate, dintre care primele două sunt specifice problemei:

| Obiectiv | Ce înseamnă | Cerințe legate |
|----------|-------------|----------------|
| Integritatea ocupării | nicio sală, niciun profesor și nicio grupă-frunză nu pot fi rezervate de două ori fără o forță majoră aprobată, indiferent de erori de program sau de concurență | N-04 |
| Separarea facultăților | o facultate nu poate modifica orarul alteia și nu îi vede versiunile de lucru (*draft*) | R-22 |
| Responsabilitatea deciziilor | se poate stabili oricând cine a mutat ce, cine a aprobat o forță majoră și de ce | N-05 |
| Confidențialitatea datelor personale | se prelucrează doar datele necesare orarului, în UE, cu retenții definite | N-06 |
| Disponibilitatea în perioadele de planificare | platforma rămâne utilizabilă în săptămânile în care secretariatele generează și publică | N-09 |
| Integritatea voturilor din email | un vot exprimat dintr-un link primit pe email nu poate fi falsificat sau refolosit | R-16 |

Activele critice sunt registrul de angajamente (tabela `commitment`, singura sursă a ocupării efective a resurselor), orarele publicate, deciziile formale (voturi, forțe majore, decizii SG), conturile cu roluri și datele personale ale profesorilor și studenților. Șapte funcții concentrează riscul de business și primesc măsuri suplimentare: publicarea, deciziile de forță majoră, aplicarea unei propuneri acceptate, votul, rezervarea unei săli de către SG, atribuirea rolurilor și accesul la instantaneele (*snapshoturile*) rulărilor de generare.

### 1.2 Principii

1. **Browserul nu accesează niciodată baza de date direct.** Toate citirile și scrierile trec prin API; aplicația web nu are nicio cale proprie spre date.
2. **Autorizarea are un singur loc principal — API-ul — și un strat secundar independent în baza de date.** O eroare de autorizare în API nu poate scrie în orarul altei facultăți.
3. **Invarianții critici nu depind de corectitudinea codului.** Garanția împotriva dublei rezervări este impusă de baza de date, prin constrângerea de excludere și prin serializarea scrierilor pe semestru.
4. **Refuzul este implicit** (*fail closed*): un endpoint fără regulă de acces, o tranzacție fără context de facultate sau o gardă care nu găsește datele de care depinde refuză operația, nu o permite.
5. **Privilegiul minim** pentru procese, roluri de bază de date, chei de API și utilizatori.
6. **Minimizarea datelor** este o proprietate a proiectării, nu doar o politică: niciun orar fără cont, instantanee fără date personale, niciun orar public al unei persoane.

## 2. Modelul de amenințări

### 2.1 Metoda

Modelul urmează cele patru întrebări ale lui Shostack: ce construim, ce poate merge prost, ce facem în privința asta și dacă am lucrat bine [Shostack, 2014]. Sistemul se descrie printr-o diagramă a fluxurilor de date cu granițele de încredere, iar fiecare element se analizează cu STRIDE, care împarte amenințările în șase categorii, fiecare opusă unei proprietăți de securitate:

| Categorie STRIDE | Amenințarea | Proprietatea apărată |
|------------------|-------------|----------------------|
| *Spoofing* | falsificarea identității | autentificarea |
| *Tampering* | alterarea datelor sau a codului | integritatea |
| *Repudiation* | negarea unei acțiuni | non-repudierea |
| *Information disclosure* | divulgarea informațiilor | confidențialitatea |
| *Denial of service* | indisponibilitatea | disponibilitatea |
| *Elevation of privilege* | escaladarea privilegiilor | autorizarea |

Categoriile se aplică după tipul elementului: procesele sunt expuse tuturor celor șase; depozitele de date alterării, divulgării și indisponibilității (jurnalele și negării); fluxurile de date alterării, divulgării și indisponibilității; entitățile externe falsificării și negării.

Riscul se estimează ca produsul $R = P \times I$ dintre probabilitate și impact, fiecare pe o scară de la 1 la 3. Probabilitatea 3 înseamnă „ușor de încercat de oricine are acces la rețea sau la un cont obișnuit”; impactul 3 înseamnă afectarea orarului universității, a garanției împotriva dublei rezervări, a datelor personale în masă sau a deciziilor formale. Riscul este scăzut pentru $R \le 2$, mediu pentru $R \in \{3, 4\}$ și ridicat pentru $R \ge 6$. Pentru fiecare amenințare se estimează și riscul rezidual, după aplicarea măsurilor.

### 2.2 Modelul sistemului și granițele de încredere

Figura 11.1 prezintă diagrama fluxurilor de date pentru varianta de găzduire în cloud administrat din UE (descrisă în [Instalare și operare](12-instalare-si-operare.md)), cu *workerul* de generare rulând opțional în rețeaua universității.

```mermaid
flowchart LR
    subgraph G1["Dispozitivul utilizatorului"]
        U["Utilizator<br/>browser"]
    end
    subgraph G7["Servicii personale ale utilizatorului"]
        MAILC["Client email"]
        CALC["Client calendar"]
    end
    subgraph G2["Găzduirea aplicației web (UE)"]
        WEB(("Next.js"))
    end
    subgraph G3["Nodurile aplicației (UE) · rețea internă"]
        API(("API + hub<br/>SignalR"))
        WRK(("Worker GA"))
        ADM(("Tabloul de bord<br/>al cozii de joburi"))
        RED[("Redis")]
    end
    subgraph G4["Baza de date și identitatea (UE)"]
        PG[("PostgreSQL<br/>schema genesis")]
        AUTH(("Supabase Auth"))
    end
    subgraph G5["Furnizorul de email"]
        RS(("Resend"))
    end
    subgraph G6["Rețeaua universității"]
        WX(("Worker extern"))
    end

    U -- "HTTPS: pagini, cookie de sesiune" --> WEB
    U -- "credențiale, cod PKCE" --> AUTH
    AUTH -- "redirect cu cod PKCE" --> WEB
    U -- "HTTPS + Bearer JWT: REST, SignalR" --> API
    WEB -- "HTTPS + Bearer JWT" --> API
    AUTH -- "JWKS (chei publice)" --> API
    API -- "SQL/TLS ca genesis_api" --> PG
    WRK -- "SQL/TLS ca genesis_worker" --> PG
    WX -- "SQL/TLS prin tunel" --> PG
    WRK -- "progres" --> RED
    WX -- "TLS: progres" --> RED
    API -- "anulare, cache roluri" --> RED
    API -- "HTTPS + cheie API: email" --> RS
    RS -- "webhook semnat" --> API
    RS -- "SMTP: notificări, linkuri de acțiune" --> MAILC
    MAILC -- "link cu token de acțiune" --> WEB
    CALC -- "HTTPS: flux ICS cu token secret" --> API
    U -- "HTTPS: doar administrator" --> ADM
    ADM -- "SQL/TLS" --> PG
```

*Figura 11.1 — Diagrama fluxurilor de date folosită în analiza STRIDE. Cilindrii sunt depozite de date, cercurile procese, chenarele granițe de încredere. Pipeline-ul de livrare și backupurile se analizează separat.*

Patru traversări concentrează riscul:

- **Internetul** (dinspre dispozitivul utilizatorului spre aplicația web și API): orice cerere poate fi falsificată, deci API-ul nu se bazează, pentru autorizare, pe nimic din ce face browserul sau aplicația Next.js.
- **Baza de date administrată de un terț**: API-ul și workerul se conectează cu roluri dedicate și cu verificarea completă a certificatului TLS.
- **Workerul extern**: traversează rețeaua publică și este procesul cel mai expus dintre cele care scriu în bază; el primește doar instantanee fără date personale și poate scrie numai rezultatul propriei rulări.
- **Cutiile poștale**: linkurile de acțiune din email trec prin cutiile destinatarilor, unde pot fi redirecționate, scanate automat de filtre sau citite de altcineva.

### 2.3 Sinteza registrului de amenințări

Registrul complet cuprinde 44 de amenințări, fiecare cu elementul afectat, categoriile STRIDE, riscul inițial, măsurile, riscul rezidual și modul de verificare. Tabelul 11.1 le grupează după categoria principală; o amenințare poate avea mai multe categorii, iar coloana „Apariții” le numără pe toate.

*Tabelul 11.1 — Amenințările din registru, pe categoria principală și pe nivelul riscului.*

| Categorie | Număr | Apariții | Risc inițial ridicat / mediu / scăzut | Rezidual mediu | Exemple reprezentative |
|-----------|------:|---------:|:-------------------------------------:|:--------------:|------------------------|
| Falsificarea identității | 9 | 10 | 6 / 3 / 0 | 2 | JWT forjat prin confuzia algoritmilor; token de acțiune reutilizat; worker fals |
| Alterarea | 14 | 15 | 4 / 6 / 4 | 1 | modificarea orarului altei facultăți prin schimbarea identificatorului din cerere; dublă rezervare prin cursă între tranzacții; dependență compromisă |
| Negarea | 3 | 4 | 0 / 3 / 0 | 0 | contestarea unui vot sau a unei aprobări de forță majoră |
| Divulgarea | 11 | 13 | 4 / 4 / 3 | 0 | schema aplicației expusă prin API-ul de date al furnizorului; date personale în jurnale |
| Indisponibilitatea | 5 | 7 | 1 / 4 / 0 | 0 | inundarea micro-solverului cu cereri *what-if* |
| Escaladarea privilegiilor | 2 | 10 | 1 / 1 / 0 | 0 | un SG care își atribuie rolul de administrator |
| **Total** | **44** | **59** | **16 / 21 / 7** | **3** | |

Distribuția reflectă natura produsului. Alterarea domină, pentru că activul critic — registrul de angajamente și orarele publicate — are cerințe de integritate mai degrabă decât de confidențialitate. Escaladarea privilegiilor apare rar ca primă categorie, dar este a doua categorie în opt amenințări, de la tokenurile reutilizate la schema expusă.

Amenințarea cu riscul inițial cel mai mare ($R = 9$) este referința directă nesigură la un obiect (*insecure direct object reference*, IDOR) între facultăți: un SF încearcă să modifice plasările altei facultăți schimbând identificatorul din cerere. Ea are două straturi independente de apărare — verificarea pe resursă în API și politicile RLS în bază (secțiunile 4 și 5) —, exact cazul pentru care stratul secundar din baza de date a fost păstrat. După aplicarea măsurilor, 41 de amenințări au risc rezidual scăzut, iar trei rămân la risc mediu și sunt acceptate explicit, cu monitorizare și cu o cale de reducere (Tabelul 11.2).

*Tabelul 11.2 — Riscurile reziduale acceptate.*

| Amenințare | De ce rămâne la risc mediu | Monitorizare și cale de reducere |
|------------|----------------------------|----------------------------------|
| Furtul tokenurilor de sesiune prin XSS | cookie-urile de sesiune sunt accesibile din JavaScript, pentru că clientul de autentificare din browser are nevoie de tokenuri | CSP introdus întâi în modul de raportare, teste dinamice; varianta BFF (§3.4) reduce riscul la scăzut și devine implicită dacă *Trusted Types* nu poate fi impus sau dacă auditul universității o cere |
| Dependență, acțiune de CI sau imagine de container compromisă în amonte | măsurile reduc, dar nu elimină riscul unei componente compromise la sursă | verificarea semnăturii și a provenienței imaginilor la deploy, inventarul componentelor (SBOM), urmărirea avizelor de securitate |
| Legarea greșită a unui cont sau o vulnerabilitate a cadrului Next.js care ocolește stratul de sesiune | depinde de viteza de remediere a unui terț | legarea contului doar pe email verificat, dintr-un domeniu permis și cu invitație (studenții, fără grupă până la legarea de către secretariat); stratul de sesiune din aplicația web nu autorizează nimic; patch-urile critice se aplică în 72 de ore |

## 3. Autentificarea

### 3.1 Furnizorul de identitate și metodele de autentificare

Furnizorul de identitate este Supabase Auth [Supabase, f.a.], dar API-ul depinde doar de un JWT OIDC standard. Furnizorul se poate deci înlocui — cu Keycloak, cu Microsoft Entra ID direct sau cu varianta *self-hosted* a Supabase Auth — fără modificarea restului aplicației.

Universitatea pilot nu oferă acces la directorul ei de conturi, deci autentificarea unică (SSO) nu este disponibilă acolo. Toți utilizatorii au însă un email instituțional, iar autentificarea se sprijină pe el (ADR-0017). Metodele sunt:

1. **email și parolă**, ca metodă principală, cu parole de minimum 12 caractere, cu litere mici, mari și cifre (respingerea parolelor compromise este o funcție a planului plătit al furnizorului și se activează odată cu trecerea pe el);
2. **un cod de 6 cifre trimis pe email** (*email OTP*, fără parolă), ca variantă secundară.

Ecranul de autentificare are un singur buton, „Intră în GENESIS”, care deschide fereastra de autentificare. **SSO-ul** (OAuth/OIDC cu Microsoft Entra ID sau Google Workspace, ori SAML 2.0, pe planurile furnizorului care îl includ) rămâne o capacitate opțională, pentru o instituție care are director propriu: se activează din configurația instalării și abia atunci apare și butonul lui.

**Domeniile permise.** Se acceptă doar adrese din lista de domenii a instituției, coloana `institution.allowed_email_domains`; într-o instalare de demonstrație, `ura.example` pentru personal și `stud.ura.example` pentru studenți (cel din urmă trecut și în `student_email_domains`). Lista se verifică în două locuri:

- în furnizorul de identitate, printr-un *hook* HTTP (*before user created*) pe care îl apelează Supabase Auth la crearea unui cont și care refuză un utilizator din alt domeniu. Cererea e semnată cu *Standard Webhooks* (HMAC-SHA256, toleranță de 5 minute, comparație în timp constant); hook-ul e închis implicit (fără secret configurat refuză totul), corpul e limitat la 32 KB, iar semnătura se verifică înaintea oricărui acces la baza de date. Un apel semnat poate fi retrimis în cele 5 minute (nu există protecție la reluare pe `webhook-id`); e fără efect, pentru că hook-ul decide doar după domeniu și nu scrie nimic, iar un hook viitor care scrie trebuie să fie idempotent pe `webhook-id`. Refuzul se dă cu răspuns HTTP 200 și un corp JSON cu eroarea, pentru că furnizorul tratează orice alt cod ca pe o defecțiune a hook-ului;
- în API, **la fiecare cerere**: hook-ul nu rulează pentru conturile create prin API-ul de administrare și nici la schimbarea adresei, deci poarta apelantului compară emailul din token cu lista de domenii și cu emailul contului aplicației. Încrederea în emailul verificat vine din configurația furnizorului (confirmarea emailului obligatorie, fără autentificare cu email neverificat), nu dintr-o revendicare din token.

**Limitările listei de domenii.** Personalul și studenții trebuie să aibă domenii diferite: o instituție cu un singur domeniu comun nu este suportată, iar `PUT /institution` și `init` refuză o listă în care toate domeniile permise sunt de studenți (`422`), pentru că fiecare adresă de pe ele ar deveni cont de student și nicio invitație de personal nu ar mai fi posibilă. Scoaterea unui domeniu din listă oprește doar conturile noi: conturile existente pe acel domeniu rămân active. Avertismentul din ecranul de setări și suspendarea lor în bloc vin odată cu ecranul de setări al instituției. Toate câmpurile din `GET /institution` sunt publice, inclusiv domeniile de studenți (refuzul înscrierii listează oricum toate domeniile permise), iar adresa logoului se acceptă doar absolută, `https`, de cel mult 2048 de caractere.

**Protecțiile autentificării.** Încercările de autentificare și trimiterile de cod sunt limitate pe adresă și pe IP (de exemplu, un al doilea cod în același minut primește `429`), iar mesajele de eroare nu spun dacă un email există (aceeași eroare pentru parolă greșită și adresă necunoscută). Emailul trebuie verificat (prin cod) înainte ca un cont să primească vreun acces; toate emailurile furnizorului (confirmare, cod de autentificare, resetare, schimbarea adresei, invitație, reautentificare) poartă doar un cod de 6 cifre, niciodată un link. Schimbarea parolei cere un cod de reautentificare pe email când sesiunea e mai veche de 24 de ore, iar la un cont cu TOTP o sesiune `aal1` (o autentificare cu parola sau o recuperare prin email, înainte de codul TOTP) nu poate schimba parola deloc (`insufficient_aal`, verificat de testele pe stiva locală). Schimbarea adresei de email cere codurile ambelor căsuțe, iar după ea contul nu mai poate folosi aplicația: API-ul compară emailul din token cu cel al contului și răspunde `403 identity.not_provisioned`. Durata maximă a sesiunii și inactivitatea ei sunt funcții ale planului plătit al furnizorului și nu sunt simulate în aplicație. Emailurile instalării de test pleacă prin SMTP-ul Resend, de la o adresă a domeniului instalării.

**Autentificarea multifactor.** Rolurile `admin` și `general_secretariat` cer obligatoriu un al doilea factor (TOTP). `aal2` funcționează ca o **ridicare de privilegii**: într-o sesiune `aal1`, rolurile `admin` și `general_secretariat` nu se numără deloc printre rolurile efective ale apelantului, deci endpoint-urile de administrare, aprobarea forței majore și atribuirea rolurilor răspund `403 auth.mfa_required` (nu `auth.forbidden`), iar `GET /me` raportează nivelul sesiunii ca interfața să ceară codul. Recuperarea parolei nu ocolește factorul: după resetare, sesiunea e tot `aal1` până la verificarea codului TOTP. În interfață, înrolarea se face la prima autentificare, cu un cod QR pentru aplicația de autentificare; apoi codul se cere la fiecare autentificare și, printr-un dialog de verificare, la o acțiune care cere factorul. La o instituție cu SSO, MFA-ul conturilor SSO poate ține și de politicile directorului ei.

### 3.2 Provizionarea conturilor

**Personalul** intră doar prin invitație, trimisă pe un domeniu de personal (în demonstrație, `ura.example`):

- administratorul și SG pot invita utilizatori, individual sau în bloc (1–500 de rânduri într-o singură tranzacție, cu rezultatul pe fiecare rând);
- un SF poate invita doar profesori, în propria facultate; despre o adresă care are deja un cont sau o invitație află doar ce ține de facultățile lui și de invitațiile trimise de el (`already_user`, `already_invited`), iar pentru orice altceva primește rezultatul neutru `not_created`;
- o adresă de pe domeniul studenților nu poate fi invitată ca personal (`422 identity.invitation.domain_not_allowed`).

**Studenții se înscriu singuri**, cu adresa de pe domeniul studenților (în demonstrație, `stud.ura.example`). La prima autentificare reușită, cu emailul verificat, se creează contul aplicației cu rolul `student`, fără grupă. Un student fără grupă vede doar mesajul „Contul tău nu e încă legat de o grupă. Secretariatul facultății te adaugă la grupa ta.” și nu are acces la niciun orar. Secretariatul facultății îl leagă de grupă (`student_membership`), manual sau din importul grupelor, potrivind emailul (decanatul facultății și SG pot doar citi studenții unei grupe; în afară de SF, doar administratorul îi poate modifica); un student legat de grupă înainte de prima lui autentificare este păstrat ca adresă în așteptare (`pending_student_membership`) și legat automat, după email, la prima autentificare. Legarea, dezlegarea și conversia sunt înregistrate în jurnalul de audit, cu identificatorul studentului (sau al grupei, pentru o adresă în așteptare) și fără adresa de email.

Invitațiile sunt gestionate de aplicație, nu de furnizorul de identitate, pentru că invitațiile native ale furnizorului cer cheia de serviciu cu drepturi complete (`service_role`), pe care aplicația nu o folosește nicăieri. API-ul păstrează invitația în tabela `user_invitation` (email, roluri, expirare) și întoarce adresa paginii de autentificare, pe care o transmite cel care invită; trimiterea emailului de invitație prin *outbox* se adaugă odată cu notificările. La prima autentificare, pe un email verificat de furnizor și cu o invitație validă, se creează rândul `genesis.app_user` cu același identificator ca în furnizor; un cont de personal autentificat fără invitație nu primește niciun rol și vede doar mesajul că nu are încă acces. La acceptare, rolurile invitației se verifică din nou: se acordă doar cele pe care cel care a invitat le-ar mai putea acorda acum (contul lui e activ și are încă dreptul) și a căror facultate sau program există; celelalte se ignoră. Un refuz al bazei de date în acest moment lasă persoana neprovizionată (`403 identity.not_provisioned`), nu produce o eroare la fiecare cerere. Prima autentificare a unui student și legarea adresei lui la o grupă de către secretariat se serializează pe adresă, deci o legare făcută chiar în timpul primei autentificări ajunge la contul nou, nu rămâne în așteptare. Contul se leagă de profilul existent — de exemplu, de fișa unui profesor importată de secretariat — numai pe un email verificat și numai dacă există o invitație pentru el.

Înscrierea liberă a studenților aduce trei amenințări noi, tratate prin măsurile de mai sus: înscrierile în masă cu adrese de student (limitate de verificarea emailului și de limitele pe IP, iar un cont fără grupă nu vede nimic), ghicirea parolelor (parole lungi, respingerea celor compromise, limitarea încercărilor, al doilea factor pentru rolurile privilegiate) și abuzul trimiterii de coduri (limite pe adresă și pe IP).

**Reguli de protecție a conturilor.**

- Un cont păstrează cel puțin un rol: înlocuirea rolurilor cu o mulțime goală este refuzată (`422`); eliminarea unui cont se face prin dezactivare.
- Suspendarea, dezactivarea sau retragerea rolului `admin` de la ultimul administrator activ este refuzată (`409 identity.user.last_admin`); scrierile de conturi iau întâi un lacăt pe administratori, deci două cereri concurente nu pot lăsa instituția fără administrator.
- SG poate gestiona doar conturi fără rolurile `admin` și `general_secretariat`: nu le poate atribui sau retrage și nu poate schimba nimic la un cont care le are (nici celelalte roluri ale lui, nici starea: suspendare, reactivare, dezactivare); nu poate revoca nici invitațiile care acordă aceste roluri, pentru că cine nu poate acorda un rol nu îl poate nici retrage (`403 identity.user.role_not_assignable`).
- Un cont de pe un domeniu de studenți este un cont de student: nu primește roluri de personal (`403 identity.user.role_not_assignable`).
- O stare nu se poate schimba oricum: o tranziție nepermisă primește `409 identity.user.invalid_transition`, iar revocarea unei invitații care nu mai e în așteptare, `409 identity.invitation.not_pending`. Dezactivarea este definitivă: se poate ridica doar o suspendare.

**Efect imediat.** Rolurile, starea și grupele se citesc din baza de date la fiecare cerere, printr-un instantaneu păstrat în Redis cel mult 60 de secunde și invalidat explicit după commitul fiecărei schimbări. Invalidarea schimbă versiunea intrării utilizatorului, iar o cerere care a citit rolurile vechi înainte de schimbare le poate scrie înapoi în *cache* doar dacă versiunea a rămas aceeași; o retragere nu poate fi deci anulată de o cerere concurentă, iar o invalidare eșuată (Redis indisponibil) se reîncearcă până expiră orice instantaneu vechi. Commitul și acțiunile de după el nu se anulează odată cu cererea, deci un client care se deconectează exact atunci nu lasă schimbarea fără invalidare. Redis nu e o sursă de încredere pentru autorizare: fiecare instantaneu poartă o semnătură HMAC-SHA256 cu o cheie a API-ului (`Redis__SnapshotSigningKey`), iar o intrare nesemnată sau cu semnătura greșită e tratată ca lipsă. Un cont suspendat, dezactivat sau cu emailul schimbat primește `403 identity.not_provisioned`. Conexiunile de timp real ale utilizatorului se închid imediat, pe toate instanțele API, printr-un mesaj Redis; fără Redis, schimbarea ajunge doar la instanța care a făcut-o. Hubul de timp real acceptă tokenul în `access_token` doar pe calea lui, iar valoarea nu ajunge în loguri sau în telemetrie.

**Matricea de autorizare.** Regulile „cine poate ce” sunt un artefact executabil, `authorization-matrix.yaml`, cu câte un rând per endpoint (rol, nivelul sesiunii, relația cu facultatea) și rezultatul așteptat; un test îl rulează pe API-ul real, iar altul pică dacă un endpoint din contractul OpenAPI lipsește din matrice (TC-73).

Nu există un orar public, fără cont: studentul își vede orarul grupei după autentificare.

### 3.3 Validarea JWT în API

Tokenurile sunt semnate cu chei asimetrice, iar API-ul le validează local, cu cheile publice din JWKS, fără să apeleze furnizorul la fiecare cerere [Microsoft, f.a.-a]. Validarea are patru reguli:

1. **Lista permisă de algoritmi.** Sunt acceptați doar algoritmi asimetrici (ES256, RS256); `none` și algoritmii simetrici sunt refuzați, deci o cheie publică nu poate fi folosită ca secret HMAC pentru a forja un token.
2. **Alegerea cheii.** Cheia se alege după identificatorul ei (`kid`), doar din JWKS. La un identificator necunoscut, setul se reîncarcă cel mult o dată pe minut, astfel încât rotația cheilor la furnizor nu produce întreruperi, iar un atacator nu poate forța reîncărcări repetate.
3. **Revendicările.** Se verifică `iss`, `aud` (`authenticated`), `exp` și `nbf`, cu o toleranță de ceas de 30 de secunde; `sub` devine identificatorul utilizatorului.
4. **Rolurile nu se citesc din JWT.** Rolurile și domeniile lor stau în baza aplicației (`role_assignment`) și se încarcă la fiecare cerere, cu un *cache* Redis de cel mult 60 de secunde, invalidat explicit la orice schimbare. Retragerea unui rol are deci efect imediat, fără să aștepte expirarea tokenului: următoarea cerere REST vede rolurile noi, iar pe canalul de timp real serverul scoate utilizatorul din grupuri și închide conexiunea. Nimeni nu își poate modifica propriile roluri.

Figura 11.2 prezintă drumul unei cereri autentificate, de la cookie-ul de sesiune până la politicile din baza de date.

```mermaid
sequenceDiagram
    autonumber
    participant B as Browser
    participant NX as Next.js (strat de sesiune)
    participant SA as Supabase Auth
    participant API as API ASP.NET Core
    participant R as Redis (cache roluri)
    participant DB as PostgreSQL (schema genesis)

    B->>NX: cerere de pagină + cookie-urile de sesiune
    opt tokenul de acces expiră în mai puțin de 60 s
        NX->>SA: reîmprospătare cu refresh token (rotație)
        SA-->>NX: tokenuri noi
        NX-->>B: Set-Cookie (Secure, SameSite=Lax)
    end
    NX->>API: GET /me/schedule cu Authorization Bearer
    API->>API: antet: algoritm permis, kid prezent
    opt kid necunoscut (cel mult o dată pe minut)
        API->>SA: GET JWKS
        SA-->>API: chei publice
    end
    API->>API: semnătură, iss, aud, exp, nbf
    alt token invalid sau expirat
        API-->>NX: 401 problem+json
        NX-->>B: redirect spre autentificare
    else token valid
        API->>R: rolurile pentru sub
        opt lipsă din cache
            API->>DB: SELECT app_user, role_assignment
            API->>R: SET rolurile, TTL 60 s
        end
        API->>API: politica endpointului + verificarea pe resursă
        alt acces refuzat
            API-->>NX: 403 sau 404
            NX-->>B: pagina de acces refuzat sau negăsit
        else acces permis
            API->>DB: BEGIN, set_config pentru user_id și faculty_ids
            API->>DB: interogarea sau scrierea
            DB->>DB: politicile RLS citesc contextul tranzacției
            opt scriere
                API->>DB: INSERT audit_event
            end
            API->>DB: COMMIT
            API-->>NX: 200 + date (ETag)
            NX-->>B: pagina randată
        end
    end
```

*Figura 11.2 — Validarea JWT, încărcarea rolurilor și stabilirea contextului de securitate al tranzacției pentru o cerere autentificată.*

### 3.4 Sesiunea în aplicația web și varianta BFF

În aplicația Next.js, sesiunea este ținută în cookie-uri gestionate de biblioteca `@supabase/ssr` și reîmprospătate de stratul de sesiune al aplicației. Componentele server și cele client trimit tokenul de acces (*access token*) spre API în antetul `Authorization: Bearer`. Tokenul de acces este scurt (o oră) și se reîmprospătează cu un *refresh token* rotit la fiecare folosire, cu detectarea reutilizării. Sesiunile au o durată maximă de 7 zile și un timp de inactivitate de 12 ore, pentru că secretariatele lucrează adesea pe calculatoare partajate.

Cookie-urile de sesiune sunt `Secure` și `SameSite=Lax`, dar **nu** `HttpOnly`: clientul de autentificare din browser are nevoie de tokenuri. Este o abatere documentată de la OWASP ASVS, compensată de o politică CSP strictă, bazată pe *nonce* (§6.1), de durata scurtă a tokenului de acces și de rotația tokenului de reîmprospătare. Pentru că API-ul acceptă doar tokenuri în antet, nu cookie-uri, falsificarea cererilor între site-uri (CSRF) nu are obiect în varianta implicită.

**Varianta BFF** este pregătită ca alternativă. În ea, apelurile spre API trec prin serverul aplicației web, iar browserul păstrează doar o sesiune `HttpOnly`, cu prefixul `__Host-`. Costul ei este o latență suplimentară, reapariția protecției CSRF și un bilet de conexiune de unică folosință pentru canalul de timp real. Varianta BFF devine implicită dacă auditul de securitate al universității cere tokenuri inaccesibile din JavaScript sau dacă directiva *Trusted Types* a CSP nu poate fi impusă fără a bloca aplicația.

*Tabelul 11.3 — Cookie-urile aplicației web.*

| Cookie | Atribute | Conținut |
|--------|----------|----------|
| Sesiunea furnizorului de identitate (împărțită în bucăți) | `Secure`, `SameSite=Lax`, `Path=/`, fără `HttpOnly` | tokenul de acces și tokenul de reîmprospătare |
| Sesiunea BFF (doar în varianta BFF) | prefix `__Host-`, `Secure`, `HttpOnly`, `SameSite=Lax` | identificatorul sesiunii de server |
| Limba, tema, starea panourilor | `Secure`, `SameSite=Lax` | preferințe nesensibile |

## 4. Roluri și autorizare

### 4.1 Rolurile

Platforma are șase roluri. Un utilizator poate avea mai multe roluri, fiecare cu domeniul lui (facultatea sau programul din atribuire), iar permisiunile rolurilor se reunesc.

| Rol | Cod | Domeniu | Pe scurt |
|-----|-----|---------|----------|
| Administrator | `admin` | instalarea | administrează utilizatorii, rolurile, setările instituției și operarea; nu lucrează cu datele de planificare |
| Secretariat general (SG) | `general_secretariat` | universitatea | administrează calendarul academic, sălile, rezervările; decide forțele majore și escaladările |
| Secretariat de facultate (SF) | `faculty_secretariat` | facultatea proprie | construiește, generează și publică orarul facultății |
| Decanat | `dean_office` | facultatea proprie | citește stadiul planificării și orarele publicate; poate aproba forțe majore, dacă instituția o configurează |
| Profesor | `teacher` | propriile activități, la toate facultățile | își gestionează disponibilitatea, votează în conflictele în care e implicat |
| Student | `student` | grupa proprie | își vede orarul grupei; fără grupă, nu vede niciun orar |

### 4.2 Modelul de autorizare

Autorizarea principală se face în API, prin politici ASP.NET Core și verificări pe resursă, pe trei niveluri evaluate în ordine la fiecare cerere:

1. **Politica pe endpoint** — ce roluri pot apela, în principiu, operația. Refuzul este implicit; endpoint-urile anonime formează o listă explicită și scurtă: fluxurile de calendar personale (ICS), cererile cu tokenuri de acțiune și verificările de sănătate.
2. **Verificarea pe resursă** — cui aparține obiectul (facultatea care deține versiunea de orar, seria, *threadul* de conflict), dacă utilizatorul este participant și în ce stare este obiectul.
3. **Verificarea pe câmp**, în proiecția datelor — ce câmpuri vede rolul; de exemplu, motivul unei indisponibilități a profesorului este vizibil doar secretariatelor.

Când existența unei resurse nu trebuie dezvăluită — versiunea de lucru a altei facultăți, un *thread* în care utilizatorul nu este implicat —, răspunsul este `404`, nu `403`.

### 4.3 Matricea de permisiuni

Tabelul 11.4 arată ce gestionează și ce vede fiecare rol. „✓” înseamnă permis, „—” refuzat; SF și decanatul acționează doar pentru facultatea proprie, dacă nu se precizează altfel.

*Tabelul 11.4 — Matricea de permisiuni pe operațiile principale.*

| Operație | Admin | SG | SF | Decanat | Profesor | Student |
|----------|:-----:|:--:|:--:|:-------:|:--------:|:-------:|
| Utilizatori și roluri | ✓ (nu propriile roluri), inclusiv exportul datelor și anonimizarea unui cont dezactivat, la cererea DPO | invită și atribuie rolurile SF, decanat, profesor, student (nu `admin`, nu `general_secretariat`) | invită doar profesori, în propria facultate | — | — | — |
| Calendar academic, faze, zile libere | citire | ✓ | citire | citire | citire | citire |
| Clădiri, săli, dotări | — | ✓ | citire și filtrare | citire | citire | — |
| Rezervări de săli (evenimente) | — | ✓ | cerere de rezervare | — | — | — |
| Programe, grupe, discipline, oferte | — | citire | ✓ | citire | citire (ale lui) | — |
| Cuplaje: inițiere și acceptare | — | citire | ✓ | citire | — | — |
| Date administrative ale profesorilor | — | ✓ | ✓ (profesorii afiliați) | citire | propriul profil | — |
| Disponibilitatea profesorului (una singură, valabilă la toate facultățile) | — | citire | ✓ pentru un profesor afiliat, în numele lui, cu notificare | citire | ✓ (proprie) | — |
| Restricții de planificare (`scheduling_rule`) | — | citire | ✓ (cele pe profesori comuni sunt vizibile tuturor facultăților lor) | citire | citire (ale lui) | — |
| Rulări de generare, editarea versiunii de lucru | — | — | ✓ doar versiunile proprii, în starea `draft` | citirea rulărilor; dintre versiuni, doar cele publicate | — | — |
| Publicarea orarului | — | permite publicarea parțială, pentru o facultate și un semestru, cu motivare (nu publică) | ✓ (cea parțială, doar cu permisiunea SG) | — | — | — |
| *Threaduri* de conflict | — | ✓ toate | ✓ cele în care e implicată | citire și mesaje (cele care ating facultatea), urmărire; nu votează, nu propune | ✓ cele în care e implicat | rezumat (ale grupei), doar prin API |
| Vot pe o propunere | — | alegere la escaladare | ✓ ca participant obligatoriu | — | ✓ ca participant obligatoriu | — |
| Aprobarea forței majore | — | ✓ | cerere | ✓ dacă instituția o configurează: decanatul facultății ale cărei grupe suportă excepția, în paralel cu SG | — | — |
| Orar publicat | ✓ (doar prin API) | ✓ | ✓ | ✓ | ✓ | ✓ (grupa lui, din cont) |
| Jurnalul de audit | ✓ | ✓ | facultatea proprie | facultatea proprie | — | — |

Listele de referință (clădiri, dotări, facultăți, programe, grupe, calendarul) se pot citi prin API de orice utilizator autentificat, inclusiv de administrator, care nu are ecrane cu datele de planificare.

### 4.4 Regulile pe resursă și regulile transversale

Matricea se transpune în condiții verificabile pe fiecare obiect:

- **Plasări.** O plasare se modifică doar dacă versiunea aparține unui orar al facultății din domeniul SF, este în starea `draft`, iar eticheta de versiune trimisă (`If-Match`) corespunde celei curente.
- **Voturi.** Un vot se acceptă doar de la un participant obligatoriu, pentru o propunere validă, cât timp *threadul* este în starea de vot.
- **Forța majoră** se poate cere doar pentru tipurile aprobabile — suprapunerea de grupă și depășirea capacității —, niciodată pentru un profesor sau o sală în două locuri în același timp.
- **Atribuirea rolurilor.** Doar administratorul atribuie rolurile `admin` și `general_secretariat`; o cerere a SG pentru unul dintre ele este respinsă cu `identity.user.role_not_assignable`. Nimeni nu își modifică propriile roluri.
- **Vizibilitatea între facultăți.** Un SF citește orarele **publicate** ale celorlalte facultăți — trebuie să știe de ce este ocupată o sală sau un profesor —, dar nu le vede versiunile de lucru în detaliu, ci doar ocuparea agregată, pe care motorul o folosește ca penalizare soft.
- **Profesorii** văd tot ce îi privește la toate facultățile, inclusiv *threadurile* în care sunt participanți.
- **Studenții** pot citi prin API, la *threadurile* grupei lor, doar rezumatul (activitatea, starea, rezultatul aplicat), nu mesajele și voturile; interfața nu are o vedere a *threadului* pentru student, care află rezultatul din notificările de modificare a orarului.
- **Decanatul** citește și comentează *threadurile* care ating facultatea lui, le poate urmări, dar nu este participant: nu votează și nu propune. Înainte de publicare vede doar stadiul agregat al planificării.
- **Acțiunile în numele altcuiva** — de exemplu, un SF care completează disponibilitatea unui profesor — se înregistrează în audit cu identitatea reală a utilizatorului și cu persoana în numele căreia acționează.

**Matricea ca artefact de test.** O versiune lizibilă de mașină a matricei generează teste de integrare pentru fiecare combinație endpoint × rol × relația cu resursa (proprie, a altei facultăți, fără legătură), iar un test eșuează dacă un endpoint înregistrat în aplicație lipsește din matrice. Un endpoint nou nu poate fi deci adăugat fără regulă de acces (vezi [Testare și evaluare](13-testare-si-evaluare.md)).

### 4.5 Tokenurile de acțiune din email

Votul pe o propunere, confirmarea ancorării unui cuplaj și deschiderea unui *thread* se pot face și dintr-un email, fără parolă. Tokenul de acțiune care le permite este o **capabilitate limitată**, nu o sesiune:

- **Format.** Tokenul este opac, de forma `id.random` — identificatorul rândului din tabela `action_token` și 256 de biți aleatori —, însoțit de o semnătură HMAC-SHA-256 cu o cheie dedicată, versionată (`kid`) și rotită. Nu este un JWT și nu poartă revendicări. Baza păstrează doar amprenta lui. Semnătura respinge ieftin tokenurile falsificate, înainte de orice acces la bază; rândul din bază asigură unica folosință și revocarea.
- **Legare și scop unic.** Tokenul este legat de destinatar, de *thread*, de propunere (pentru vot) și de starea *threadului* la emitere, și are un singur scop: `vote`, `confirm_anchor` sau `open_thread`.
- **Expirare și revocare.** Expiră la termenul *threadului*, dar după cel mult 7 zile, și este revocat la orice schimbare de stare a *threadului* sau a propunerii.
- **Transport.** Linkul are forma `/actiune#t=…`: tokenul stă în **fragmentul** adresei, care nu se trimite serverului, deci nu ajunge în jurnalele CDN-ului, ale proxy-ului sau ale API-ului și nici în antetul `Referer`. Pagina îl citește în browser și îl trimite doar în corpul cererilor `POST /action-tokens/inspect` (care arată propunerea, fără efect) și `POST /action-tokens/confirm`.
- **Fără efecte la deschidere.** Deschiderea linkului afișează doar pagina de confirmare; acțiunea cere un `POST` declanșat explicit de utilizator, ca scanările automate ale filtrelor de email să nu voteze în locul lui.
- **Consum atomic.** Confirmarea consumă tokenul printr-o actualizare condiționată (nefolosit, neinvalidat, neexpirat), în aceeași tranzacție cu verificarea stării *threadului*. Un token cu semnătură invalidă primește `404`, fără acces la bază; unul expirat, folosit sau invalidat primește `410 Gone`.
- **Efect limitat și vizibil.** Cererile de forță majoră, deciziile SG și propunerile noi nu se pot face din email. Un vot primit prin token este semnalat destinatarului în aplicație, ca folosirea unui email redirecționat să fie vizibilă.

```mermaid
sequenceDiagram
    autonumber
    actor P as Profesor (client email)
    participant W as Pagina de acțiune (Next.js)
    participant AT as API: serviciul de tokenuri
    participant C as API: modulul de conflicte
    participant DB as PostgreSQL

    P->>W: deschide linkul (fragmentul nu ajunge la server)
    W->>AT: POST /action-tokens/inspect cu tokenul în corp
    AT->>AT: verifică semnătura HMAC și kid
    alt semnătură invalidă
        AT-->>W: 404, fără acces la bază
    else semnătură validă
        AT->>DB: rândul tokenului: nefolosit, neexpirat, stare neschimbată?
        alt expirat, folosit sau stare schimbată
            AT-->>W: 410 Gone + starea actuală a threadului
        else valid
            AT-->>W: propunerea și efectul ei pentru destinatar
            P->>W: confirmă explicit votul
            W->>AT: POST /action-tokens/confirm
            AT->>DB: BEGIN, consumă tokenul (UPDATE condiționat)
            alt niciun rând modificat
                AT->>DB: ROLLBACK
                AT-->>W: 410 Gone
            else token consumat
                AT->>C: înregistrează votul (canal = email)
                C->>DB: vot + eveniment de audit
                AT->>DB: COMMIT
                AT-->>W: vot înregistrat
            end
        end
    end
```

*Figura 11.3 — Ciclul unui vot exprimat dintr-un email cu token de acțiune.*

### 4.6 Fluxurile de calendar (ICS)

Clienții de calendar nu pot trimite antete de autentificare, deci abonarea personală la orar folosește o adresă secretă: `GET /ics/{token}.ics`. Tokenul are 128 de biți aleatori, este stocat ca amprentă, are proprietar și se poate revoca prin regenerare. Fluxul conține doar orarul (disciplina, tipul activității, sala, profesorul, intervalele), fără emailuri și fără motive de indisponibilitate. Tokenul este eliminat din jurnalele proxy-ului și ale API-ului, răspunsul are `Cache-Control: private, max-age=900` și `Referrer-Policy: no-referrer`, iar cererile sunt limitate ca rată (§6.3). Pagina de abonare avertizează că adresa este secretă; o adresă scăpată se revocă prin regenerare.

## 5. Apărarea în adâncime și RLS defensiv

### 5.1 Straturile

Figura 11.4 prezintă straturile pe care le traversează o scriere în orar. Fiecare strat presupune că cel de dinaintea lui poate greși.

```mermaid
flowchart TB
    L1["1 · Rețea și margine<br/>firewall, TLS, limite de rată"]
    L2["2 · Autentificare<br/>JWT asimetric validat local, roluri din bază"]
    L3["3 · Politica pe endpoint<br/>refuz implicit, listă explicită de endpointuri anonime"]
    L4["4 · Verificarea pe resursă și pe câmp<br/>facultatea proprietară, starea obiectului, participarea"]
    L5["5 · Validare și concurență<br/>validarea DTO-urilor, If-Match, Idempotency-Key"]
    L6["6 · Contextul tranzacției<br/>set_config: user_id, faculty_ids, context, run_id"]
    L7["7 · Row Level Security<br/>politici pe tabelele sensibile, fail closed"]
    L8["8 · Invarianți în bază<br/>constrângere de excludere, trigger de forță majoră, lacăt pe semestru"]
    L9["9 · Audit imuabil<br/>doar INSERT, sigiliu zilnic, arhivă externă"]
    L1 --> L2 --> L3 --> L4 --> L5 --> L6 --> L7 --> L8 --> L9
```

*Figura 11.4 — Straturile de apărare traversate de o scriere în orar.*

Primele cinci straturi sunt în aplicație; ultimele patru sunt în baza de date. Pentru că browserul nu accesează baza direct, RLS nu este mecanismul principal de izolare a facultăților, ci un strat secundar, care face ca o eroare de autorizare în API să nu poată scrie în orarul altei facultăți.

### 5.2 Schema `genesis` și rolurile furnizorului

Tabelele aplicației stau în schema `genesis`, care **nu** este expusă prin API-ul de date al furnizorului (PostgREST). Schema `public`, accesibilă implicit cu cheia publică `anon`, nu se folosește: dacă cineva ar uita acolo o politică RLS, datele ar fi expuse. RLS este activat pe toate tabelele, fără nicio politică pentru rolurile `anon` și `authenticated` ale furnizorului, iar drepturile pe schemă le sunt revocate explicit. Accesul prin orice cale a furnizorului este deci zero, chiar dacă schema ar fi expusă din greșeală. Istoricul migrațiilor stă într-o schemă separată, `genesis_meta`, inaccesibilă rolurilor de rulare, iar dreptul de execuție asupra funcțiilor din schema `genesis` e revocat de la `PUBLIC`. Drepturile se acordă explicit, la crearea fiecărui tabel nou: schema nu are drepturi implicite pentru tabele viitoare.

### 5.3 Rolurile bazei de date

Rolurile sunt separate pe procese (Tabelul 11.5). Niciunul nu este superutilizator sau `BYPASSRLS`, iar cheia de serviciu a furnizorului (`service_role`) nu este folosită de aplicație. Pe Supabase, rolurile sunt create de rolul `postgres` al proiectului.

*Tabelul 11.5 — Rolurile bazei de date și drepturile lor.*

| Rol | Folosit de | Drepturi | Restricții |
|-----|------------|----------|------------|
| `genesis_api` | API | citire pe tabelele de referință; scriere pe tabelele modulelor; doar `INSERT` pe jurnalul de audit | supus politicilor RLS pe tabelele sensibile |
| `genesis_worker` | workerul de generare, inclusiv cel extern | citire pe rularea și instantaneul din context; inserare pe versiune, plasări și audit; actualizare doar pe coloanele de stare ale rulării | poate scrie doar în versiunea creată pentru rularea lui, cât timp aceasta rulează |
| `genesis_migrator` | migrațiile, în pipeline-ul de livrare; copia logică zilnică | DDL; proprietarul tabelelor și al funcțiilor `SECURITY DEFINER` | nefolosit de procesele aplicației la rulare |
| `anon`, `authenticated` (ale furnizorului) | — | niciun drept pe schema `genesis` | — |

Tabelele **nu** au `FORCE ROW LEVEL SECURITY`. Rolurile proceselor aplicației nu sunt proprietari, deci politicile li se aplică oricum. Proprietarul ocolește RLS intenționat, pentru ca funcțiile `SECURITY DEFINER` care impun invarianții (masca în perioada de predare, alocarea numărului de versiune, acoperirea forței majore, refuzul scrierilor pe un semestru arhivat) să vadă rândurile vecine de care depind. Cu `FORCE`, aceste funcții ar vedea zero rânduri, iar garanțiile ar cădea fără eroare. Riscul rămas se acoperă prin două reguli: proprietarul nu servește cereri, iar gărzile sunt *fail closed* — dacă nu găsesc rândurile de care au nevoie, refuză scrierea.

### 5.4 Contextul tranzacției și politicile

Pe tabelele de scriere sensibile — plasări (`placement`), versiuni (`timetable_version`), ocurențe (`session_occurrence`), restricții (`scheduling_rule`), forțe majore (`constraint_override`) și angajamente — un interceptor al stratului de acces la date deschide fiecare tranzacție cu:

```sql
SELECT set_config('genesis.user_id',     :user_id,     true),
       set_config('genesis.faculty_ids', :faculty_ids, true);
```

`set_config(…, true)` este echivalentul parametrizabil al lui `SET LOCAL`: valoarea este valabilă doar până la sfârșitul tranzacției, deci nu se scurge pe o conexiune refolosită din *pool*, iar valorile se leagă ca parametri, fără risc de injecție SQL. Politicile sunt separate pe comandă și permit scrierea doar pentru facultățile din context. Regula este *fail closed*: fără context, mulțimea facultăților este vidă și scrierea este refuzată. Garda „doar în starea `draft`” stă în triggerul plasărilor, nu în politică.

Adresele studenților fără cont (`pending_student_membership`) sunt date personale și au aceeași protecție, pe facultatea grupei: le citesc facultățile din context (SF și decanatul facultății grupei), administratorul și SG; le scriu și le șterg doar facultățile din context și administratorul; prima autentificare a studentului, care rulează într-un context de sistem, le citește și le consumă pe ale adresei lui. Rândurile doar se adaugă și se șterg, deci API-ul nu are drept de `UPDATE` pe tabel.

### 5.5 Contextele de sistem auditate

Unele operații legitime scriu în orarul altei facultăți: aplicarea unei propuneri acceptate într-un *thread* între facultăți, decizia SG la escaladare și aprobarea unei forțe majore cerute pe o propunere, care aplică propunerea în aceeași tranzacție. Pentru ele, interceptorul stabilește un context explicit — `apply_proposal` sau `escalation`, cu identificatorul propunerii, ori `override`, cu identificatorul cererii de forță majoră.

Cum rolul API-ului poate da contextului orice valoare, contextul singur nu este o autorizare. Politica verifică **în bază** două condiții:

1. propunerea este cea pe care contextul o face scriibilă — în `apply_proposal` și `escalation`, o propunere în starea `accepted`, la care se ajunge doar prin vot sau prin decizia SG; în `override`, propunerea vizată de cererea care se decide;
2. obiectul scris apare în listele de serii, ocurențe sau facultăți afectate ale propunerii, calculate la validarea ei.

Un cod compromis în API nu poate astfel folosi contextul pentru alte obiecte, iar evenimentul de audit al aplicării se scrie în aceeași tranzacție. Workerul rulează analog, cu identificatorul rulării în context, și poate scrie doar în versiunea creată pentru acea rulare.

### 5.6 Invarianții din baza de date

Garanția împotriva dublei rezervări nu depinde de corectitudinea niciunui strat de deasupra. Orice scriere în registrul de angajamente — publicarea, aplicarea unei propuneri, ancorarea unui cuplaj, rezervarea SG, cererea, aprobarea și revocarea unei forțe majore, reprogramarea punctuală — este serializată printr-un lacăt consultativ (*advisory lock*) pe semestru, luat ca primă instrucțiune a tranzacției, în izolarea `READ COMMITTED`, și reverificată în tranzacție. Registrul are în plus o constrângere de excludere (*exclusion constraint*) care interzice două angajamente active suprapuse pe aceeași sală, același profesor sau aceeași grupă-frunză [The PostgreSQL Global Development Group, 2025a], iar un trigger admite suprapunerile de grupă doar dacă sunt acoperite exact de o forță majoră aprobată. Mecanismul este descris pe larg în [Modelul de date](05-modelul-de-date.md) și în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

## 6. Securitatea aplicației

### 6.1 Politica de securitate a conținutului și antetele

CSP-ul este principala protecție împotriva furtului sesiunii prin XSS, deci este strict și bazat pe *nonce*: stratul de sesiune al aplicației generează un *nonce* pe cerere, pe care Next.js îl aplică scripturilor proprii. Forma țintă a politicii este:

```text
Content-Security-Policy:
  default-src 'self';
  script-src 'self' 'nonce-{n}' 'strict-dynamic';
  style-src 'self' 'nonce-{n}';
  style-src-attr 'unsafe-inline';
  img-src 'self' data: blob:;
  font-src 'self';
  worker-src 'self';
  manifest-src 'self';
  connect-src 'self' https://api.{domeniu} wss://api.{domeniu} https://{proiect}.supabase.co;
  frame-ancestors 'none'; base-uri 'none'; form-action 'self'; object-src 'none';
  require-trusted-types-for 'script';
  trusted-types nextjs default 'allow-duplicates';
  upgrade-insecure-requests;
  report-to csp
```

Directivele `worker-src 'self'` și `manifest-src 'self'` sunt cerute explicit, pentru că `'strict-dynamic'` face ca `'self'` din `script-src` să fie ignorat. `worker-src 'self'` permite înregistrarea *service worker*-ului aplicației instalabile (PWA), care altfel ar fi blocată de `script-src` bazat pe *nonce*; el este servit doar de pe originea aplicației. Excepția `style-src-attr 'unsafe-inline'` este necesară pentru atributele `style` folosite la transformările cardurilor în timpul tragerii (*drag and drop*) în editorul de orar; ea permite doar stiluri pe atribute, nu scripturi. Bibliotecile de interfață care injectează elemente `<style>` la rulare primesc *nonce*-ul cererii, ca `style-src` să nu trebuiască relaxat.

Politica se introduce în doi pași, iar în prima versiune a platformei ea rulează exclusiv în modul de raportare, fără *nonce* injectat în randare, ca paginile să rămână prerandate; trecerea la modul obligatoriu se hotărăște în ADR-0016 (propus), înainte de primele ecrane reale. Întâi rulează în modul de raportare (`Content-Security-Policy-Report-Only`), pe mediul de preproducție și în pilot, iar încălcările se colectează la un endpoint monitorizat. Ea devine obligatorie abia când rapoartele arată zero încălcări pe toate ecranele. Dacă *Trusted Types* nu poate fi impus fără a bloca aplicația, directiva respectivă rămâne în modul de raportare, riscul furtului de sesiune se reevaluează, iar varianta BFF (§3.4) devine implicită.

Celelalte antete ale aplicației web: `Strict-Transport-Security: max-age=63072000; includeSubDomains; preload`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: strict-origin-when-cross-origin` (și `no-referrer` pe pagina de acțiune și pe fluxurile ICS), `Permissions-Policy` care dezactivează camera, microfonul, geolocația și plățile, `Cross-Origin-Opener-Policy: same-origin`. API-ul trimite `X-Content-Type-Options: nosniff`, `Cache-Control: no-store` pe toate răspunsurile autentificate, în afara citirilor cu `ETag` ale registrului, care poartă `private, no-cache` și `Vary: Authorization` (ADR-0015: doar cache-ul propriu al clientului, revalidat la fiecare folosire), și HSTS.

### 6.2 CORS

CORS pe API este limitat la originea exactă a aplicației web, printr-o listă permisă pe mediu (producție, preproducție), fără *wildcard* și fără domeniile de previzualizare, care folosesc API-ul de preproducție. Metodele permise sunt `GET`, `POST`, `PUT`, `PATCH`, `DELETE`; antetele permise `Authorization`, `Content-Type`, `If-Match`, `Idempotency-Key`, plus `X-Requested-With` și `X-SignalR-User-Agent`, pe care clientul SignalR din browser le trimite la negociere; antetele expuse `ETag`, `Retry-After`, `Location`, `X-Correlation-Id`. `AllowCredentials` este dezactivat, pentru că API-ul nu folosește cookie-uri; de aceea clientul SignalR din aplicația web se construiește cu `withCredentials: false` (implicit, biblioteca cere `credentials: include`, pe care browserul l-ar bloca), cu tokenul dat prin `accessTokenFactory`.

### 6.3 Limitarea ratei

Limitarea ratei (*rate limiting*) folosește middleware-ul ASP.NET Core, cu partiționare pe utilizator pentru cererile autentificate și pe adresa IP pentru cele publice; autentificarea propriu-zisă — încercările de autentificare și trimiterile de cod pe email, pe adresă și pe IP — este limitată de furnizorul de identitate. Valorile inițiale (Tabelul 11.6) se calibrează în pilot, pe traficul real. Limitatoarele țin starea în memoria procesului: cu o singură instanță a API-ului, valorile sunt exacte; peste două instanțe se adoptă un limitator distribuit pe Redis, cu aceleași politici.

*Tabelul 11.6 — Politicile inițiale de limitare a ratei.*

| Țintă | Politică | Răspuns la depășire |
|-------|----------|---------------------|
| Toate căile autentificate | 600 de cereri/min per utilizator | `429` + `Retry-After` |
| Căutarea | 60/min per utilizator | `429` |
| Atribuirea rolurilor, invitațiile | 30/min per utilizator | `429` |
| Rutele publice (datele instituției pentru ecranul de autentificare) | 120/min per adresă IP | `429` + `Retry-After` |
| Hook-ul furnizorului de identitate | 600/min per adresă IP | `429` |
| Harta de fezabilitate și evaluarea *what-if* | 10/s per utilizator; un semafor global pe nucleele API-ului | `429` + `Retry-After`; interfața trece în modul „verificare la plasare” |
| Propunerile *what-if* | cel mult 2 cereri concurente per utilizator | `429` sau trimitere pe coada micro-solverului |
| Pornirea unei rulări de generare | 5/min per facultate; cel mult o rulare activă per orar | `429`; o a doua rulare activă pe același orar primește `409` |
| Publicarea (completă sau parțială) | 3/min per facultatea orarului, plus serializarea prin lacătul pe semestru | `429` |
| Importurile | 10/h per utilizator; fișier de cel mult 10 MB | `429` / `413` |
| Tokenurile de acțiune | 10/min per IP; cel mult 5 încercări per token | `429`; tokenul se invalidează după 5 eșecuri |
| Fluxurile ICS | 60/h per token; 600/h per IP | `429` |
| Hubul de timp real | 5 conexiuni per utilizator; mesaje de cel mult 32 KB | conexiunea refuzată |
| Mesajele din *threaduri* | 30/min per utilizator | `429` |

### 6.4 Tokenul de acces pe canalul de timp real

Conexiunea WebSocket a hubului SignalR nu poate trimite antetul `Authorization`, deci tokenul de acces ajunge în parametrul `?access_token=` al adresei. Este o abatere documentată de la OWASP ASVS (cerința 8.3.1, date sensibile în *query string*), compensată: parametrul este acceptat doar pe calea hubului, este eliminat din jurnalele proxy-ului, ale API-ului și ale colectorului de telemetrie, iar `Referrer-Policy` este strictă.

### 6.5 Validarea intrărilor și importurile

DTO-urile se validează pe server, pe listă permisă; accesul la date se face exclusiv prin interogări parametrizate; React escapează implicit ieșirea, iar regulile de analiză statică interzic `dangerouslySetInnerHTML`. Importurile au limite de mărime și de rânduri, limite de decompresie pentru fișierele `.xlsx` și nu procesează entitățile externe XML. Erorile se întorc ca `application/problem+json`, fără detalii interne, dar cu un identificator de corelare pe care utilizatorul îl poate transmite la raportarea unei probleme.

### 6.6 Transportul

Tot traficul extern este HTTPS cu TLS 1.2 sau mai nou, cu HSTS. Conexiunile spre PostgreSQL folosesc TLS cu verificarea completă a certificatului (`verify-full`). Redis rămâne în rețeaua internă, cu parolă și TLS; pentru workerul extern, conexiunile la Redis și la baza de date trec printr-un tunel (WireGuard), cu TLS și liste de acces în Redis.

### 6.7 Dependențele și lanțul de aprovizionare

**Politica de actualizare.** Patch-urile de securitate pentru Next.js, React, .NET și Npgsql se aplică în **cel mult 72 de ore** de la aviz; celelalte actualizări, lunar. Actualizările automate deschid cererile de integrare, iar integrarea continuă rulează `npm audit` și `dotnet list package --vulnerable` și eșuează la vulnerabilități ridicate sau critice fără excepție documentată. Fișierele de blocare a versiunilor sunt versionate, instalarea în CI folosește modul blocat, iar registrele de pachete sunt doar cele oficiale. O dependență nouă trece prin revizie: licență, întreținere, mărime, alternative în biblioteca standard.

**Lanțul de aprovizionare** (Figura 11.5): acțiunile din CI sunt fixate pe SHA și au permisiuni minime implicite; imaginile de bază sunt fixate pe *digest*, iar imaginile .NET sunt minimale (fără *shell*) și rulează ca utilizator neprivilegiat; fiecare *release* primește un inventar al componentelor (SBOM, format CycloneDX), pentru componentele .NET și npm, atașat imaginii; imaginile se semnează fără cheie de lungă durată, cu identitatea OIDC a fluxului de CI, iar deploy-ul verifică semnătura și proveniența înainte de pornire.

```mermaid
flowchart LR
    PR["Pull request<br/>revizie obligatorie"] --> CI["CI: acțiuni fixate pe SHA<br/>permisiuni minime"]
    CI --> SC["Verificări: analiză statică,<br/>secrete, dependențe, licențe"]
    SC --> BLD["Build reproductibil<br/>imagini de bază fixate pe digest<br/>imagini minimale, non-root"]
    BLD --> SB["SBOM CycloneDX"]
    BLD --> SCN["Scanarea imaginilor"]
    SB --> SIG["Semnare fără cheie (OIDC)<br/>și atestarea provenienței"]
    SCN --> SIG
    SIG --> REG["Registrul de imagini<br/>imagine + SBOM + atestare"]
    REG --> VER{"Semnătura și proveniența<br/>sunt valide?"}
    VER -- da --> DEP["Deploy pe preproducție,<br/>apoi în producție, cu aprobare"]
    VER -- nu --> STOP["Deploy refuzat, alertă"]
```

*Figura 11.5 — Controalele de integritate ale lanțului de aprovizionare, de la cererea de integrare la deploy.*

## 7. Secretele

Niciun secret nu stă în repository sau în imaginile de container. Secretele de rulare ale nodurilor cu containere sunt *Docker secrets* montate ca fișiere și citite prin furnizorul `KeyPerFile` al configurării .NET, cu sursa în fișiere criptate (SOPS), decriptate doar pe mașină, la deploy; aplicația web găzduită folosește variabilele de mediu criptate ale platformei de găzduire; secretele pipeline-ului stau în mediile protejate ale CI-ului, cu aprobare pentru producție și autentificare OIDC spre registrul de imagini și spre semnare. Mediile CI sunt restrânse la ramura principală, iar credențialul de administrare al bazei de date (folosit doar la pregătirea ei) stă într-un mediu separat, cu aprobare, pe care deployul automat nu îl poate citi. Detaliile de configurare sunt în [Instalare și operare](12-instalare-si-operare.md).

*Tabelul 11.7 — Inventarul secretelor și rotația lor.*

| Secret | Folosit de | Rotație |
|--------|------------|---------|
| Parolele rolurilor `genesis_api`, `genesis_worker`, `genesis_migrator` | API, worker, pipeline | la 90 de zile și la plecarea unei persoane cu acces |
| Parolele utilizatorilor Redis | API, worker | la 90 de zile |
| Cheia API a furnizorului de email (doar trimitere, restrânsă la domeniu) | API | la 180 de zile |
| Secretul de semnare al webhookurilor furnizorului de email | API | odată cu cheia API |
| Cheia privată VAPID a notificărilor push (perechea publică e servită prin `GET /push/vapid-public-key`) | API | doar la compromitere: o pereche nouă invalidează toate abonamentele push, iar dispozitivele trebuie reabonate |
| Cheia HMAC a tokenurilor de acțiune (cu `kid`) | API | la 90 de zile; cheia veche validează până la expirarea tokenurilor emise (cel mult 7 zile) |
| Cheia de semnare JWT a furnizorului de identitate | furnizorul de identitate | după politica furnizorului; API-ul preia cheia nouă din JWKS fără repornire |
| Secretele aplicației OAuth la Entra ID sau Google (doar la o instituție cu SSO) | furnizorul de identitate | după politica universității, înainte de expirare |
| Certificatele TLS interne | API, worker, Redis | anual |
| Cheile depozitului de backup și cheia de criptare a copiilor | jobul de backup | anual; cheia veche se păstrează pentru restaurarea copiilor vechi |
| Cheia publică `anon` a furnizorului | aplicația web | publică prin natura ei, nu este secret |
| Cheia `service_role` a furnizorului | — | nu se folosește și nu se distribuie |

## 8. Protecția datelor personale (GDPR)

### 8.1 Rolurile și temeiul prelucrării

Universitatea este **operatorul** datelor, iar furnizorii de infrastructură (baza de date și autentificarea, găzduirea aplicației web, mașinile virtuale, emailul) sunt **persoane împuternicite**, cu acorduri de prelucrare (DPA) semnate de universitate (art. 4 și 28 din Regulamentul (UE) 2016/679 [European Parliament and Council of the European Union, 2016]). Temeiul prelucrărilor operaționale este îndeplinirea unei sarcini de interes public — organizarea procesului didactic, art. 6 alin. (1) lit. (e) — pentru universitățile de stat, respectiv interesul legitim, lit. (f), pentru cele private. Responsabilul cu protecția datelor al universității validează registrul, evaluarea de impact și retențiile; cele care nu sunt fixate prin cerințe sunt propuneri ale proiectării.

Datele se găzduiesc în UE: baza de date și autentificarea în regiunea Frankfurt, mașinile virtuale în Germania sau Finlanda, domeniul de trimitere a emailurilor în regiunea Irlanda. Pentru accesul de la distanță al unor furnizori din afara UE, acordurile trebuie să includă clauze contractuale standard sau să se bazeze pe decizia de adecvare aplicabilă.

### 8.2 Registrul activităților de prelucrare

*Tabelul 11.8 — Registrul activităților de prelucrare, sintetic.*

| Activitate | Date | Retenție propusă |
|------------|------|------------------|
| Conturi și autentificare | nume, email instituțional, roluri, evenimente de autentificare | contul: până la dezactivare plus un an; evenimentele: cel mult 90 de zile |
| Planificarea orarului | afilieri, disponibilitate, indisponibilități și motivul lor opțional | motivele: șterse la arhivarea semestrului |
| Publicarea orarului | numele și titlul profesorului; apartenența la grupă (doar cu cont) | orarul publicat: păstrat la arhivare, doar în citire |
| Coordonarea conflictelor | mesaje, propuneri, voturi, motivări | mesajele: anonimizate după perioada stabilită de universitate (ipoteza de lucru: 2 ani după arhivare); deciziile: în audit |
| Notificări și email | email, preferințe, starea livrării | conținutul trimis: 90 de zile |
| Securitate și audit | IP și agentul utilizatorului în jurnalele tehnice; actorul și acțiunea în audit | jurnalele tehnice: 30 de zile; auditul: cât semestrul arhivat |
| Abonamente de calendar | tokenul fluxului, orarul | până la revocare sau arhivare |
| Notificări push (`push_subscription`) | adresa serviciului de push al browserului și cheile publice ale dispozitivului, eticheta dispozitivului, data ultimei livrări reușite; conținutul notificării e minim (titlul și legătura), fără datele altor persoane | până la revocarea dispozitivului, la respingerea abonamentului de serviciul de push (`404`/`410`), la dezactivarea contului sau după 180 de zile fără livrare reușită |
| Validarea cu utilizatorii (pilot) | răspunsuri la chestionare, timpi pe sarcină, observații | anonimizate la colectare; temei: consimțământul, lit. (a) |

### 8.3 Minimizarea

- **Studenții** își văd orarul doar din cont; contul lor conține numele, emailul instituțional și grupa.
- **Instantaneele de generare** conțin doar identificatori și numere, fără nume; workerul, inclusiv cel extern, nu primește date personale, iar un test de contract respinge orice câmp text nepermis.
- **Nu există pagini publice de orar**, deci nici una de tipul „orarul profesorului X”, care ar permite urmărirea locației unei persoane.
- **Motivul unei indisponibilități** este opțional și vizibil doar secretariatelor; interfața oferă categorii neutre („conferință”, „motiv personal”) și avertizează să nu se introducă date medicale, pentru a evita categoriile speciale de date (art. 9).
- **Jurnalul de audit** indică obiectele prin identificatori și nu copiază corpurile mesajelor, ca anonimizarea mesajelor să nu fie anulată de jurnal.
- **Telemetria** nu primește corpul cererilor; colectorul elimină tokenurile din adrese și anonimizează ultimul octet al adreselor IP.

### 8.4 Drepturile persoanelor vizate

| Drept | Cum se exercită în platformă |
|-------|------------------------------|
| Acces și portabilitate (art. 15, 20) | export „datele mele”, asincron și auditat: `POST /exports` cu `kind = user_data` |
| Pentru un cont dezactivat | cererea vine prin DPO și o execută administratorul: exportul cu identificatorul utilizatorului și cu referința cererii ca motiv; ambele operații sunt auditate |
| Ștergere (art. 17) | anonimizarea contului: `POST /users/{id}/anonymize`, cu motiv obligatoriu; ștergerea preferințelor, a tokenurilor și a abonamentelor push; anonimizarea mesajelor la termenul de retenție, ca job de sistem |
| Limitele ștergerii | orarele publicate, deciziile formale și auditul se păstrează, fiind necesare sarcinii de interes public (art. 17 alin. (3)) |

Algoritmul propune orare, dar fiecare orar este verificat și publicat de un secretariat; proiectarea consideră deci că nu există o decizie bazată exclusiv pe prelucrare automată în sensul art. 22, aspect de confirmat cu DPO-ul universității.

### 8.5 Evaluarea de impact

Prelucrarea nu cuprinde categorii speciale de date, nu monitorizează sistematic persoane și nu are amploarea care ar face o DPIA evident obligatorie (art. 35). Ea combină însă o tehnologie nouă, împuterniciți din afara universității și publicarea unor date despre angajați. Se recomandă de aceea o DPIA voluntară înainte de pilot, construită pe cinci riscuri pentru persoane — urmărirea locației unui profesor din orarul publicat, dezvăluirea unor date de sănătate prin motivul indisponibilității, expunerea opiniilor din discuțiile de conflict, accesul neautorizat la conturi și accesul din afara UE prin furnizori —, toate reduse la risc scăzut prin măsurile de mai sus.

### 8.6 Incidentele

O încălcare a securității datelor personale se notifică autorității de supraveghere (ANSPDCP) fără întârzieri nejustificate și, dacă este posibil, în cel mult 72 de ore de la constatare (art. 33), iar persoanelor vizate când riscul pentru ele este ridicat (art. 34). Pentru ca termenul să rămână realizabil, contractele cer împuterniciților să notifice universitatea în cel mult 24 de ore. Figura 11.6 prezintă procedura.

```mermaid
flowchart TD
    subgraph IT["Administratorul IT"]
        D["Detectare<br/>alertă, raport intern, notificare de la un împuternicit"]
        C["Izolare și remediere<br/>rotația secretelor, revocarea sesiunilor și a tokenurilor"]
        M{" "}
        G["Registrul incidentelor<br/>fapte, efecte, măsuri"]
        L["Analiză după incident<br/>actualizarea modelului de amenințări"]
    end
    subgraph DPO["Responsabilul cu protecția datelor"]
        T["Triere în cel mult 4 h<br/>împreună cu administratorul IT"]
        Q{"Sunt implicate<br/>date personale?"}
        E["Evaluarea riscului pentru persoane<br/>categorii, volum, consecințe"]
        R{"Risc pentru drepturile<br/>persoanelor?"}
        N["Notificarea autorității<br/>în cel mult 72 h"]
        H{"Risc ridicat?"}
        P["Informarea persoanelor vizate"]
    end
    D --> T --> C --> Q
    Q -- nu --> M
    Q -- da --> E --> R
    R -- nu --> M
    R -- da --> N --> H
    H -- da --> P --> M
    H -- nu --> M
    M --> G --> L
```

*Figura 11.6 — Gestionarea unui incident de securitate cu date personale. Rombul fără etichetă unește ramurile înainte de registrul incidentelor.*

## 9. Auditul

Auditul răspunde cerinței N-05: cine a mutat ce, cine a aprobat o forță majoră și de ce.

### 9.1 Ce se jurnalizează

- modificările orarului: mutări, blocări, versiuni, rulări, publicări (inclusiv cele parțiale) și permisiunile SG de publicare parțială, cu motivarea;
- ciclul *threadurilor* de conflict: propuneri, voturi cu canalul lor (aplicație sau email), escaladări, deciziile SG, aplicarea atomică în contextul de sistem;
- deciziile de forță majoră, cu nota lor — opțională la aprobare, obligatorie la respingere și la revocare;
- modificările datelor de planificare;
- evenimentele de identitate: invitații, legarea conturilor, atribuirea și retragerea rolurilor;
- accesele sensibile: descărcarea unui instantaneu de generare, exportul auditului, exportul datelor proprii sau ale unui cont dezactivat, anonimizarea unui cont.

### 9.2 Structura evenimentului

Fiecare eveniment (`audit_event`) are momentul, actorul, entitatea, acțiunea, diferența și un identificator de corelare care îl leagă de urma de execuție (*trace*) a cererii și de jobul de fundal. Trei câmpuri răspund direct amenințărilor de negare:

| Câmp | Rol |
|------|-----|
| `on_behalf_of` | persoana în numele căreia se acționează (de exemplu, profesorul a cărui disponibilitate o completează un SF) |
| `context` | contextul de sistem: aplicarea unei propuneri, escaladarea, rularea de generare |
| `channel` | canalul acțiunii: aplicația, tokenul din email sau sistemul |

Adresa IP nu se păstrează în audit, ci doar în jurnalele tehnice, timp de 30 de zile.

### 9.3 Imuabilitatea

Imuabilitatea are trei niveluri:

1. **Drepturi.** Rolurile aplicației au doar drept de inserare pe tabela de audit; drepturile de modificare și ștergere le sunt revocate, iar proprietarul tabelei nu este folosit de procesele aplicației. Ștergerea odată cu un semestru arhivat se face doar prin procedura de retenție. Un *trigger* al bazei de date refuză orice `UPDATE`, `DELETE` sau `TRUNCATE` pe jurnal, chiar și proprietarului tabelei, în afara contextului de retenție, ca jurnalul să rămână *append-only* și față de rolul de migrare.
2. **Sigiliul zilnic.** Un job zilnic calculează amprenta SHA-256 a evenimentelor zilei, înlănțuită cu amprenta zilei anterioare, și o scrie într-o tabelă de sigilii și într-o arhivă externă cu blocarea obiectelor (*write once, read many*). Sigiliul zilnic, în locul unui lanț pe fiecare rând, evită serializarea inserărilor concurente, dar face detectabilă orice alterare a unei zile sigilate.
3. **Atomicitatea.** Evenimentul de audit al unei operații critice se scrie în aceeași tranzacție cu operația: dacă scrierea lui eșuează, operația nu are loc.

Auditul se păstrează cât semestrul arhivat; la dezactivarea unui cont, identificatorul actorului rămâne, pentru că responsabilitatea deciziilor este scopul jurnalului. Accesul la audit urmează matricea din §4.3, iar exportul auditului este el însuși un eveniment de audit.

## 10. Verificarea securității

### 10.1 Verificările automate

*Tabelul 11.9 — Verificările de securitate automate.*

| Tip | Instrumente | Când | Prag de blocare |
|-----|-------------|------|-----------------|
| Analiză statică (SAST) | CodeQL (C#, TypeScript); Semgrep cu reguli proprii: fără SQL concatenat, fără `dangerouslySetInnerHTML`, fără endpoint-uri anonime în afara listei, fără `set_config` în afara interceptorului | la fiecare cerere de integrare | constatări ridicate sau critice |
| Secrete | scanarea secretelor, cu protecție la *push* | la fiecare *push* | orice secret detectat |
| Dependențe | actualizări automate, `npm audit`, `dotnet list package --vulnerable`, verificarea licențelor | la fiecare cerere de integrare și zilnic | vulnerabilități ridicate sau critice |
| Imagini | scanarea vulnerabilităților în imaginile `api`, `worker`, `web` | la build și zilnic | vulnerabilități critice remediabile |
| Analiză dinamică (DAST) | OWASP ZAP: scanare de bază la fiecare deploy pe preproducție; scanare activă săptămânală, autentificată pe fiecare rol | preproducție | constatări ridicate |
| Antete și cookie-uri | teste end-to-end care verifică CSP, HSTS, atributele cookie-urilor și lipsa încălcărilor CSP | preproducție | orice abatere |
| Configurația furnizorului | consilierul de securitate al furnizorului bazei de date (RLS, schemă expusă) | săptămânal | orice constatare pe schema `genesis` |

### 10.2 Testele de autorizare și ale politicilor RLS

Matricea de permisiuni generează teste de integrare care rulează API-ul pe o bază PostgreSQL reală, în container, cu tokenuri semnate de o cheie de test publicată printr-un JWKS de test: pentru fiecare combinație, testul verifică codul de stare (`2xx`, `403` sau `404`) și, la scrieri, că baza nu s-a modificat când accesul a fost refuzat. Testele RLS **ocolesc deliberat API-ul** și rulează direct în PostgreSQL, cu rolurile reale, ca să demonstreze că stratul secundar funcționează chiar dacă primul are un defect. Ele verifică, între altele, că o scriere cu contextul facultății A pe o plasare a facultății B este refuzată; că fără context orice scriere sensibilă este refuzată; că un context de sistem nu permite scrierea pe obiecte din afara propunerii; că workerul nu poate scrie în versiunea altei rulări; că rolurile `anon` și `authenticated` nu văd nimic din schema `genesis`; că niciun tabel nu are `FORCE ROW LEVEL SECURITY`, iar gărzile funcționează și refuză scrierea când nu găsesc rândurile necesare. Strategia completă este în [Testare și evaluare](13-testare-si-evaluare.md).

### 10.3 Corespondența cu OWASP ASVS

Ținta de verificare este nivelul 2 al OWASP ASVS 4.0.3 [OWASP Foundation, 2021], potrivit aplicațiilor care prelucrează date personale și au funcții de business cu impact. Tabelul 11.10 leagă capitolele standardului de măsurile descrise mai sus.

*Tabelul 11.10 — Corespondența capitolelor ASVS 4.0.3 cu măsurile platformei.*

| Capitol ASVS | Cum este acoperit |
|--------------|-------------------|
| 1 · Arhitectură și modelarea amenințărilor | modelul STRIDE, revizuit la fiecare decizie de arhitectură nouă; autorizarea doar în API, RLS ca strat secundar |
| 2 · Autentificare | email și parolă sau cod pe email, doar de pe domeniile permise; parole de minimum 12 caractere, fără parole compromise; limitarea încercărilor și a trimiterilor de cod; MFA obligatoriu pentru administrare și SG |
| 3 · Sesiuni | tokenul de reîmprospătare revocat la deconectare; `HttpOnly` lipsește intenționat în varianta implicită (abatere compensată de CSP), prezent în BFF; validarea JWT cu listă permisă de algoritmi |
| 4 · Controlul accesului | politici și verificări pe resursă; roluri de bază de date dedicate; RLS *fail closed*; Bearer în loc de cookie (fără CSRF); MFA pentru administrare |
| 5 · Validare și codificare | validarea DTO-urilor; escaparea implicită în React și *Trusted Types*; interogări parametrizate; importuri fără entități externe XML |
| 6 · Criptografie stocată | HMAC-SHA-256 și SHA-256 pentru tokenuri; generatorul criptografic al platformei; gestiunea și rotația secretelor |
| 7 · Erori și jurnalizare | fără credențiale și tokenuri în jurnale; jurnalizarea autentificărilor și a refuzurilor; audit doar cu inserare, sigilat; erori generice |
| 8 · Protecția datelor | `Cache-Control: no-store` (citirile cu `ETag`: `private, no-cache`); tokenul de acțiune în fragment și în corpul cererii; abaterea documentată a tokenului SignalR în adresă; export „datele mele” |
| 9 · Comunicații | HTTPS și HSTS; TLS `verify-full` spre PostgreSQL; tunel pentru workerul extern |
| 10 · Cod malițios | imagini semnate și verificate la deploy; SBOM; inventarul DNS al domeniului |
| 11 · Logica de business | stările *threadurilor* și ale versiunilor verificate pe server; o rulare activă per orar; lacătul pe semestru, `If-Match`, constrângerea de excludere |
| 12 · Fișiere și resurse | limite de mărime, de rânduri și de decompresie la importuri |
| 13 · API | contract OpenAPI și validare pe server; Bearer; tokenurile ICS ca singură excepție de token în adresă |
| 14 · Configurare | build și deploy automatizate și repetabile; politica de 72 de ore; fără moduri de depanare în producție; antetele de securitate; CORS pe listă permisă |

Acoperirea este, în acest stadiu, de proiectare. ASVS a ajuns între timp la versiunea 5.0, cu o structură diferită; corespondența se actualizează dacă auditul universității cere versiunea nouă.

### 10.4 Testul de penetrare

Înainte de pilotul cu date reale, o echipă independentă de dezvoltatori efectuează un test de penetrare pe perimetrul ASVS nivel 2, cu accent explicit pe logica de business: votul și tokenurile de acțiune, forța majoră, aplicarea propunerilor între facultăți, publicarea concurentă, izolarea facultăților și workerul extern. Constatările critice și ridicate se remediază și se retestează înainte de lansare; cele medii intră în plan, cu termen. Testul se repetă la schimbări majore de arhitectură și cel puțin anual.

> **Stadiu:** data testului de penetrare, perimetrul efectiv, constatările pe severitate și starea remedierii se completează după implementare.

## 11. Rezumat

- **Autentificarea** depinde doar de un JWT OIDC standard, validat local cu chei asimetrice și listă permisă de algoritmi; rolurile se încarcă din baza aplicației, nu din token, deci retragerea unui rol are efect imediat. Se acceptă doar adrese de pe domeniile instituției; personalul intră doar prin invitație, iar studenții se înscriu singuri, dar nu văd niciun orar până nu îi leagă secretariatul de o grupă.
- **Autorizarea** este centralizată în API, pe trei niveluri (endpoint, resursă, câmp), cu refuz implicit; matricea de permisiuni este și generator de teste.
- **Apărarea în adâncime** face ca separarea facultăților și garanția împotriva dublei rezervări să nu depindă de corectitudinea API-ului: schema `genesis` neexpusă, roluri de bază de date fără privilegii de ocolire, RLS *fail closed* pe tabelele sensibile, contexte de sistem verificate în bază, scrieri în registrul de angajamente serializate pe semestru și constrângerea de excludere.
- **Votul din email** folosește tokenuri opace, de unică folosință, cu un singur scop, purtate în fragmentul adresei și confirmate explicit.
- **Protecția datelor** este o proprietate a proiectării: niciun orar fără cont, instantanee fără date personale, găzduire în UE, retenții definite, DPIA voluntară.
- **Auditul** este imuabil, sigilat zilnic și scris în aceeași tranzacție cu operația.
- **Riscurile reziduale** acceptate sunt trei și au o cale de reducere documentată; verificarea pe implementare se face prin testele automate, scanările dinamice și testul de penetrare dinaintea pilotului.
