# Modelul de date

Capitolul descrie datele platformei GENESIS 2.0 pe cele trei niveluri clasice — conceptual, logic și fizic — și arată cum sunt impuși, chiar în baza de date, invarianții de care depinde corectitudinea orarelor. Conține diagramele entitate–relație pe zone, rolul entităților principale, organizarea în schema `genesis`, registrul de angajamente cu constrângerea lui de excludere, reprezentarea măștii de săptămâni, snapshot-urile rulărilor, invarianții, auditul și istoricul, precum și securitatea la nivel de rând folosită ca apărare în adâncime. Capitolul se sprijină pe arhitectura din [Arhitectura](04-arhitectura.md) (modulele care dețin tabelele, tranzacțiile, concurența) și pe modelul de recurență din [Algoritmul](06-algoritmul.md); termenii de domeniu (serie, formație, cuplaj, forță majoră) sunt definiți în [Prezentare](01-prezentare.md).

Abrevieri: **SG** — secretariatul general; **SF** — secretariatul unei facultăți; **RLS** — securitatea la nivel de rând (*Row Level Security*); **GiST** și **GIN** — indexurile generalizate de căutare pe arbore, respectiv inversate, din PostgreSQL.

> **Stadiu:** modelul este proiectat complet, inclusiv DDL-ul tabelelor critice, care a fost validat pe PostgreSQL 18 cu un set de scenarii de verificare. Fragmentele SQL din capitol sunt schițe de proiectare; volumele și duratele citate sunt estimări, nu măsurători.

## 1. Principii și convenții

### 1.1 Sistemul de gestiune

Baza de date este **PostgreSQL**: versiunea 18 la instalarea găzduită de universitate și versiunea oferită de Supabase în varianta cloud. Alegerea se sprijină pe trei capabilități pe care puține sisteme relaționale le oferă împreună: tipurile interval (`tstzrange`) cu operatorul de suprapunere `&&`, constrângerile de excludere peste indexuri GiST și securitatea la nivel de rând [The PostgreSQL Global Development Group, 2025a]. La ele se adaugă tipul `jsonb`, indexabil GIN, folosit pentru dotările sălilor și pentru parametrii regulilor.

Proiectul **nu folosește funcții exclusive PostgreSQL 18**, pentru că instanța Supabase poate rula o versiune anterioară: identificatorii se generează în aplicație, nu în baza de date; constrângerile temporale `WITHOUT OVERLAPS` nu se folosesc; excluderea nu se pune pe un tabel partiționat. Sunt necesare două extensii de încredere, instalabile și în Supabase: `btree_gist`, care permite egalitatea pe `text` și `uuid` în același index GiST cu suprapunerea de intervale, și `pg_trgm`, pentru căutarea după fragmente de nume.

### 1.2 Schema `genesis`

Toate tabelele aplicației stau în schema **`genesis`**, nu în `public`. Motivul ține de Supabase: schema `public` este expusă automat prin interfața de date generată (PostgREST), cu cheia publică `anon`, iar o tabelă creată acolo fără RLS ar deveni accesibilă din internet. Schema `genesis` nu este listată printre schemele expuse, iar rolurile publice nu primesc niciun drept asupra ei.

| Schemă | Conținut | Proprietar | Acces |
|--------|----------|------------|-------|
| `genesis` | tabelele, vederile, funcțiile și *triggerele* aplicației | `genesis_migrator` | `genesis_api`, `genesis_worker` (§17) |
| `genesis_meta` | istoricul migrațiilor | `genesis_migrator` | doar `genesis_migrator`; rolurile de rulare nu au acces |
| `hangfire` | tabelele cozii de joburi | `genesis_migrator` | `genesis_api`, `genesis_worker`; fără RLS (date interne, fără date personale) |
| `auth` | conturile furnizorului de identitate | furnizorul de identitate | niciun acces din aplicație; legătura se face doar prin identificatorul utilizatorului |
| `public` | nefolosită | — | fără obiecte ale aplicației |

### 1.3 Convenții de denumire și de tipuri

- **Denumiri în engleză**, în `snake_case`, tabelele la singular (`meeting_series`, `conflict_proposal`); termenii de domeniu fără echivalent exact au o denumire fixă (formația este `component_section`, cuplajul este audiența unei oferte, `offering_audience`).
- **Chei primare** `uuid` în versiunea 7, generate în aplicație (`Guid.CreateVersion7()` în .NET): prefixul temporal face inserările aproape secvențiale în indexul B-tree, iar identificatorul este cunoscut înainte de inserare, deci un agregat întreg se poate construi în memorie și salva o singură dată.
- **Enumerările** sunt coloane `text` cu `CHECK (… IN (…))`, nu tipuri `ENUM`, a căror extindere ar cere o migrație separată. Un `CHECK` evaluat la `NULL` este considerat satisfăcut, deci condițiile care trebuie să respingă valorile lipsă se scriu explicit.
- **Coloanele comune**: toate tabelele au `created_at`, `updated_at`, `created_by` (cu câteva excepții motivate, de exemplu jurnalul de audit, care doar crește). Tabelele editate concurent folosesc coloana de sistem `xmin` ca token de concurență optimistă, expus de API ca `ETag`.

| Tip | Folosit pentru | Justificare |
|-----|----------------|-------------|
| `bigint` | măștile de săptămâni | bitul *k−1* este săptămâna didactică *k*; 63 de biți utili; operațiile pe biți sunt native (§11) |
| `tstzrange` | ocuparea efectivă, indisponibilitățile datate | operatorul `&&` și indexul GiST verifică suprapunerea în timp logaritmic; intervalele sunt semideschise, `[început, sfârșit)`, deci două ore consecutive nu se ating |
| `jsonb` cu GIN | dotările sălilor, parametrii regulilor, obiectul forței majore, rezultatele *what-if* | forma variază pe tip; condițiile de conținere (`@>`) sunt servite de GIN |
| `timestamptz` | momentele concrete | stocat în UTC, afișat în fusul instituției |
| `date`, `time(0)` | ziua unei ocurențe, ora din șablonul săptămânal | o zi didactică nu are fus; ora de start este aliniată prin `CHECK` la pasul de 5 minute al motorului |
| `uuid[]` | listele de serii, ocurențe și facultăți atinse de o propunere | citite de politicile RLS și indexate GIN |
| `bytea` | snapshot-ul comprimat al unei rulări, amprentele tokenurilor | conținut binar |

### 1.4 Timpul în patru reprezentări

Modelul folosește patru reprezentări ale timpului, fiecare la nivelul ei de abstractizare:

1. **săptămâna didactică** (1…N, N ≤ 63) — unitatea măștilor; vacanțele nu au rânduri, deci numerotarea nu se strică;
2. **șablonul săptămânal** (ziua săptămânii, ora de start, durata) — ce plasează motorul;
3. **data didactică** — ziua concretă a unei ocurențe, rezultată din lunea săptămânii și ziua din șablon;
4. **momentul absolut** (`timestamptz`, în UTC).

Trecerea la momentul absolut se face o singură dată, la materializarea ocurențelor, cu fusul orar al instituției (implicit `Europe/Bucharest`): un curs de marți la 11:30 rămâne la 11:30 ora locală și după trecerea la ora de iarnă, deși în UTC se mută cu o oră. Motorul nu vede deloc momente absolute; ele apar doar în registrul de angajamente, unde trebuie comparate cu rezervările SG și cu indisponibilitățile datate.

## 2. Modelul conceptual

### 2.1 Coloana vertebrală

Diagrama de ansamblu prezintă entitățile principale și asocierile dintre ele, fără atribute.

```mermaid
erDiagram
    faculty ||--o{ program : ofera
    program ||--o{ student_group : "se imparte in"
    program ||--o{ course : "are in plan"
    course ||--o{ course_offering : "se preda ca"
    semester ||--o{ course_offering : "in"
    course_offering ||--|{ offering_audience : "livrata catre"
    student_group ||--o{ offering_audience : "urmeaza"
    course_offering ||--|{ offering_component : "are"
    offering_component ||--|{ component_section : "formatii"
    component_section ||--|{ meeting_series : "se plaseaza ca"
    teacher }|--o{ component_section : "preda"
    student_group }|--o{ component_section : "in formatie"
    faculty ||--o{ timetable : "are"
    semester ||--o{ timetable : "pentru"
    timetable ||--o{ timetable_version : versiuni
    timetable_version ||--o{ placement : contine
    meeting_series ||--o{ placement : "plasata in"
    room ||--o{ placement : gazduieste
    timetable ||--o{ generation_run : rulari
    meeting_series ||--o{ session_occurrence : ocurente
    session_occurrence |o--o{ commitment : angajeaza
    room |o--o{ commitment : "ocupata prin"
    teacher |o--o{ commitment : "ocupat prin"
    student_group |o--o{ commitment : "ocupata prin"
    booking |o--o{ commitment : angajeaza
    constraint_override |o--o{ commitment : "permite"
    conflict_thread ||--o{ conflict_proposal : propuneri
    conflict_thread |o--o{ constraint_override : justifica
    app_user ||--o{ role_assignment : "are"
    app_user |o--o| teacher : este
    building ||--o{ room : contine
    semester ||--|{ teaching_week : "are"
```

Modelul are o „coloană vertebrală” care leagă planul de învățământ de ocuparea efectivă a resurselor:

**disciplină → ofertă → componentă → formație → serie de întâlniri → plasare → ocurență → angajament**

Fiecare pas adaugă exact o decizie, luată de un actor diferit sau într-un moment diferit:

| Pas | Tabel | Ce fixează | Exemplu |
|-----|-------|------------|---------|
| disciplina | `course` | ce se predă, după planul de învățământ | „Statistică”, anul 2, semestrul I, 2 ore de curs și 1 de seminar pe săptămână |
| oferta | `course_offering` | *când* se predă (semestrul, perioada de predare) și *cine o deține* (facultatea inițiatoare) | „Statistică” în semestrul I, perioada întreagă de 14 săptămâni |
| componenta | `offering_component` | *ce cere planul*: tipul activității, numărul și durata ședințelor, tipurile de sală admise | curs: 14 ședințe × 80 min; seminar: 7 ședințe × 80 min |
| formația | `component_section` | *cine cu cine*: grupele și profesorii | cursul pentru o serie de patru grupe, 108 studenți; câte o formație de seminar pe grupă |
| seria de întâlniri | `meeting_series` | *cum se repetă* activitatea, prin tiparul de săptămâni derivat determinist din plan | seminarul unei grupe, o dată la două săptămâni |
| plasarea | `placement` | *unde și la ce oră*, într-o versiune anume a orarului | joi, 10:00, sala 321, săptămânile impare |
| ocurența | `session_occurrence` | *data concretă*, la publicare | joi, 12 noiembrie, 10:00–11:20 |
| angajamentul | `commitment` | *ocuparea resursei*, cu garanția bazei de date | sala 321 ocupată în intervalul respectiv |

Seria de întâlniri este unitatea pe care o plasează algoritmul (gena), iar plasarea este alela ei într-o versiune dată.

### 2.2 Versiune și realitate

Decizia conceptuală cu cele mai multe consecințe este separarea dintre **versiune** și **realitate**. Versiunile unui orar (`timetable_version`, împreună cu plasările lor) sunt multiple, editabile și private facultății; ocurențele și angajamentele sunt unice, materializate și comune întregii universități. **O versiune de lucru nu ocupă nimic**: ocuparea apare doar prin publicare. Această separare face posibil lucrul simultan al facultăților (R-19): fiecare își generează și ajustează orarul pe propriile versiuni, iar ocuparea externă pe care o vede o facultate când generează este exact mulțimea angajamentelor active ale celorlalte părți în momentul construirii snapshot-ului (§13). Publicarea reverifică această mulțime pe starea curentă, sub un lacăt pe semestru ([Arhitectura](04-arhitectura.md#62-publicarea-serializată)).

### 2.3 Zonele modelului

Entitățile sunt grupate în opt zone. O zonă poate cuprinde tabelele mai multor module ale API-ului, dar fiecare tabel are cel mult un modul proprietar, singurul care îl scrie. Schema documentată are 63 de tabele și 117 politici RLS (dintre care 45 sunt politicile permisive `api_all` ale rolului API-ului; adresele studenților fără cont, din `pending_student_membership`, sunt limitate la facultatea grupei, iar tabelele unei facultăți și cele ale ofertelor ei, la facultatea care le deține).

| Zonă | Module proprietare | Secțiune |
|------|--------------------|----------|
| Spații, rezervări, angajamente | `Spaces` (clădiri, săli, dotări, compoziție), `Bookings` (`booking`, `commitment`) | §3, §12 |
| Calendar academic | `Calendar` | §4 |
| Structură academică și cuplaje | `Academic` | §5 |
| Orare, versiuni, plasări, rulări | `Timetabling` (orare, versiuni de lucru, plasări, rulări, snapshot-uri, outbox-ul joburilor, profilurile motorului), `Publishing` (ocurențe, reconciliere, tranzițiile de publicare) | §6 |
| Restricții și forță majoră | `Rules` (`scheduling_rule`), `Overrides` (`constraint_override`, `override_approval`) | §7 |
| Profesori și disponibilitate | `Availability` | §8 |
| Conflicte | `Conflicts` | §9 |
| Identitate, notificări, audit, schimb de date (15 tabele) | `Identity`, `Notifications`, `Audit`, `Exchange`; `idempotency_request` aparține infrastructurii API-ului | §10 |

Diagramele din secțiunile următoare omit coloanele comune (`created_at`, `updated_at`, `created_by`).

## 3. Spații: clădiri, săli, rezervări

```mermaid
erDiagram
    building ||--o{ room : contine
    room ||--o{ commitment : "e ocupata de"
    room ||--o{ booking : "rezervata prin"
    booking ||--o{ commitment : "genereaza"
    room ||--o{ room_composition : "se compune din"
    room_feature_definition ||--o{ room : "descrie dotarea"
    faculty |o--o{ room : "are prioritate pe"

    building {
        uuid id PK
        text code UK
        text name
        text address
        jsonb geo
    }
    room {
        uuid id PK
        uuid building_id FK
        text number
        text name
        int floor
        int capacity
        text room_type
        jsonb features
        uuid priority_faculty_id FK
        text booking_policy
        bool is_active
        bool events_only
    }
    room_feature_definition {
        text key PK
        text label_ro
        text label_en
        text value_type
        jsonb options
    }
    booking {
        uuid id PK
        uuid room_id FK
        text kind
        text pattern_kind
        bigint week_mask
        text status
        timestamptz expires_at
    }
    room_composition {
        uuid whole_room_id PK
        uuid part_room_id PK
    }
    commitment {
        uuid id PK
        text resource_kind
        uuid resource_id
        tstzrange during
        text status
        text source_kind
        uuid override_id FK
    }
```

**Sala** (`room`) are număr, etaj, capacitate și tip (`amphitheatre`, `lecture_room`, `seminar`, `lab`, `computer_lab`, `studio`, `sport`, `virtual`), ceea ce acoperă direct filtrele cerute de secretariate (R-01, R-02). O componentă cere o *mulțime* de tipuri admise, nu un singur tip: un curs poate cere „amfiteatru sau sală de curs”.

- **Dotările** sunt un document `jsonb` validat contra catalogului `room_feature_definition`, de exemplu `{"projector": true, "pcs": 24, "os": "windows", "accessible": true}`. Catalogul este editabil de SG, deci dotările noi nu cer migrații. Un index GIN servește condițiile booleene, iar indexuri pe expresie servesc dotările numerice des filtrate („laborator cu cel puțin 24 de calculatoare”).
- **Prioritatea**: o sală poate fi „acasă” la o facultate (`priority_faculty_id`), cu o politică de rezervare (`open`, `priority`, `restricted`): algoritmul acelei facultăți o preferă, iar celelalte o pot folosi doar dacă politica permite.
- **Sălile doar pentru evenimente** (`events_only`) ies din căutarea de planificare și nu sunt candidate pentru motor; cu `purpose=all` sau `purpose=events`, secretariatul general le vede în registru. O sală care are ocurențe publicate de azi încolo (ziua instituției, în fusul ei orar) sau rezervări de evenimente ori examene, confirmate sau încă reținute, care nu s-au încheiat nu se poate dezactiva, micșora, schimba ca tip sau trece „doar evenimente”: funcția `room_has_published_occurrences` (aceeași formă ca gărzile Calendarului, cu drepturile apelantului) spune dacă există astfel de folosiri, iar API-ul răspunde `409 spaces.room.has_published_occurrences`. O clădire se dezactivează doar după sălile ei (`409 spaces.building.has_active_rooms`), ca fiecare sală să treacă prin verificarea de mai sus, iar o sală dintr-o clădire inactivă nu se reactivează.
- **Sala virtuală** (`virtual`) reprezintă activitățile online: nu are capacitate și **nu creează angajamente de sală** (altfel toate activitățile online s-ar ciocni pe aceeași „sală”), dar creează angajamente pentru profesor și grupă.
- **Sălile divizibile** (un amfiteatru cu perete mobil) se modelează ca trei săli — întregul și cele două jumătăți —, legate în `room_composition`. O sală e parte a cel mult unui întreg (index unic pe `part_room_id`), iar o sală dintr-o compoziție nu se dezactivează până nu e scoasă din ea. Ocuparea întregului scrie angajamente pe întreg și pe fiecare parte, iar ocuparea unei părți scrie pe parte și pe întreg; constrângerea de excludere face restul. Căutarea sălilor libere nu depinde de această oglindire: o sală e ocupată și când e ocupată o parte a ei sau întregul din care face parte.

**Rezervările SG** au un antet, `booking` — punctual (`single`) sau recurent (`weekly`, cu mască de săptămâni) —, din care se generează angajamentele. Tipurile sunt evenimente, examene, mentenanță și rezervări provizorii. Stările antetului sunt `requested` → `held` (provizorie, cu termen de expirare) sau `confirmed`; `pending_resolution` când intervalul acoperă ocurențe publicate și așteaptă rezolvarea într-o discuție; finale `rejected`, `cancelled`, `expired`. Vederea `room_booking` este o simplă vedere peste angajamentele de sală.

Registrul de angajamente, tabelul central al modelului fizic, este descris separat, în §12.

## 4. Calendarul academic

```mermaid
erDiagram
    academic_year ||--|{ semester : are
    semester ||--|{ teaching_week : "e impartit in"
    semester ||--|{ delivery_period : defineste
    semester ||--o{ calendar_exception : are
    semester ||--o{ planning_phase : "planificat pe"
    time_grid ||--o{ program : "e folosita de"

    academic_year {
        uuid id PK
        text label UK
        date start_date
        date end_date
    }
    semester {
        uuid id PK
        uuid academic_year_id FK
        int number
        date start_date
        date end_date
        text status
    }
    teaching_week {
        uuid semester_id PK
        int week_no PK
        date monday
        text parity
    }
    delivery_period {
        uuid id PK
        uuid semester_id FK
        text code
        int first_week
        int last_week
        bigint week_mask
    }
    planning_phase {
        uuid semester_id PK
        int phase_no PK
        text name
        date starts_on
        date ends_on
    }
    calendar_exception {
        uuid id PK
        uuid semester_id FK
        date day
        text kind
        uuid faculty_id FK
        text note
    }
    time_grid {
        uuid id PK
        text name
        jsonb day_window
        jsonb start_times
        int tick_minutes
        smallint session_minutes
    }
```

- **`semester`** stă în interiorul anului său academic (prima și ultima zi pot fi ale anului), iar două semestre ale aceluiași an nu au nicio zi comună: ambele zile de capăt aparțin semestrului, deci un semestru care se termină în ziua în care începe celălalt se suprapune cu el. Regulile sunt păzite în baza de date: suprapunerea de o constrângere de excludere pe intervalul de date al semestrelor unui an (`semester_no_overlap`), încadrarea în an de două declanșatoare, unul pe semestru și unul pe an, care se serializează pe rândul anului, ca o modificare concurentă a datelor anului să nu scape verificării.
- **`teaching_week`** listează doar săptămânile *didactice* (1…14 la un semestru obișnuit), fiecare cu data zilei de luni. La crearea semestrului, săptămânile se propun de luni până luni; o săptămână intră în listă doar dacă are cel puțin o zi lucrătoare din interiorul semestrului care nu e liberă, deci un semestru care începe sâmbătă sau duminică începe săptămâna 1 în lunea care urmează, iar zilele unei săptămâni parțiale care cad în afara semestrului sunt închise, ca zilele libere. Vacanța de iarnă nu are rânduri, deci săptămâna a douăsprezecea rămâne a douăsprezecea didactică. Paritatea (`odd`, `even`) este o coloană generată din numărul săptămânii *din semestru*; se presupune că și modulul al doilea păstrează această numerotare (săptămâna 8 a semestrului este pară), ca programele standard și cele modulare care împart săli și profesori să rămână coerente.
- **`delivery_period`** are implicit trei rânduri pe semestru: `FULL` (săptămânile 1–14), `M1` (1–7) și `M2` (8–14, doar de la 8 săptămâni); SG poate defini altele, ca mulțimi oarecare de săptămâni alese prin clic (cel mult 32 pe semestru). `FULL` e blocată, iar perioadele implicite neatinse urmează numărul de săptămâni al semestrului. O perioadă folosită de o ofertă nu se șterge și nu pierde săptămâni; funcția `delivery_period_in_use` o spune, iar două declanșatoare o impun și la scrieri concurente: adăugarea sau mutarea unei oferte blochează partajat rândul perioadei, iar micșorarea măștii perioadei recitește ofertele după ce a blocat rândul. Masca perioadei (`week_mask`) este folosită direct de motor și de garda plasărilor (§11).
- **`calendar_exception`** reține zilele libere legale sau decise de universitate, eventual doar pentru o facultate (`kind`: `holiday`, `no_teaching` sau `makeup_day`); o zi apare cel mult o dată pe domeniu (universitate sau facultate). Zilele de vacanță din săptămânile parțiale ale unui semestru devin excepții `no_teaching` pentru toată universitatea, weekendul inclus. La materializare, ocurențele care cad în aceste zile devin `holiday` și generează propuneri de recuperare. Din excepții se calculează, pe zi a săptămânii, masca săptămânilor libere a unei facultăți.
- **`semester.status`** ∈ `setup`, `planning`, `teaching`, `archived`. SG deschide planificarea; trecerea în `teaching` este automată, la data de început (ora instituției, cu schimbarea orei de vară), printr-un job programat idempotent; un semestru `archived` este doar citire, garantat de un trigger, iar arhivarea nu se anulează. Un semestru `setup` nu e vizibil celor fără rol.
- **Gărzi în baza de date.** Funcția `semester_has_published_timetable` spune dacă o facultate are o versiune `published` sau `superseded` în semestru (structura calendarului e atunci înghețată), iar `delivery_period_in_use` spune dacă o ofertă folosește o perioadă. Ambele rulează cu drepturile apelantului și se acordă doar rolului API, nu workerului.
- **`planning_phase`** ține fazele planificării, cu intervalul fiecăreia. Sunt șase (0–5), în ordine cronologică (începuturile și sfârșiturile nu merg înapoi, dar ferestrele se pot suprapune), și rămân editabile și după publicare. Sunt îndrumătoare: nu blochează nicio operație, dar alimentează tabloul de bord al SG și notificările de termen ([Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md)).
- **`time_grid`** este grila orară a unui program: fereastra zilnică (de exemplu `08:30–19:20` la licență, `16:30–20:50` la master) și orele de start permise, toate multipli ai pasului (`tick_minutes`) și încadrate în fereastră. `session_minutes` (implicit 80, multiplu de 5, cel mult 720) e durata unei ședințe de predare pe grilă; numărul de ședințe al unei componente se obține din orele nominale săptămânale (de 40 de minute) înmulțite cu săptămânile perioadei și împărțite la această durată. Ferestrele se păstrează ca perechi `[început, sfârșit]` pe zile ISO 1–7. O grilă se poate modifica (modificarea e auditată), dar API-ul nu oferă ștergerea ei, pentru că programele o referă prin `program.time_grid_id`. Facultăți diferite pot avea grile diferite; corelarea se face pe minute, nu pe indici de interval.

## 5. Structura academică și cuplajele

```mermaid
erDiagram
    faculty ||--o{ program : ofera
    faculty |o--o{ department : "gazduieste"
    department |o--o{ course : "asigura predarea"
    department |o--o{ teacher : "include"
    program ||--o{ student_group : "se imparte in"
    student_group |o--o{ student_group : "parinte"
    program ||--o{ course : "listeaza in plan"
    course ||--o{ course_offering : "instantiata ca"
    semester ||--o{ course_offering : "in"
    delivery_period ||--o{ course_offering : "pe perioada"
    faculty ||--o{ course_offering : initiaza
    course_offering ||--|{ offering_audience : "livrata catre"
    student_group ||--o{ offering_audience : "participa la"
    course_offering ||--|{ offering_component : "are"
    offering_component ||--|{ component_section : "formatii"
    component_section ||--|{ section_group : "cu grupele"
    component_section ||--|{ section_teacher : "predata de"
    teacher ||--o{ section_teacher : preda
    component_section ||--|{ meeting_series : "se plaseaza ca"

    program {
        uuid id PK
        uuid faculty_id FK
        text name
        text cycle
        text language
        text study_form
        text calendar_mode
        uuid time_grid_id FK
    }
    student_group {
        uuid id PK
        uuid program_id FK
        uuid academic_year_id FK
        uuid parent_id FK
        text kind
        int study_year
        text label
        int size
    }
    course {
        uuid id PK
        uuid owner_program_id FK
        text code
        text name
        int study_year
        int semester_no
        int ects
        jsonb nominal_weekly_hours
        uuid department_id FK
    }
    course_offering {
        uuid id PK
        uuid course_id FK
        uuid semester_id FK
        uuid initiating_faculty_id FK
        uuid delivery_period_id FK
        text status
    }
    offering_audience {
        uuid offering_id PK
        uuid student_group_id PK
        bool is_primary
        text joint_type
        text status
        uuid accepted_by FK
    }
    offering_component {
        uuid id PK
        uuid offering_id FK
        text activity_type
        int total_sessions
        int session_minutes
        text audience_level
        text_array room_types
        jsonb required_features
        text recurrence_policy
        text parity
        bigint custom_week_mask
    }
    component_section {
        uuid id PK
        uuid component_id FK
        uuid scheduling_faculty_id FK
        text label
        int expected_size
    }
    meeting_series {
        uuid id PK
        uuid section_id FK
        int ordinal
        text week_pattern
        text parity
        bigint fixed_week_mask
        int duration_minutes
        text anchor_status
    }
```

**Grupele** formează un arbore per program și an academic: an → serie → grupă → semigrupă (`student_group.kind` ∈ `year`, `series`, `group`, `subgroup`). Mărimea se introduce pe frunze și se calculează pentru nodurile interne. Cursul se ține de obicei pe serie, seminarul pe grupă, laboratorul pe semigrupă, de aceea motorul lucrează cu **mulțimea de frunze** acoperite de fiecare formație: două activități se suprapun pentru studenți dacă mulțimile lor de frunze se intersectează, indiferent de nivelul la care au fost definite.

**Departamentele** sunt unitățile academice care asigură predarea, opțional cu o facultate-gazdă. Ele sunt transversale: profesorii unui departament pot avea afilieri la mai multe facultăți, iar disciplinele lui apar în planurile mai multor programe. Departamentul nu este o partiție de acces și nu intră în snapshot; drepturile rămân pe facultate (R-22). El servește la alocarea profesorilor pe formații și la rapoartele de încărcare.

**Profesorii se alocă pe formații** (`section_teacher`), nu pe ofertă: la aceeași disciplină, seminariile pot fi ținute de asistenți diferiți pe grupe.

**Seriile de întâlniri** se **derivă automat** din componentă: numărul de ședințe din plan, raportat la lungimea perioadei de predare, dă numărul de serii săptămânale și, eventual, o serie la două săptămâni (`week_pattern` ∈ `weekly`, `biweekly`, `custom`, cu mască fixă la `custom`; pentru `biweekly`, `parity` ∈ `free`, `odd`, `even`). Regula de derivare este descrisă în [Algoritmul](06-algoritmul.md). Componenta păstrează și paritatea dorită pentru seriile la două săptămâni (`parity` ∈ `free`, `odd`, `even`; diferită de `free` doar la politicile `derived` și `biweekly`), ca intrare a derivării; seriile derivate își poartă propria paritate. Seriile se regenerează când se schimbă componenta; plasările existente se păstrează prin numărul de ordine al seriei (`ordinal`, aceeași serie logică), ca să nu se piardă munca manuală, iar seriile dispărute sunt retrase (`retired_at`), nu șterse.

**Cuplajele** (R-06). O ofertă are o facultate inițiatoare și o audiență (`offering_audience`) care poate conține grupe din alte programe sau din alte facultăți. Dacă o grupă din audiență aparține altei facultăți, oferta este un **cuplaj cross-facultate**, iar rândul audienței trebuie acceptat de secretariatul facultății primitoare. Cine planifică fiecare formație este dat de `component_section.scheduling_faculty_id` (implicit facultatea inițiatoare); cazul frecvent — curs comun planificat de inițiator, seminarii planificate de fiecare facultate pentru grupele ei — se exprimă setând facultatea primitoare pe formațiile ei de seminar. Seriile pe care nu le planifică o facultate apar pentru ea ca ocupare externă.

Stările sunt pe două niveluri:

- **acordul de cuplaj**, pe `offering_audience.status`: `proposed` → `accepted` sau `rejected`;
- **ancorarea** fiecărei serii cuplate, pe `meeting_series.anchor_status`: `none` → `pending_confirmation` → `anchored`. Planificatorul trimite plasarea dintr-o versiune aleasă; din acel moment seria are ocurențele materializate provizoriu și angajamente provizorii (`held`) pentru sală, profesor și grupele tuturor facultăților din audiență. Acceptarea de către facultățile primitoare confirmă ancorarea; rândurile rămân `held` până la publicarea orarului planificatorului. La respingere, seria revine în `none`, iar ocurențele și angajamentele provizorii se anulează.

## 6. Orare, versiuni, plasări, rulări

```mermaid
erDiagram
    faculty ||--o{ timetable : are
    semester ||--o{ timetable : "pentru"
    timetable ||--o{ timetable_version : versiuni
    timetable_version ||--o{ placement : contine
    meeting_series ||--o{ placement : "plasata in"
    room ||--o{ placement : gazduieste
    timetable ||--o{ generation_run : rulari
    generation_run ||--|| generation_snapshot : "foloseste"
    engine_profile |o--o{ generation_run : "parametri din"
    timetable_version ||--o{ reconciliation_item : "de reconciliat"
    generation_run |o--o| timetable_version : produce
    timetable_version ||--o{ session_occurrence : "materializata in"
    meeting_series ||--o{ session_occurrence : ocurente
    session_occurrence ||--o{ commitment : "angajeaza"

    timetable {
        uuid id PK
        uuid faculty_id FK
        uuid semester_id FK
        uuid published_version_id FK
    }
    timetable_version {
        uuid id PK
        uuid timetable_id FK
        int version_no
        text status
        int effective_from_week
        uuid source_run_id FK
        uuid based_on_version_id FK
        int hard_violations
        numeric soft_penalty
        int perturbation
        numeric score_ui
        jsonb stats
        bool needs_reconciliation
        timestamptz published_at
    }
    placement {
        uuid version_id PK
        uuid meeting_series_id PK
        int day_of_week
        time start_time
        int duration_minutes
        uuid room_id FK
        bigint week_mask
        bool is_locked
        text placed_by
    }
    generation_run {
        uuid id PK
        uuid timetable_id FK
        uuid base_version_id FK
        uuid engine_profile_id FK
        text mode
        text status
        jsonb ga_config
        bigint seed
        jsonb progress
        int attempt
        timestamptz heartbeat_at
        timestamptz cancel_requested_at
        uuid result_version_id FK
        jsonb error
    }
    generation_snapshot {
        uuid run_id PK
        int schema_version
        bytea payload_gz
        text content_hash
    }
    session_occurrence {
        uuid id PK
        uuid meeting_series_id FK
        uuid version_id FK
        int week_no
        date day
        timestamptz starts_at
        timestamptz ends_at
        uuid room_id FK
        uuid substitute_teacher_id FK
        text status
        uuid replaces_occurrence_id FK
    }
```

### 6.1 Orarul și versiunile

Există **un orar pe (facultate, semestru)**, cu versiuni. Stările unei versiuni sunt:

| Stare | Semnificație |
|-------|--------------|
| `draft` | versiune de lucru, editabilă; creată de o rulare sau manual |
| `candidate` | stare internă tranzacției de publicare, în care versiunea este verificată |
| `published` | versiunea în vigoare, înghețată și materializată; cel mult una pe orar |
| `superseded` | o versiune publicată ulterior a înlocuit-o |
| `discarded` | abandonată |

Seriile din cuplaje stau în orarul facultății care le planifică; orarul unei grupe se compune din plasările tuturor facultăților care o deservesc.

Scorul unei versiuni este **lexicografic**: întâi `hard_violations` (numărul de instanțe de conflict hard, ușor de interpretat: „infezabil, 3 conflicte”), apoi `soft_penalty`, iar la replanificare și `perturbation`, numărul ponderat de serii mutate față de versiunea de bază. `score_ui` este indicatorul de 0–100 % afișat în interfață, calculat doar pentru versiunile fezabile (`CHECK (score_ui IS NULL OR hard_violations = 0)`); gradul folosit de motor în comparații se salvează în `stats`.

### 6.2 Plasările

O plasare (`placement`) este poziția unei serii într-o versiune: ziua, ora de start, durata, sala și **masca efectiv aleasă** (de exemplu, săptămânile impare ale modulului întâi). Cheia primară `(version_id, meeting_series_id)` garantează cel mult o plasare a unei serii pe versiune. `is_locked` marchează plasările blocate manual, respectate ca fixe la rulările următoare, iar `placed_by` spune cine a produs plasarea (`ga`, `manual`, `solver`, `proposal`, `rebase`, `import`). Plasările se pot modifica doar în versiunile `draft`, garanție impusă de un trigger.

### 6.3 Rulările

O rulare (`generation_run`) are stările `queued`, `running`, `succeeded`, `failed`, `interrupted` și `cancelled`. Câmpurile ei de control susțin direct mecanismele de disponibilitate descrise în [Arhitectura](04-arhitectura.md#61-procesele-firele-și-canalele):

- `heartbeat_at`, actualizat de worker la fiecare 5 secunde, permite detectarea rulărilor rămase fără worker (orfane după 5 minute);
- `attempt` numără preluările: o rulare întreruptă se repune automat în coadă de cel mult trei ori, apoi trece în `failed`;
- `cancel_requested_at` este sursa de adevăr a anulării;
- `result_version_id` indică versiunea produsă; o rulare `succeeded` are întotdeauna una, iar o rulare anulată în timpul execuției are cel mai bun individ găsit, salvat ca versiune de lucru;
- `ga_config` este copiat din profilul de parametri ales (`engine_profile`) în momentul pornirii, deci modificarea ulterioară a profilului nu schimbă rulările vechi (N-08).

Un orar are **cel mult o rulare activă** (`queued`, `running` sau `interrupted`), prin indexul unic parțial `generation_run (timetable_id) WHERE status IN ('queued','running','interrupted')`. Rularea, snapshot-ul ei și un rând în outbox-ul joburilor (`job_outbox`) se scriu în aceeași tranzacție; jobul Hangfire este pus în coadă după commit.

### 6.4 Ocurențele

Ocurențele (`session_occurrence`) se creează la publicare — sau, pentru seriile cuplate, provizoriu, la trimiterea plasării —, câte una pentru fiecare pereche (serie, săptămână din mască), cu excepția zilelor libere. **Identitatea logică a unei ocurențe este perechea (serie, săptămână)**, nu versiunea: un index unic parțial permite cel mult o ocurență activă pe pereche. Excepțiile se aplică pe ocurențe, nu pe serie:

- o **reprogramare punctuală** creează o ocurență nouă cu `replaces_occurrence_id` și marchează originala `moved`;
- o **înlocuire de profesor** completează `substitute_teacher_id`;
- angajamentele se mută în aceeași tranzacție.

Ocurențele au și un contor de versiune cu semnificație de domeniu, `revision`, care crește la fiecare modificare a ocurenței logice, trece la ocurența care o înlocuiește și devine câmpul `SEQUENCE` al evenimentului din fluxul ICS, astfel încât o reprogramare *mută* evenimentul în calendarul abonatului, în loc să-l dubleze.

### 6.5 Modificările după publicare

Orarele se ajustează și după publicare (R-20):

- o versiune nouă are `effective_from_week`: săptămânile anterioare rămân exact cum s-au ținut, iar la republicare diferența se calculează **la nivel de ocurență** doar pentru săptămânile de la acel punct încolo;
- excepțiile punctuale (mutări, înlocuiri) se poartă înainte: dacă noua versiune nu schimbă seria respectivă, excepția rămâne; dacă o schimbă, excepția este marcată „de revăzut” în raportul de publicare;
- **sincronizarea drafturilor** (*rebase*): când versiunea publicată a unei facultăți se schimbă — de exemplu, o propunere acceptată într-o discuție cross-facultate i-a mutat o serie —, versiunile de lucru deschise primesc automat modificările pe seriile pe care nu le-au atins; seriile modificate în ambele părți intră într-o listă de reconciliere (`reconciliation_item`: baza, varianta proprie, varianta publicată, rezoluția). Cât timp lista are elemente nerezolvate, `needs_reconciliation` blochează, printr-un `CHECK`, trecerea versiunii spre publicare.

## 7. Restricții, forță majoră și profiluri

```mermaid
erDiagram
    faculty ||--o{ scheduling_rule : "introduce"
    semester ||--o{ constraint_override : "in"
    conflict_thread |o--o{ constraint_override : "justifica"
    app_user ||--o{ constraint_override : aproba
    constraint_override ||--o{ override_approval : aprobari

    scheduling_rule {
        uuid id PK
        uuid semester_id FK
        uuid owner_faculty_id FK
        text target_kind
        uuid target_id
        text rule_type
        jsonb params
        text strength
        int weight
        bool is_active
    }
    constraint_override {
        uuid id PK
        uuid semester_id FK
        text override_type
        jsonb subject
        text reason
        text status
        uuid requested_by FK
        uuid approved_by FK
        timestamptz decided_at
        timestamptz revoked_at
        uuid conflict_thread_id FK
        uuid proposal_id FK
    }
    override_approval {
        uuid override_id FK
        text approver_role
        uuid faculty_id FK
        uuid user_id FK
        text decision
        timestamptz decided_at
    }
```

### 7.1 Restricțiile secretariatelor

`scheduling_rule` (R-03) reține restricțiile introduse de secretariate, fiecare cu o țintă, un tip, parametri, o tărie (`hard` — constrângere obligatorie în evaluator, sau `soft` — penalizare cu `weight`) și un indicator de activare.

| Țintă | Exemple de tipuri și parametri |
|-------|--------------------------------|
| `teacher` | `max_hours_per_day {"hours": 6}`, `max_days {"days": 3}`, `day_off {"day": 5}`, `not_before {"time": "10:00"}`, `building_only {"building_id": …}`, `fixed_day {"days": [2, 4]}` |
| `component`, `section` | `fixed_day`, `time_window` (cu zile opționale), `room_pin {"room_id": …}`, `same_day_as {"section_id": …}`, `after {"section_id": …}` (seminar după curs), `blocked_window`, `avoid_window`; doar pe `section`: `alternate_with {"section_id": …}` (două semigrupe ale aceleiași componente, la două săptămâni, alternează pe săptămâni pare și impare în același interval, aceeași sală, același profesor) |
| `group` | `max_hours_per_day {"hours": 6}`, `free_day {"day": 5}`, `no_gaps_over {"minutes": 120}`, `blocked_window` (practica în afara campusului), `avoid_window` (deplasarea după o activitate la o bază externă) |
| `program`, `faculty` | `time_window` (de exemplu, masterul după 16:30), `preferred_buildings {"building_ids": […]}`, `blocked_window`, `avoid_window`, `online_weeks` (anumite săptămâni se țin online) |

Catalogul are 17 tipuri; parametrii se numesc în `snake_case`, un membru necunoscut e refuzat, iar tăria e fixată de tip la `blocked_window`, `online_weeks` (`hard`) și `avoid_window` (`soft`). Catalogul se extinde fără migrații: tipul este un `text` validat în API după schema parametrilor lui, deci un tip nou cere doar schema și compilarea lui în motor. Disponibilitatea profesorilor nu este o regulă, ci date proprii (§8).

**Regulile pentru profesorii comuni.** Un profesor care predă la mai multe facultăți poate primi reguli de la fiecare. Regulile cu ținta `teacher` sunt de aceea universitare: se văd de toate facultățile la care este afiliat, iar motorul le combină determinist — limitele numerice iau valoarea cea mai restrictivă, zilele libere și ferestrele interzise se reunesc, iar ferestrele permise și zilele fixe se intersectează. `fixed_day` înseamnă „doar în aceste zile”, deci două facultăți care fixează zile diferite îngustează împreună mulțimea zilelor permise. Două reguli hard incompatibile („doar luni” și „liber luni”) sunt semnalate tuturor secretariatelor implicate, nu rezolvate tacit: API-ul le raportează în `warnings` la scrierea regulii și în `contradictions` pe fiecare regulă implicată, iar diagnosticul de fezabilitate le va relua ca eroare blocantă. Contradicțiile recunoscute sunt patru: zile fixe fără nicio zi comună (`disjoint_fixed_days`), zile fixe comune care sunt toate zile libere (`fixed_day_vs_day_off`), ferestre permise fără niciun minut comun într-o zi (`disjoint_allowed_windows`) și o fereastră permisă dată pentru o zi anume, acoperită complet de ferestre blocate (`allowed_window_blocked`). O limită de zile (`max_days`) nu contrazice zilele fixe: ținta se poate ține în mai puține dintre ele. Regulile unei ținte se verifică împreună cu ale țintelor de deasupra ei: o formație cu componenta, programul și facultatea ei, o grupă cu grupele-părinte, programul și facultatea. Grupele unei formații nu intră încă în verificare; le acoperă diagnosticul de fezabilitate al motorului. Combinarea și detectarea sunt funcții pure, verificate prin teste pe proprietăți: independență de ordine, idempotență, restrictivitate, exactitate (combinația e exact minimul, reuniunea sau intersecția regulilor, deci nu restrânge mai mult decât ele) și concordanța detectorului cu combinația.

### 7.2 Forța majoră

`constraint_override` (R-07) este o **excepție aprobată**, cu un obiect precis (`subject`): perechea sau lista de serii, săptămânile (ca mască) și grupele-frunză pe care suprapunerea este permisă.

```json
{ "kind": "group_overlap",
  "series": ["<Statistică, curs>", "<Comportamentul consumatorului, seminar, grupa 322>"],
  "weeks_mask": 5376,
  "leaf_groups": ["<grupa 322>"] }
```

Tipurile admise sunt doar `group_overlap` și `capacity`; o sală sau un profesor „în două locuri deodată” nu există în domeniul coloanei, deci nici nu pot fi cerute. Stările sunt `requested` → `approved` sau `rejected`; o forță majoră aprobată poate trece în `revocation_pending` și apoi în `revoked` (§12.4).

Aprobă secretariatul general și, dacă instituția configurează dubla aprobare, și decanatul fiecărei facultăți ale cărei grupe suportă excepția. Aprobatorii primesc cererea în paralel și decid în orice ordine: `override_approval` ține câte un rând pe aprobator, iar forța majoră devine `approved` când toți aprobatorii ceruți au aprobat și `rejected` dacă oricare respinge. Cererea poate viza o propunere dintr-o discuție (`proposal_id`): atunci aprobarea aplică și propunerea, în aceeași tranzacție, iar locul propunerii este ținut provizoriu de la depunerea cererii (§12.3). Sistemul poate respinge singur o cerere, cu motivul reținut: când aplicarea eșuează la aprobare, când discuția este anulată sau când semestrul este arhivat.

Profilurile motorului (`engine_profile`) sunt seturi denumite de parametri ai algoritmului („Echilibrat”, „Început de semestru”, „Replanificare”), ale instituției sau ale unei facultăți; sunt descrise în [Parametri și reglaje](07-parametri-si-reglaje.md).

## 8. Profesori și disponibilitate

```mermaid
erDiagram
    teacher ||--o{ teacher_faculty_assignment : "afiliat la"
    faculty ||--o{ teacher_faculty_assignment : are
    teacher ||--o{ teacher_availability : declara
    teacher ||--o{ teacher_unavailability : "anunta"
    department |o--o{ teacher : "include"
    app_user |o--o| teacher : "este"

    teacher {
        uuid id PK
        uuid user_id FK
        text full_name
        text academic_title
        text email
        uuid primary_faculty_id FK
        uuid department_id FK
        text employment
        jsonb preferences
    }
    teacher_faculty_assignment {
        uuid teacher_id PK
        uuid faculty_id PK
        text role
    }
    teacher_availability {
        uuid id PK
        uuid teacher_id FK
        uuid semester_id FK
        int day_of_week
        time start_time
        time end_time
        text kind
        bigint week_mask
    }
    teacher_unavailability {
        uuid id PK
        uuid teacher_id FK
        tstzrange during
        text reason
        text status
    }
```

- **Profesorul este o entitate universitară**: un singur rând, oricâte facultăți. Afilierile (titular, asociat) sunt în `teacher_faculty_assignment`. Conflictele lui între facultăți apar automat din angajamente și din ocuparea externă (R-08), fără să existe vreo restricție în profil.
- **Disponibilitatea recurentă** (`teacher_availability`) are trei tipuri de intervale: `unavailable` (hard), `avoid` (soft) și `preferred` (soft, bonus), opțional limitate la anumite săptămâni. Există **o singură disponibilitate pe profesor și semestru, valabilă la toate facultățile**; o editează profesorul sau oricare secretariat la care este afiliat, cu audit și notificare către ceilalți.
- **Indisponibilitatea punctuală** (`teacher_unavailability`) este datată — conferință, concediu medical — și declanșează fluxul de reprogramare (R-14). Motivul ei se șterge la arhivarea semestrului.

## 9. Conflicte

```mermaid
erDiagram
    conflict_thread ||--|{ conflict_item : "implica"
    conflict_thread ||--|{ conflict_participant : participanti
    conflict_thread ||--o{ conflict_message : mesaje
    conflict_thread ||--o{ conflict_proposal : propuneri
    conflict_proposal ||--o{ conflict_proposal_vote : voturi
    conflict_thread ||--o{ conflict_thread_watcher : urmaritori
    app_user ||--o{ conflict_participant : "e"
    app_user ||--o{ conflict_message : scrie
    app_user ||--o{ conflict_thread_watcher : urmareste

    conflict_thread {
        uuid id PK
        uuid semester_id FK
        text scope
        text kind
        text origin
        text status
        uuid accepted_proposal_id FK
        timestamptz opened_at
        timestamptz resolved_at
        timestamptz due_at
    }
    conflict_item {
        uuid id PK
        uuid thread_id FK
        uuid meeting_series_id FK
        uuid occurrence_id FK
        uuid commitment_id FK
        uuid faculty_id FK
        bigint weeks_mask
    }
    conflict_participant {
        uuid thread_id PK
        uuid user_id PK
        text role
        bool must_accept
        timestamptz last_read_at
    }
    conflict_thread_watcher {
        uuid thread_id PK
        uuid user_id PK
        timestamptz created_at
    }
    conflict_message {
        uuid id PK
        uuid thread_id FK
        uuid author_id FK
        text kind
        text body
        timestamptz created_at
    }
    conflict_proposal {
        uuid id PK
        uuid thread_id FK
        text label
        text author_kind
        uuid author_id FK
        text action_type
        jsonb changes
        jsonb what_if
        text status
        timestamptz applied_at
    }
    conflict_proposal_vote {
        uuid proposal_id PK
        uuid user_id PK
        text decision
        text comment
        timestamptz decided_at
    }
```

O discuție de conflict (*thread*) reține ce este în conflict (`conflict_item`: serii, ocurențe sau angajamente, cu săptămânile afectate), cine participă și dacă acordul lui este obligatoriu (`conflict_participant.must_accept`), mesajele, propunerile și voturile. Fiecare propunere are un tip de acțiune, lista modificărilor și rezultatul evaluării *what-if*; o propunere care ar crea conflicte noi este păstrată pentru istoric, dar marcată `invalid` și nu poate fi votată (R-16). Propunerea reține și listele seriilor, ocurențelor și facultăților pe care le atinge (`affected_*_ids`), calculate la validare și folosite de politicile RLS la aplicare (§17). Un index unic parțial garantează **o singură discuție deschisă pe conflict logic**. `conflict_thread_watcher` ține urmăritorii unei discuții — utilizatorii decanatului care au ales să o urmărească —, care primesc notificările de activitate fără să fie participanți. Semantica stărilor și a voturilor este descrisă în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

## 10. Identitate, notificări, audit, schimb de date

Zona are 14 tabele, de la instituție și conturi la notificări, fluxurile de calendar și schimbul de date. Tabelul `faculty` aparține structurii academice (§5) și apare aici doar pentru context.

```mermaid
erDiagram
    app_user ||--o{ role_assignment : "are"
    faculty |o--o{ role_assignment : "domeniu"
    app_user ||--o{ student_membership : "student in"
    student_group ||--o{ pending_student_membership : "adrese in asteptare"
    app_user ||--o{ notification : "primeste"
    app_user ||--o{ notification_preference : "seteaza"
    app_user |o--o{ email_outbox : "destinatar"
    app_user ||--o{ action_token : "primeste"
    app_user |o--o{ audit_event : "actor"
    app_user ||--o{ ics_feed : "detine"
    app_user ||--o{ push_subscription : "abonat de pe"
    app_user ||--o{ exchange_job : "porneste"
    ics_feed {
        uuid id PK
        bytea token_hash UK
        uuid owner_user_id FK
        text target_kind
        uuid target_id
        timestamptz revoked_at
    }
    push_subscription {
        uuid id PK
        uuid user_id FK
        text endpoint UK
        text p256dh
        text auth
        text device_label
        timestamptz last_success_at
    }
```

| Tabel | Conținut |
|-------|----------|
| `institution` | Un singur rând: nume, siglă, fus orar, limbă implicită, domeniile de email permise (`allowed_email_domains`, coloană `text[]`) și domeniile studenților (`student_email_domains`, coloană `text[]`; ambele sunt goale până la inițializarea instalării), apoi setări cu alte reguli (de exemplu regulile de aprobare a forței majore). |
| `faculty` | Nume, cod scurt, culoare, clădirea principală. |
| `app_user` | Identificatorul este cel din tokenul furnizorului de identitate; email, nume afișat, limbă, stare (`active`, `suspended`, `deactivated`). Rândul se creează la prima autentificare, pe un email verificat de furnizor și dintr-un domeniu permis: pentru personal, dacă emailul corespunde unei invitații valide; pentru studenți, dacă emailul e pe domeniul studenților, cu rolul `student` și fără grupă până la legarea de către secretariat (ADR-0017). |
| `user_invitation` | Invitațiile trimise personalului de aplicație, până la prima autentificare: emailul, rolurile acordate, cine a invitat, starea, termenul. |
| `role_assignment` | Rolurile unui utilizator (`admin`, `general_secretariat`, `faculty_secretariat`, `dean_office`, `teacher`, `student`), fiecare cu domeniul lui opțional (facultate, program). Un utilizator poate avea mai multe roluri. |
| `student_membership` | Grupa studentului, pentru „orarul meu”; o leagă secretariatul facultății, manual sau din importul grupelor, potrivind emailul. Un student fără rând aici nu vede niciun orar. |
| `pending_student_membership` | Legăturile student–grupă făcute pe email înainte ca studentul să aibă cont: adresa (în litere mici), grupa, cine a făcut legătura și când. La prima autentificare a studentului, rândul devine `student_membership` și se șterge, în aceeași tranzacție; rândurile se inserează și se șterg, nu se modifică. Tabelul are RLS activ și drepturi doar pentru rolul API-ului, iar adresa nu apare în jurnalul de audit. |
| `notification`, `notification_preference` | Notificările în aplicație și preferințele pe tip: în aplicație (da sau nu) și email (`immediate`, `digest`, `off`); tipurile obligatorii nu pot fi oprite. |
| `email_outbox` | Outbox-ul tranzacțional al emailurilor: șablonul, destinatarul, datele, starea, încercările, identificatorul mesajului la furnizor. |
| `action_token` | Tokenurile de unică folosință pentru acțiunile din email, cu un singur scop, termen și starea discuției la emitere; se stochează doar amprenta lor. |
| `audit_event` | Jurnalul de audit (§16). |
| `ics_feed` | Fluxurile personale de calendar: proprietarul, ținta (orarul propriu, o grupă, un profesor sau o sală pe care proprietarul le poate vedea), amprenta tokenului din adresa secretă, revocabil. Nu există fluxuri fără proprietar. |
| `push_subscription` | Abonamentele la notificările push, câte unul pe dispozitiv: utilizatorul, adresa serviciului de push al browserului (`endpoint`, unică), cheile publice ale dispozitivului pentru criptarea conținutului (`p256dh`, `auth`), eticheta afișată în preferințe (de exemplu „iPhone · Safari”), data creării și a ultimei livrări reușite. Fiecare dispozitiv se revocă separat; abonamentele respinse de serviciul de push (`404`/`410`) se șterg automat (ADR-0015). |
| `exchange_job` | Importurile (încărcat → validat → aplicat, cu probleme pe rând; rândurile cu erori nu se importă) și exporturile asincrone; fișierul încărcat (`input_file`, cu numele în `input_filename`) poate conține date personale și expiră după 7 zile. |
| `idempotency_request` | Cheile `Idempotency-Key` ale cererilor HTTP, pe utilizator, cu răspunsul salvat, 24 de ore. |

## 11. Masca de săptămâni în date

Recurența se exprimă **exclusiv** prin măști de săptămâni: orice serie ocupă aceeași zi și aceeași oră într-o mulțime de săptămâni didactice, reprezentată ca întreg pe 64 de biți. Bitul *k−1* corespunde săptămânii *k*; bitul de semn rămâne nefolosit, garantat prin `CHECK (week_mask > 0)`, deci sunt disponibile 63 de săptămâni. Aceeași reprezentare este folosită în motor (`ulong`), în baza de date (`bigint`), în API (ca număr întreg și, în răspunsuri, și ca listă explicită de săptămâni) și în exportul ITC-2019 (ca șir de biți al săptămânilor).

În cod, masca este un tip valoare (`WeekMask`) cu constructor care validează: o valoare cu bitul 63 setat se refuză la construire, iar tipul nu poate fi reconstruit biți cu biți printr-o expresie `with`, deci o mască invalidă nu ajunge în coloana `bigint`. Operațiile sunt cele pe biți (`&`, `|`, `~` în limita celor 63 de poziții), plus intersecția cu o perioadă (`Within`), diferența (`Except`), săptămânile impare și pare ale unui semestru și forma de text canonică (`0x3FFF`, cu majuscule, fără zerouri la început). Coloana se citește și se scrie fără pierdere, inclusiv bitul 62.

| Exemplu | Săptămâni | Mască (hexazecimal) |
|---------|-----------|---------------------|
| săptămânal, semestru de 14 săptămâni | 1–14 | `0x3FFF` |
| săptămânile impare ale semestrului | 1, 3, 5, …, 13 | `0x1555` |
| modulul întâi | 1–7 | `0x007F` |
| o reprogramare punctuală în săptămâna 8 | 8 | `0x0080` |

Coloanele care poartă măști sunt:

| Coloană | Semnificație |
|---------|--------------|
| `delivery_period.week_mask` | săptămânile perioadei de predare (întreg, modul 1, modul 2); calculată de server din lista de săptămâni |
| `offering_component.custom_week_mask`, `meeting_series.fixed_week_mask` | tiparul explicit, când regula de derivare nu se aplică |
| `placement.week_mask` | masca efectiv aleasă pentru o serie într-o versiune |
| `teacher_availability.week_mask` | săptămânile în care se aplică un interval de disponibilitate |
| `booking.week_mask` | săptămânile unei rezervări SG recurente |
| `conflict_item.weeks_mask` | săptămânile în care conflictul chiar se întâmplă |
| `constraint_override.subject.weeks_mask` | săptămânile acoperite de o forță majoră |

Masca este **atomică** din punct de vedere relațional: nu se interoghează niciodată „săptămâna 5 a plasării X” ca rând separat, ci măștile se compun prin operații pe biți, așa cum intervalele se compun prin `&&`. Descompunerea lor în rânduri ar multiplica volumul de paisprezece ori.

Reprezentarea are o consecință directă asupra integrității: invariantul „masca plasării este inclusă în perioada de predare a ofertei” se scrie ca o singură operație pe biți, verificată de garda plasărilor la fiecare scriere:

```sql
-- în tg_placement_guard, fail closed: lipsa versiunii sau a perioadei respinge scrierea
IF NEW.week_mask & ~v_period_mask <> 0 THEN
    RAISE EXCEPTION 'placement mask outside delivery period' USING ERRCODE = 'check_violation';
END IF;
```

Masca există doar în modelul de planificare (șablonul săptămânal). La materializare, fiecare bit al măștii plasării devine o ocurență datată, iar fiecare ocurență devine angajamente cu intervale absolute. De aceea fluxurile ICS conțin câte un eveniment pe ocurență, fără reguli de recurență: măștile nu se pot exprima fidel prin reguli de tip RRULE, iar ocurențele materializate conțin deja toate excepțiile. Pentru afișare, interfața folosește benzi (`■□■□■□■□■□■□■□`) și insigne (`S`, `I`, `P`, `M1`, `M2-I`), cu reguli implementate în C# și în TypeScript și verificate pe același fișier de vectori de test.

## 12. Registrul de angajamente

### 12.1 Rolul registrului

Registrul de angajamente (`commitment`) este **sursa unică de adevăr pentru ocuparea efectivă a resurselor în timp**. Fiecare rând înseamnă ocuparea unei resurse — o sală, un profesor sau o grupă-frunză — pe un interval concret, de către o sursă: o ocurență a unui orar publicat (sau, provizoriu, a unei serii cuplate), o rezervare SG sau, provizoriu, o propunere vizată de o cerere de forță majoră. Un curs ținut unei serii de patru grupe, într-o sală, de un profesor, scrie la fiecare ocurență șase rânduri: unul pentru sală, unul pentru profesor și câte unul pentru fiecare grupă-frunză.

| Resursă | Cine scrie |
|---------|------------|
| `room` | publicarea, rezervările SG, reprogramările, plasarea unei serii cuplate (`held`), cererea de forță majoră pe o propunere (`held`) |
| `teacher` | publicarea, plasarea unei serii cuplate (`held`), reprogramările, cererea de forță majoră pe o propunere (`held`) |
| `group` (doar frunze) | publicarea (un curs pe serie scrie câte un rând pentru fiecare grupă-frunză), plasarea unei serii cuplate (`held`, pentru grupele tuturor facultăților din audiență), cererea de forță majoră și aprobarea ei |

Toate aceste scrieri trec prin modulul `Bookings`, singurul proprietar al tabelului, și iau lacătul pe semestru (§12.5).

### 12.2 Definiția și constrângerea de excludere

```sql
CREATE TABLE genesis.commitment (
    id            uuid PRIMARY KEY,
    resource_kind text NOT NULL CHECK (resource_kind IN ('room','teacher','group')),
    room_id       uuid REFERENCES genesis.room(id),
    teacher_id    uuid REFERENCES genesis.teacher(id),
    group_id      uuid REFERENCES genesis.student_group(id),
    resource_id   uuid GENERATED ALWAYS AS (COALESCE(room_id, teacher_id, group_id)) STORED,
    during        tstzrange NOT NULL,
    status        text NOT NULL CHECK (status IN ('held','confirmed','cancelled')),
    source_kind   text NOT NULL CHECK (source_kind IN ('occurrence','event','exam','maintenance','hold','proposal')),
    occurrence_id uuid REFERENCES genesis.session_occurrence(id),
    booking_id    uuid REFERENCES genesis.booking(id),
    proposal_id   uuid REFERENCES genesis.conflict_proposal(id),
    source_id     uuid GENERATED ALWAYS AS (COALESCE(occurrence_id, booking_id, proposal_id)) STORED,
    semester_id   uuid NOT NULL REFERENCES genesis.semester(id),
    faculty_id    uuid REFERENCES genesis.faculty(id),
    override_id   uuid REFERENCES genesis.constraint_override(id),
    expires_at    timestamptz,
    cancelled_at  timestamptz,
    -- exact o resursă și exact o sursă, coerente cu tipurile lor
    CONSTRAINT commitment_resource_ck CHECK (num_nonnulls(room_id, teacher_id, group_id) = 1),
    CONSTRAINT commitment_source_ck   CHECK (num_nonnulls(occurrence_id, booking_id, proposal_id) = 1),
    -- intervale [început, sfârșit), nevide și mărginite
    CONSTRAINT commitment_during_ck CHECK (
        NOT isempty(during) AND NOT lower_inf(during) AND NOT upper_inf(during)
        AND lower_inc(during) AND NOT upper_inc(during)),
    -- forța majoră se aplică doar suprapunerilor de grupă
    CONSTRAINT commitment_override_group_ck CHECK (override_id IS NULL OR resource_kind = 'group'),
    -- un angajament confirmat nu mai expiră
    CONSTRAINT commitment_expiry_ck CHECK (status <> 'confirmed' OR expires_at IS NULL),
    -- invariantul central
    CONSTRAINT commitment_no_overlap EXCLUDE USING gist (
        resource_kind WITH =,
        resource_id   WITH =,
        during        WITH &&
    ) WHERE (status <> 'cancelled' AND override_id IS NULL)
);
```

Fragmentul este simplificat (coloanele de audit și câteva verificări de coerență sunt omise). Resursa și sursa au chei străine reale, câte una pe tip; `resource_id` și `source_id` sunt coloane generate stocate, care dau forma uniformă cerută de constrângere.

Constrângerea `commitment_no_overlap` spune, în limbajul bazei de date, exact cerința N-04: pentru aceeași resursă, două rânduri active și fără forță majoră nu pot avea intervale care se suprapun. Predicatul parțial scoate din constrângere rândurile anulate, care rămân în registru ca istoric, și pe cele acoperite de o forță majoră aprobată. Celelalte constrângeri fac imposibile stările incoerente pe care excluderea nu le-ar prinde: o resursă sau o sursă ambiguă, un interval vid sau nemărginit, o forță majoră pe o sală sau pe un profesor, un angajament confirmat care ar mai putea expira.

**De ce garanția stă în baza de date.** Registrul este scris de mai multe operații, din procese și de la utilizatori diferiți. O verificare făcută doar în aplicație poate fi ocolită în două feluri: de o condiție de cursă, în care două tranzacții verifică aceeași resursă înainte ca vreuna să fi scris, și de un defect de cod, de exemplu o reverificare care omite o categorie de angajamente. Nici un trigger obișnuit nu rezolvă prima problemă: la nivelul de izolare implicit, două tranzacții care inserează simultan nu își văd una alteia rândurile necomise, deci fiecare găsește resursa liberă [Kleppmann, 2017]. Constrângerea de excludere, în schimb, este verificată de index sub blocare: a doua tranzacție care inserează un interval suprapus așteaptă încheierea primei și, dacă aceasta a comis, este respinsă cu eroarea `23P01` (*exclusion_violation*). Garanția este independentă de corectitudinea codului și de ordinea tranzacțiilor.

Alternativa mai nouă, constrângerile temporale `WITHOUT OVERLAPS` din PostgreSQL 18, a fost respinsă: nu acceptă un predicat parțial, deci nu pot exclude rândurile anulate și pe cele cu forță majoră, și ar lega proiectul de cea mai recentă versiune a bazei.

### 12.3 Angajamentele provizorii

Starea `held` **participă la constrângere**: un interval ținut provizoriu nu poate fi luat de altcineva. Ea servește:

- seriilor cuplate, de la trimiterea plasării de către planificator până la publicarea orarului lui (inclusiv cât plasarea așteaptă confirmarea primitorilor);
- propunerilor vizate de o cerere de forță majoră, până la decizia asupra cererii — sala, profesorul și grupele propunerii, fără angajamentele suprapunerii care face obiectul cererii; acelea se scriu abia la aprobare;
- rezervărilor SG neconfirmate și părților libere ale unei rezervări aflate în discuție.

Trecerea în `confirmed` se face printr-o **actualizare pe loc**, nu prin rânduri noi, care s-ar ciocni cu rândurile `held` ale aceleiași ocurențe. Un angajament `confirmed`, în schimb, nu se modifică pe loc: când ocurența este anulată, mutată sau modificată la republicare, rândul vechi devine `cancelled`, iar noul interval primește un rând nou, verificat de constrângere.

```mermaid
stateDiagram-v2
    [*] --> held: plasare de cuplaj trimisă, rezervare provizorie sau cerere de forță majoră pe o propunere
    [*] --> confirmed: publicare sau rezervare SG pe un interval liber
    held --> confirmed: publicarea orarului planificatorului, confirmarea rezervării sau aprobarea forței majore
    held --> cancelled: respingere, retragere, arhivarea semestrului sau expirare
    confirmed --> cancelled: ocurență anulată, mutată sau modificată la republicare, ori rezervare anulată
    cancelled --> [*]
```

### 12.4 Forța majoră în registru

Un rând cu `override_id` iese din constrângerea de excludere, deci, luat singur, ar putea suprapune orice. Mecanismul are trei piese care se completează:

1. **constrângerea `commitment_override_group_ck`** permite `override_id` doar pe angajamentele de grupă. Sălile și profesorii rămân mereu sub constrângere, oricâte forțe majore ar fi aprobate; în plus, domeniul tipului de forță majoră nu conține nici sala, nici profesorul, deci o asemenea cerere nici nu poate fi înregistrată;
2. **triggerul de constrângere `commitment_override_coverage`**, amânat la commit (`DEFERRABLE INITIALLY DEFERRED`), verifică pentru orice rând de grupă activ care se suprapune cu alt rând activ, dintre care cel puțin unul are `override_id`, că o forță majoră aprobată acoperă **exact** perechea: aceleași serii, săptămâna ocurenței în masca excepției, grupa-frunză în lista ei. Triggerul este amânat pentru că, la aplicarea unei forțe majore sau la republicare, cele două rânduri ale perechii se scriu în instrucțiuni diferite, iar verificarea trebuie să vadă starea finală a tranzacției. Un angajament provenit dintr-o rezervare nu este acoperit niciodată. O cale rapidă, servită de un index mic, face ca rândurile obișnuite să coste o singură sondare de index;
3. **garda de revocare** refuză trecerea unei forțe majore în `revoked` cât timp ea mai acoperă angajamente active.

A treia piesă explică starea **`revocation_pending`**. Revocarea unei forțe majore redeschide conflictul ca discuție, dar angajamentele suprapuse există încă și nu își pot pierde `override_id` fără să încalce imediat constrângerea de excludere. În `revocation_pending`, forța majoră nu mai intră în snapshot-uri și nu mai marchează angajamente noi, dar continuă să le acopere pe cele existente, iar discuția redeschisă caută o mutare. Trecerea în `revoked` se face în aceeași tranzacție cu aplicarea mutării, după ce niciun angajament activ nu mai indică excepția. Între cele două momente, starea bazei rămâne coerentă: suprapunerea există, dar este acoperită formal și vizibilă ca „în curs de revocare”.

### 12.5 Scrierile serializate

Toate operațiile care scriu în registru — publicarea, aplicarea unei propuneri (inclusiv decizia SG la escaladare), trimiterea, confirmarea și respingerea plasării unui cuplaj, rezervarea SG, cererea, aprobarea, respingerea și revocarea forței majore, reprogramarea punctuală, arhivarea semestrului — au aceeași formă:

1. lacătul consultativ exclusiv pe semestru, ca primă instrucțiune, în forma cu două chei (spațiul de chei al aplicației, apoi semestrul): `SELECT pg_advisory_xact_lock(1195724371, hashtext('publish:' || semester_id))`; un lacăt partajat sau cu o singură cheie nu este acceptat de *trigger*. Așteptarea lacătului e limitată de `lock_timeout` (implicit 10 s), iar depășirea ajunge la apelant ca un conflict reîncercabil;
2. reverificarea pe starea curentă;
3. scrierea în lot, cu `INSERT … SELECT … FROM unnest(…)` (importul binar `COPY` nu este acceptat de PostgreSQL pe tabelele cu RLS); baza de date verifică, cu *triggere* pe instrucțiune, că sesiunea ține lacătul semestrului atins și refuză scrierea, mutarea unui rând în alt semestru și golirea tabelului fără el;
4. commitul, la care rulează triggerele amânate.

Tranzacțiile rulează în `READ COMMITTED`, pentru ca reverificarea de după lacăt să vadă tot ce au comis operațiile serializate anterior (motivul este explicat în [Arhitectura](04-arhitectura.md#62-publicarea-serializată)). O coliziune de amprentă între două semestre doar serializează inutil două operații. Dacă reverificarea scapă ceva din cauza unui defect, constrângerea anulează tranzacția cu `23P01`, iar API-ul răspunde cu un conflict explicit: nu se poate ajunge la o sală rezervată de două ori.

Diagrama prezintă tranzacția de publicare din perspectiva bazei de date, cu o publicare concurentă a altei facultăți din același semestru.

```mermaid
sequenceDiagram
    autonumber
    participant A as API, publicarea facultății A
    participant B as API, publicarea facultății B
    participant PG as PostgreSQL
    A->>PG: BEGIN READ COMMITTED
    A->>PG: pg_advisory_xact_lock pe semestru
    PG-->>A: lacăt obținut
    B->>PG: BEGIN READ COMMITTED
    B->>PG: pg_advisory_xact_lock pe semestru
    Note over B,PG: B așteaptă eliberarea lacătului
    A->>PG: recalculează raportul față de angajamentele altor părți
    A->>PG: versiunea trece în candidate (condiționat de stare și ETag)
    A->>PG: INSERT și UPDATE session_occurrence
    A->>PG: INSERT commitment din unnest, held devine confirmed
    Note over PG: excluderea verificată la fiecare rând
    A->>PG: versiunea veche superseded, cea nouă published, audit, outbox
    A->>PG: COMMIT
    Note over PG: triggerele amânate rulează la commit
    PG-->>B: lacăt obținut
    B->>PG: recalculează raportul și vede angajamentele lui A
    alt raportul s-a schimbat sau are conflicte
        B->>PG: ROLLBACK sau COMMIT doar pentru discuțiile deschise
        Note over B: răspuns 409 cu raportul actualizat
    else verificările trec
        B->>PG: materializare și angajamente în lot
        alt violare a excluderii
            B->>PG: ROLLBACK
        else
            B->>PG: COMMIT
        end
    end
```

### 12.6 Registrul ca denormalizare controlată

Registrul este, formal, o stare derivată: angajamentele se pot calcula din ocurențe și rezervări. Alternativa normalizată ar fi verificarea suprapunerilor direct pe ocurențe, printr-o joncțiune cu grupele-frunză ale formației și cu profesorii ei; o astfel de verificare nu poate fi exprimată ca o constrângere declarativă, ci doar prin triggere, vulnerabile la condițiile de cursă de mai sus. Registrul „explodează” intenționat fiecare ocurență într-un rând pe resursă, pentru ca invariantul să devină o proprietate a unui singur tabel, verificabilă de un index. Starea derivată este menținută **sincron**, în aceeași tranzacție cu sursa ei, nu asincron: între ocurențe și angajamente nu există o fereastră în care cele două să difere [Kleppmann, 2017].

Corespondența dintre angajamente și ocurențele active nu poate fi declarată ca o constrângere între două tabele cu cardinalitate variabilă, așa că este impusă de tranzacția de publicare și monitorizată de un job nocturn de integritate, care compară angajamentele așteptate cu cele existente și semnalează orice abatere. Consecința unei abateri este asimetrică: un angajament rămas activ pentru o ocurență anulată ar bloca o resursă liberă și ar produce un conflict fantomă, dar nu ar permite niciodată o dublă rezervare.

## 13. Snapshot-urile rulărilor

### 13.1 Ce conține un snapshot

La pornirea unei rulări, API-ul construiește un **snapshot imutabil al problemei** (`ProblemSnapshot`), contractul dintre API și worker. El se serializează JSON, se comprimă și se salvează în `generation_snapshot`:

| Coloană | Rol |
|---------|-----|
| `run_id` | rularea (cheie primară și străină) |
| `schema_version` | versiunea contractului `ProblemSnapshot` |
| `payload_gz` | snapshot-ul serializat și comprimat; conține doar identificatori și numere |
| `content_hash` | amprenta SHA-256 a conținutului necomprimat, verificată de worker înainte de start |
| `size_bytes` | mărimea comprimată |

Structura snapshot-ului este:

```text
ProblemSnapshot
├─ SchemaVersion, RunId, Seed, FacultyId, SemesterId
├─ Time: pasul în minute, fereastra zilnică, zilele, numărul de săptămâni didactice, zilele libere ca măști
├─ Rooms[]: capacitate, tip, dotări ca biți, clădire
├─ Teachers[]: indisponibilități hard ca măști, preferințe, activitățile la alte facultăți
├─ LeafGroups[]: mărime, lanțul părinților
├─ Series[]: durată, profesori, grupe-frunză ca biți, săli eligibile, ore de start eligibile,
│            opțiuni de mască, blocare, plasarea curentă, preferințe soft
├─ External: ocuparea externă a sălilor, profesorilor și grupelor (zi, interval, mască, hard sau soft)
├─ Overrides[]: forțele majore aprobate (serii, grupe-frunză, săptămâni)
├─ Rules[]: regulile compilate (tip, ținte, parametri, pondere)
├─ Weights: ponderile constrângerilor
└─ GaConfig: parametrii algoritmului, copiați din profil
```

**Ocuparea externă** este componenta care face posibilă corelarea dintre facultăți: angajamentele publicate și provizorii ale celorlalte părți, rezervările SG, seriile cuplate planificate de alte facultăți și indisponibilitățile profesorilor apar ca ocupare hard; versiunile de lucru ale altor facultăți pot apărea, opțional, ca penalizare soft. Restricția „dinamică” a unui profesor care predă la mai multe facultăți apare astfel fără să fie declarată în profilul lui (R-08).

### 13.2 Proprietăți

- **Imutabil.** Rolul API-ului nu are drept de actualizare asupra tabelului; amprenta de conținut permite verificarea integrității.
- **Coerent.** Snapshot-ul, rularea și rândul de outbox se scriu într-o singură tranzacție `REPEATABLE READ`, care citește fără blocări o imagine coerentă a tuturor tabelelor. Tranzacția nu scrie în registru și nu ia lacătul pe semestru.
- **Reproductibil.** Împreună cu seed-ul și configurația copiată din profil, snapshot-ul permite reluarea identică a unei rulări (N-08), inclusiv după o întrerupere: rularea repusă în coadă reia cu același snapshot și același seed.
- **Fără date personale.** Snapshot-ul conține doar indecși locali și numere; corespondența cu identificatorii și numele rămâne în API. De aceea poate fi trimis în siguranță și unui worker găzduit în altă parte (N-06).
- **Retenție.** Snapshot-urile sunt principalul consumator de spațiu (de ordinul 1–2 MB comprimat pe rulare). Se păstrează cât timp versiunea rezultată este publicată sau înlocuită; celelalte se șterg la 90 de zile după arhivarea semestrului, iar cele marcate pentru experimente se păstrează. Rularea rămâne, cu amprenta snapshot-ului.

## 14. Invarianții

Regula de proiectare este următoarea: un invariant care, încălcat, ar produce o stare greșită vizibilă studenților sau profesorilor — o sală ocupată de două ori, două versiuni „în vigoare”, o ședință în afara perioadei de predare — se impune **în baza de date**; un invariant care ține de un flux de lucru — cine poate face ce, în ce ordine — se impune în API, cu RLS ca strat secundar.

| # | Invariant | Mecanism | Strat |
|---|-----------|----------|-------|
| I1 | O sală, un profesor sau o grupă-frunză nu au două angajamente active suprapuse fără forță majoră (N-04). | constrângerea de excludere `commitment_no_overlap` | bază de date |
| I2 | O suprapunere care implică o forță majoră este exact cea aprobată; un angajament dintr-o rezervare nu este acoperit niciodată. | trigger de constrângere amânat | bază de date, la commit |
| I3 | Forța majoră nu se aplică niciodată sălilor sau profesorilor. | `CHECK` și domeniul tipului de forță majoră | bază de date |
| I4 | O forță majoră nu se revocă definitiv cât timp acoperă angajamente active. | garda de revocare | bază de date |
| I5 | Angajamentele de grupă sunt pe grupe-frunză. | trigger; API-ul refuză adăugarea unui copil la o grupă cu angajamente active | bază de date și API |
| I6 | O singură versiune publicată pe orar. | index unic parțial `WHERE status = 'published'` | bază de date |
| I7 | O serie are cel mult o plasare pe versiune. | cheia primară `(version_id, meeting_series_id)` | bază de date |
| I8 | Masca plasării este nenulă și inclusă în perioada de predare. | `CHECK` și garda plasărilor (*fail closed*) | bază de date |
| I9 | Plasările se modifică doar în versiunile `draft`. | garda plasărilor | bază de date |
| I10 | Facultatea unei plasări sau ocurențe este facultatea versiunii și a orarului. | chei străine compuse | bază de date |
| I11 | Perioada de predare a unei oferte aparține semestrului ofertei. | cheie străină compusă | bază de date |
| I12 | Cel mult o ocurență activă pe (serie, săptămână). | index unic parțial | bază de date |
| I13 | O ocurență cade într-o săptămână didactică a semestrului. | cheie străină compusă spre săptămânile didactice | bază de date |
| I14 | O singură discuție deschisă pe conflict logic. | index unic parțial | bază de date |
| I15 | O versiune nereconciliată nu se publică. | `CHECK (status = 'draft' OR NOT needs_reconciliation)` | bază de date |
| I16 | Toate scrierile în registru dintr-un semestru sunt serializate. | lacătul pe semestru, în `READ COMMITTED` | tranzacție |
| I17 | Un semestru arhivat este doar citire. | trigger pe tabelele cu `semester_id` (*fail closed*) | bază de date |
| I18 | Un singur rând în `institution`. | `CHECK` pe identificatorul fix | bază de date |
| I19 | Cel mult o rulare activă pe orar. | index unic parțial pe stările `queued`, `running`, `interrupted` | bază de date |
| I20 | O propunere votabilă are evaluarea *what-if*, iar una aplicată a fost reverificată pe starea curentă. | `CHECK` și reverificarea în tranzacția de aplicare | bază de date și API |
| I21 | Un token de acțiune este folosit cel mult o dată, înainte de expirare și doar în starea de emitere a discuției. | actualizare condiționată; 0 rânduri → `410 Gone` | tranzacție |
| I22 | Regulile hard contradictorii pe același profesor nu ajung în generare. | diagnosticul de fezabilitate | API |
| I23 | Angajamentele corespund ocurențelor active. | job nocturn de integritate, cu alertă | operare |

Gărzile din triggere sunt scrise *fail closed*: dacă nu găsesc rândurile de care depind (versiunea, perioada, semestrul), resping scrierea, ca o eroare de vizibilitate să nu dezactiveze tacit un invariant. Cele patru cicluri de chei străine ale modelului — de exemplu, orarul indică versiunea publicată, iar versiunea își indică orarul — sunt închise prin constrângeri adăugate ulterior; cele scrise în aceeași tranzacție cu rândul indicat sunt amânate și verificate la commit.

DDL-ul critic a fost rulat pe PostgreSQL 18 împreună cu scenarii de verificare grupate pe categorii — dubla rezervare de sală, suprapunerea de grupă, forța majoră potrivită și nepotrivită, forța majoră pe sală sau profesor, revocarea, politicile RLS, contextul workerului, rulările active —, iar aceleași scenarii devin teste rulate în integrarea continuă după aplicarea migrațiilor ([Testare și evaluare](13-testare-si-evaluare.md)).

## 15. Normalizare și denormalizări

Tabelele de domeniu sunt proiectate în forma normală Boyce–Codd, cu abateri controlate. Toate dependențele netriviale au ca determinant o cheie, iar valorile nu sunt copiate între tabele (numele facultății sau capacitatea sălii nu apar în plasări ori în ocurențe). Câteva redundanțe sunt introduse deliberat, iar regula este ca nicio redundanță să nu depindă doar de disciplina codului:

| Denormalizare | Motiv | Cum rămâne coerentă |
|---------------|-------|---------------------|
| identificatorul facultății pe versiuni, plasări, ocurențe și rulări | politicile RLS și interogările pe facultate, fără subinterogări pe trei niveluri | chei străine compuse |
| ocurențele materializate | au viață proprie: se mută punctual, se anulează, au profesor înlocuitor și identificator stabil în calendare | scrise doar la publicare, la plasarea cuplajelor și la reprogramare, în aceeași tranzacție cu angajamentele |
| registrul de angajamente | constrângerea de excludere cere un singur tabel, cu un interval pe resursă | scris doar de operațiile serializate (§12.5); job nocturn de integritate |
| `resource_id`, `source_id` în registru | forma uniformă cerută de constrângere | coloane generate stocate |
| listele `affected_*_ids` ale propunerilor | decizia rapidă a politicilor RLS la aplicare | calculate la validare; propunerea devine imutabilă când este votabilă |
| `semester_id` pe angajamente, rezervări, ocurențe, indisponibilități | arhivarea, ocuparea externă pe semestru, o eventuală partiționare | stabilit la inserare, imutabil |

Nicio cheie străină nu stă ascunsă în `jsonb` fără protecție: identificatorii din obiectul forței majore sunt verificați de triggerul de acoperire, iar cei din modificările unei propuneri sunt dublați în listele `affected_*_ids`.

## 16. Auditul și istoricul

### 16.1 Jurnalul de audit

Jurnalul de audit (`audit_event`) răspunde cerinței N-05: cine a mutat ce, cine a aprobat o forță majoră și de ce. El este alimentat de un interceptor de persistență, care vede toate contextele modulelor, deci nicio modificare nu ocolește auditul.

| Coloană | Rol |
|---------|-----|
| `at` | momentul (index BRIN, potrivit unui tabel care doar crește) |
| `actor_id`, `actor_kind` | utilizatorul real și tipul actorului (`user`, `system`, `worker`) |
| `on_behalf_of` | persoana în numele căreia s-a acționat (de exemplu, profesorul a cărui disponibilitate o editează un secretariat) |
| `context`, `context_ref` | contextul tranzacției (`user`; sau un context de sistem: `apply_proposal`, `escalation`, `override`, `run`, `system_job`, `retention`) și obiectul lui (propunerea, cererea, rularea) |
| `channel` | canalul acțiunii: aplicația, un token din email, un proces automat |
| `entity`, `entity_id`, `action` | entitatea modificată și acțiunea (`create`, `update`, `delete`, `publish`, `approve` …) |
| `diff` | valorile vechi și noi ale câmpurilor modificate |
| `faculty_id`, `semester_id` | filtrarea pe facultate și arhivarea |
| `correlation_id` | corelarea cererii HTTP cu joburile și evenimentele produse de ea |

Jurnalul este ***append-only***: rolul aplicației nu are drept de actualizare sau ștergere asupra lui, un *trigger* refuză modificarea sau golirea lui chiar și proprietarului, iar ștergerea se face doar odată cu semestrul, în contextul de retenție. Jurnalul nu conține adrese IP sau identificatori de browser; acestea stau doar în jurnalele tehnice, 30 de zile. Decanatul și secretariatele își văd jurnalul facultății proprii.

### 16.2 Istoricul în model

Pe lângă jurnal, modelul păstrează istoricul prin construcție, fără tabele de istoric separate:

- **versiunile** de orar nu se suprascriu: o versiune publicată devine `superseded` când e înlocuită, iar versiunile de lucru vechi rămân până la curățarea de după arhivare;
- **angajamentele** nu se șterg: un angajament anulat rămâne în registru, cu `cancelled_at`, iar noul interval primește un rând nou;
- **ocurențele** mutate rămân, marcate `moved`, iar ocurența nouă le indică prin `replaces_occurrence_id`;
- **rulările** își păstrează snapshot-ul, seed-ul și configurația, deci orice rezultat poate fi explicat și reprodus;
- **discuțiile de conflict** păstrează mesajele, propunerile (inclusiv cele invalide) și voturile.

### 16.3 Retenția și arhivarea

Arhivarea unui semestru îl trece în `archived`, iar un trigger îl face doar citire pentru tabelele care poartă `semester_id`, cu excepția contextului de retenție. Un job zilnic de retenție aplică, în loturi mici, politica pe categorii de date:

| Date | Retenție |
|------|----------|
| orarele publicate, ocurențele, angajamentele, forțele majore | păstrate la arhivare, doar citire, după politica de arhivare a universității |
| jurnalul de audit | cât se păstrează semestrul arhivat |
| mesajele din discuții | anonimizate la 2 ani după arhivarea semestrului (ipoteză de lucru a sistemului, de confirmat cu universitatea) |
| motivele indisponibilităților profesorilor | șterse la arhivarea semestrului |
| datele de profil ale conturilor dezactivate | pseudonimizate la un an după dezactivare sau, la cererea responsabilului cu protecția datelor, imediat |
| versiunile de lucru abandonate și plasările lor | șterse la 90 de zile după arhivare |
| notificările în aplicație | șterse la 180 de zile după citire |
| abonamentele push | șterse la revocarea dispozitivului, la respingerea lor de serviciul de push (`404`/`410`), la dezactivarea contului și după 180 de zile fără livrare reușită |
| datele din outbox-ul de email | golite după 90 de zile; metadatele livrării, un an |
| cheile de idempotență | 24 de ore |
| fișierele de import și export | 7 zile |

## 17. Securitatea datelor: RLS defensiv

Autorizarea principală este în API: politici pe rol și verificări pe resursă, adică pe facultatea care deține obiectul. Baza de date adaugă un strat de apărare în adâncime, cu două obiective precise: **un defect de autorizare în API nu poate scrie în orarul altei facultăți**, iar o expunere accidentală a schemei prin interfața de date a Supabase nu dă acces la nimic. Modelul de amenințări este tratat în [Securitate](11-securitate.md).

### 17.1 Rolurile bazei de date

| Rol | Folosit de | Drepturi |
|-----|------------|----------|
| `genesis_migrator` | imaginea de migrare, doar în fluxul de livrare | proprietarul schemelor `genesis`, `genesis_meta` și `hangfire`; DDL; nefolosit la rulare |
| `genesis_api` | API-ul, inclusiv serverul de joburi al cozilor lui | citire și scriere pe tabelele aplicației, supuse RLS; fără actualizare sau ștergere pe jurnalul de audit; fără actualizare pe snapshot-uri |
| `genesis_worker` | workerul de generare | citește rularea și snapshot-ul din context; actualizează doar coloanele de stare ale rulării; inserează versiunea și plasările rezultate și evenimentele de audit ale rulării |
| `anon`, `authenticated` | interfața de date Supabase | niciun drept asupra schemei `genesis` |

Niciun rol nu este superutilizator și nu ocolește RLS. Tabelele **nu** au `FORCE ROW LEVEL SECURITY`, intenționat: tabelele și funcțiile `SECURITY DEFINER` sunt deținute de rolul de migrații, iar gărzile din baza de date (garda plasărilor, alocarea numerelor de versiune, triggerul de acoperire a forței majore, garda semestrului arhivat) trebuie să vadă rândurile vecine, inclusiv pe cele pe care rolul apelant nu le poate citi. Cu `FORCE`, aceste funcții ar vedea zero rânduri, iar gărzile ar trece fără eroare. Rolurile aplicației, care nu sunt proprietari, rămân supuse RLS. Un test din integrarea continuă verifică după fiecare migrație că niciun tabel din schema `genesis` nu a rămas fără RLS sau cu `FORCE`.

### 17.2 Contextul tranzacției

La începutul fiecărei tranzacții de scriere, un interceptor stabilește parametrii de context cu `set_config(…, true)`: utilizatorul, facultățile în care are drept de scriere (din `role_assignment`, nu din tokenul de autentificare), rolurile, tipul contextului și, la nevoie, propunerea care se aplică sau cererea de forță majoră care se decide. Argumentul `true` le dă durata tranzacției, deci o conexiune returnată în bazin nu poartă contextul unei cereri anterioare, iar valorile sunt parametri legați, fără risc de injecție SQL. Politicile citesc contextul prin funcții `STABLE`, apelate ca subinterogări, ca planificatorul să le evalueze o singură dată. Lipsa contextului produce o listă vidă de facultăți, deci o sesiune fără context nu poate scrie nimic protejat.

### 17.3 Politicile

RLS este activat pe **toate** tabelele. Tabelele pe care o facultate le deține prin programele ei (`program`, `student_group`, `course`, `course_offering`, `offering_audience`) au citire deschisă și politici separate de scriere, limitate la facultățile din contextul cererii: facultatea programului, a grupei sau a disciplinei, respectiv facultatea inițiatoare a ofertei; secretariatul general și administratorul nu au facultate în context, deci nu le scriu. Pe `offering_audience`, doar facultatea inițiatoare inserează și șterge rânduri (o grupă a altei facultăți intră ca `proposed`), iar un trigger ține cheia rândului fixă și lasă doar facultatea grupei să-l treacă în `accepted` sau `rejected` și doar facultatea inițiatoare să-l readucă în `proposed`. Tabelele de sub o ofertă (`offering_component`, `component_section`, `section_group`, `section_teacher`, `meeting_series`) au și ele citire deschisă și scriere limitată la facultatea inițiatoare a ofertei sau la administrator. Pe tabelele fără risc de scriere încrucișată între facultăți, rolul API-ului are o politică permisivă (necesară, pentru că un tabel cu RLS și fără politici ar refuza orice acces). Tabelele de scriere sensibile — plasările, versiunile, ocurențele, restricțiile, forța majoră și registrul de angajamente — au politici separate pe comandă: **citirea rămâne permisivă**, pentru că un secretariat trebuie să vadă orarele publicate ale celorlalte facultăți, iar **scrierea este permisă doar pentru facultățile din context** sau, într-un context de sistem, doar pentru obiectele listate în propunerea pe care contextul o face scriibilă.

```sql
-- Predicatul comun: facultatea este în contextul utilizatorului
-- sau seria este listată în propunerea scriibilă a contextului de sistem
CREATE FUNCTION genesis.ctx_allows_series(p_faculty uuid, p_series uuid) RETURNS boolean
    LANGUAGE sql STABLE AS $$
    SELECT p_faculty = ANY (genesis.ctx_faculty_ids())
        OR EXISTS (SELECT 1 FROM genesis.conflict_proposal p
                    WHERE p.id = genesis.ctx_writable_proposal()
                      AND p_series = ANY (p.affected_series_ids))
$$;

CREATE POLICY placement_read ON genesis.placement FOR SELECT TO genesis_api USING (true);
CREATE POLICY placement_update ON genesis.placement FOR UPDATE TO genesis_api
    USING (genesis.ctx_allows_series(faculty_id, meeting_series_id))
    WITH CHECK (genesis.ctx_allows_series(faculty_id, meeting_series_id));
CREATE POLICY placement_worker_insert ON genesis.placement FOR INSERT TO genesis_worker
    WITH CHECK (EXISTS (SELECT 1 FROM genesis.timetable_version v
                         WHERE v.id = version_id AND v.source_run_id = (SELECT genesis.ctx_run_id())));
```

Predicatul are două ramuri. Prima este regula obișnuită: un secretariat scrie doar în plasările facultăților sale. A doua deschide, controlat, scrierea în orarul altei facultăți, singura situație legitimă în care se întâmplă acest lucru: aplicarea unei propuneri dintr-o discuție cross-facultate. Funcția `ctx_writable_proposal()` întoarce propunerea din context doar dacă aceasta este `accepted` (la aplicare sau la decizia SG după escaladare) ori propunerea vizată de cererea de forță majoră care se decide. Cum o propunere devine `accepted` doar prin serviciul de vot sau prin decizia SG, un context stabilit greșit pe o propunere neaprobată nu are niciun efect. Politica workerului este mai restrictivă: plasările se pot insera doar în versiunea produsă de rularea din context.

### 17.4 Contextele de sistem

Fiecare operație care scrie în afara facultăților utilizatorului are un context explicit, stabilit de cod într-un singur loc și înregistrat în jurnalul de audit:

| Context | Cine îl folosește | Ce permite |
|---------|-------------------|------------|
| `apply_proposal` | serviciul de aplicare, după ce toți participanții obligatorii au aprobat | scrierea pe plasările, ocurențele, versiunile și angajamentele listate în propunerea acceptată |
| `escalation` | decizia SG la o discuție escaladată | idem, pentru propunerea aleasă de SG |
| `override` | decizia asupra unei cereri de forță majoră | scrierea pe obiectele propunerii vizate și pe locul ținut pentru ea |
| `run` | workerul, pentru rularea preluată | inserarea versiunii de lucru și a plasărilor ei, doar pentru orarul rulării |
| `system_job` | joburile periodice | operațiile lor de reconciliere |
| `retention` | jobul de retenție | anonimizările și ștergerile din politica de retenție, inclusiv pe semestrele arhivate |

Workerul primește doar identificatorul rulării și nu are drept de citire asupra structurii academice, cu excepția seriilor de întâlniri, de care are nevoie la scrierea rezultatului. Rezultatul se scrie direct prin driverul bazei de date, cu inserări în lot.

### 17.5 Datele personale

Datele personale sunt minime (N-06): numele și emailul instituțional, apartenența la grupă a studenților cu cont, mesajele din discuții, actorii din audit și abonamentele push ale dispozitivelor (adresa serviciului de push și cheile publice, fără conținutul notificărilor); snapshot-ul unei rulări conține doar identificatori și numere. Dreptul de acces se servește printr-un export „datele mele”, iar dreptul la ștergere se aplică prin anonimizare, pentru că orarele publicate și auditul sunt evidența activității universității, în acord cu Regulamentul general privind protecția datelor [European Parliament and Council of the European Union, 2016].

## 18. Volume și indexuri

### 18.1 Volumele estimate

Estimările pornesc de la o universitate medie — 5–10 facultăți, 30–60 de programe, 150–300 de săli, 400–700 de profesori, 300–600 de grupe-frunză — și de la 15–30 de versiuni pe orar și semestru.

| Tabel | Rânduri pe semestru | Mărime estimată | Observații |
|-------|----------------------|-----------------|------------|
| `meeting_series` | 3 000–6 000 | ≈ 2 MB | genele motorului; 300–900 pe facultate |
| `placement` | 50 000–180 000 | 15–50 MB | serii × versiuni; drafturile vechi se curăță |
| `session_occurrence` | 30 000–70 000 | 15–35 MB | |
| `commitment` | 100 000–250 000 | 60–150 MB | inclusiv indexurile GiST |
| `generation_snapshot` | 300–1 500 | 0,3–3 GB | 1–2 MB comprimat pe rulare |
| `audit_event` | 200 000–600 000 | 150–400 MB | dominat de mutările din editor |

Baza unui semestru are deci sub 1 GB fără snapshot-uri și câțiva GB cu ele, ceea ce încape într-o singură instanță PostgreSQL de dimensiune modestă. Partiționarea nu este necesară; dacă, după mulți ani, registrul sau jurnalul de audit ar ajunge la zeci de milioane de rânduri, semestrul și momentul evenimentului sunt chei naturale de partiționare.

### 18.2 Indexurile critice

Cele mai multe indexuri critice sunt **parțiale**: indexează doar rândurile care contează pentru o întrebare (angajamentele active, versiunea publicată, discuțiile deschise), deci rămân mici chiar când tabelul crește prin istoric.

| Index | Tabel | Tip | Servește |
|-------|-------|-----|----------|
| `commitment_no_overlap` | `commitment` | GiST, parțial (active, fără forță majoră) | constrângerea de excludere |
| `commitment_active_gist` | `commitment` | GiST, parțial (active) | „ce ocupă resursa R în intervalul I”, orarul personal, reverificarea la publicare |
| `commitment_override_gist` | `commitment` | GiST, parțial (cu forță majoră) | calea rapidă a triggerului de acoperire |
| `commitment_semester_faculty` | `commitment` | B-tree | ocuparea externă pentru snapshot |
| `room_features_gin` | `room` | GIN | filtrarea sălilor după dotări |
| `timetable_version_one_published` | `timetable_version` | B-tree unic, parțial | o singură versiune publicată pe orar |
| `session_occurrence_active_uk` | `session_occurrence` | B-tree unic, parțial | identitatea (serie, săptămână) |
| `conflict_thread_open_uk` | `conflict_thread` | B-tree unic, parțial | o singură discuție deschisă pe conflict |
| `generation_run_one_active` | `generation_run` | B-tree unic, parțial | o singură rulare activă pe orar |
| `audit_event_at_brin` | `audit_event` | BRIN | intervale de timp într-un jurnal care doar crește |

Prezența a două indexuri GiST aproape identice pe registru nu este o redundanță: un index parțial poate servi doar interogările al căror predicat îl implică logic. Interogarea „ce ocupă grupa-frunză G joi după-amiază” trebuie să vadă și rândurile marcate cu forță majoră, deci indexul constrângerii nu i-ar fi accesibil.

Interogarea care determină durata secțiunii critice a publicării este reverificarea: intervalele pe care versiunea le-ar ocupa sunt calculate în aplicație, trimise ca tablouri paralele și comparate cu angajamentele active ale celorlalte părți.

```sql
SELECT i.ord, c.id, c.resource_kind, c.resource_id, c.during, c.faculty_id
  FROM unnest($kinds::text[], $resources::uuid[], $froms::timestamptz[], $tos::timestamptz[])
       WITH ORDINALITY AS i(kind, resource, t_from, t_to, ord)
  JOIN genesis.commitment c
    ON c.resource_id = i.resource AND c.resource_kind = i.kind
   AND c.status <> 'cancelled'
   AND c.during && tstzrange(i.t_from, i.t_to)
 WHERE c.faculty_id IS DISTINCT FROM $faculty;
```

Planul așteptat este o buclă imbricată, cu o sondare GiST pe interval. Condiția pe facultate exclude angajamentele proprii ale facultății care publică: la republicare, ele sunt actualizate sau anulate, nu raportate drept conflicte. Estimarea de proiectare pentru o facultate cu 20 000–40 000 de angajamente intenționate este de ordinul sutelor de milisecunde, compatibilă cu ținta de 5 secunde a publicării (N-03); valoarea reală se măsoară odată cu implementarea ([Testare și evaluare](13-testare-si-evaluare.md)).
