# 02 · Cerințe

Capitolul conține catalogul cerințelor GENESIS 2.0: cerințele funcționale (`R-xx`), cerințele tehnice (`T-xx`) și cerințele nefuncționale (`N-xx`), fiecare cu descrierea, prioritatea și capitolul în care este rezolvată. Prezintă apoi cazurile de utilizare principale, pe actori, ipotezele de lucru ale sistemului și ce rămâne în afara versiunii 2.0. Identificatorii cerințelor sunt stabili: celelalte capitole, planul de testare și, ulterior, codul și mesajele de *commit* îi citează. Termenii de domeniu sunt definiți în [glosarul din 01 · Prezentare](01-prezentare.md#7-glosarul-termenilor-cheie).

> **Stadiu:** cerințele sunt specificate complet și trasate până la cazurile de utilizare; verificarea lor (teste, măsurători, pilot) se face odată cu implementarea, după protocolul din [13 · Testare și evaluare](13-testare-si-evaluare.md).

## 1. Organizarea cerințelor

### 1.1 Sursele și tipurile de cerințe

Cerințele provin din trei surse: cerințele formulate de secretariatele universității pilot, propunerea inițială de arhitectură și decizia ulterioară ca platforma să deservească o singură universitate cu mai multe facultăți. Ele sunt grupate în trei cataloage:

- **cerințele funcționale** (`R-01` … `R-22`) spun *ce* face sistemul, în limbajul secretariatelor;
- **cerințele tehnice** (`T-01` … `T-12`) fixează alegeri de arhitectură și de tehnologie, venite în cea mai mare parte din propunere, împreună cu decizia luată asupra fiecăreia;
- **cerințele nefuncționale** (`N-01` … `N-11`) spun *cât de bine* trebuie să funcționeze sistemul, cu ținte măsurabile.

### 1.2 Rafinarea în specificația detaliată

Cerințele de mai sus au granularitate inegală: R-04 („secretariatul facultății generează orarul”) acoperă un modul întreg, iar R-11 descrie un singur exemplu de recurență. De aceea, fiecare este rafinată, după standardul ISO/IEC/IEEE 29148 [ISO/IEC/IEEE, 2018], într-o specificație de cerințe atomice, fiecare de forma „Sistemul trebuie să…”, cu un singur lucru verificabil, o prioritate, o sursă, un criteriu de acceptanță și o metodă de verificare (test, inspecție, demonstrație sau analiză). Cerințele nefuncționale rafinate sunt organizate pe cele nouă caracteristici ale modelului de calitate ISO/IEC 25010 [ISO/IEC, 2023].

*Tabelul 1.1 — Volumul specificației detaliate, pe categorii și priorități.*

| Categorie | M | S | C | Total |
|-----------|--:|--:|--:|------:|
| Constrângeri de proiectare | 15 | — | — | 15 |
| Interfețe externe (utilizator, hardware, software, comunicații) | 22 | 5 | — | 27 |
| Funcționale (18 module) | 155 | 40 | 5 | 200 |
| Nefuncționale (9 caracteristici de calitate) | 48 | 18 | — | 66 |
| Date și legale | 16 | 3 | — | 19 |
| **Total** | **256** | **66** | **5** | **327** |

### 1.3 Prioritățile

Prioritățile urmează metoda MoSCoW:

- **M** (*Must*, obligatorie) — necesară pentru livrarea versiunii 2.0;
- **S** (*Should*, recomandată) — se livrează dacă nu pune în pericol cerințele M;
- **C** (*Could*, opțională) — se livrează dacă rămâne capacitate;
- **W** (*Won't*) nu apare: elementele amânate explicit sunt cele din afara scopului (§8).

Toate cerințele sursă din acest capitol au prioritatea **M**: fiecare este rafinată în cel puțin o cerință obligatorie. Câteva funcții de detaliu care le însoțesc au prioritatea S sau C; ele sunt listate în §2.4. O cerință fără sursă externă este marcată *decizie de proiectare* și se validează separat cu părțile interesate (§6.3).

## 2. Cerințele funcționale

### 2.1 Catalogul

*Tabelul 2.1 — Cerințele funcționale.*

| ID | Cerință | P | Rezolvată în |
|----|---------|:-:|--------------|
| R-01 | Secretariatul general deține registrul tuturor sălilor din universitate și al activităților care se țin acolo — în principal orarul de cursuri și seminarii, dar și evenimente, examene și mentenanță. | M | [05](05-modelul-de-date.md), [08](08-corelare-conflicte-publicare.md) |
| R-02 | Fiecare sală are caracteristici filtrabile: număr, etaj, capacitate, dotare. | M | [05](05-modelul-de-date.md), [09](09-interfata.md) |
| R-03 | Secretariatul fiecărei facultăți introduce restricții pentru profesori și discipline. | M | [05](05-modelul-de-date.md), [06](06-algoritmul.md) |
| R-04 | Secretariatul facultății generează orarul. | M | [06](06-algoritmul.md), [07](07-parametri-si-reglaje.md), [10](10-api-si-timp-real.md) |
| R-05 | Orarul generat se ajustează manual prin drag & drop. | M | [09](09-interfata.md), [06](06-algoritmul.md) |
| R-06 | Discipline inițiate de o facultate și urmate și de grupe ale altor facultăți (cuplaje). | M | [05](05-modelul-de-date.md), [08](08-corelare-conflicte-publicare.md) |
| R-07 | Cuplajele pot produce suprapuneri; când nu există altă variantă, se aplică **forța majoră**: o suprapunere permisă, aprobată formal. | M | [08](08-corelare-conflicte-publicare.md), [05](05-modelul-de-date.md) |
| R-08 | Un profesor poate preda la mai multe facultăți: orarele trebuie corelate pe sală **și pe profesor**; restricția apare dinamic, din ce au planificat celelalte facultăți, nu din profilul profesorului. | M | [06](06-algoritmul.md), [08](08-corelare-conflicte-publicare.md) |
| R-09 | Discipline ținute o dată la două săptămâni (în săptămânile pare sau impare). | M | [06](06-algoritmul.md), [05](05-modelul-de-date.md) |
| R-10 | La programele organizate pe module (în limba engleză și la master), predarea se face pe module de 7 săptămâni: frecvențele săptămânale se dublează (1 curs + 3 seminarii → 2 cursuri + 6 seminarii). | M | [06](06-algoritmul.md), [05](05-modelul-de-date.md) |
| R-11 | Combinația module × paritate: un curs la două săptămâni și un seminar săptămânal, în regim de 14 săptămâni, devin pe modul 1 curs și 2 seminarii pe săptămână. | M | [06](06-algoritmul.md) |
| R-12 | Reprezentarea soluției (cromozomul): pentru fiecare unitate de predare, slotul temporal recurent și sala. | M | [06](06-algoritmul.md) |
| R-13 | Conflictele între facultăți se rezolvă prin **threaduri de conflict**, câte unul pentru fiecare conflict. | M | [08](08-corelare-conflicte-publicare.md) |
| R-14 | Conflictele apar și după publicare, din indisponibilități punctuale (de exemplu, o conferință), care cer reprogramare. | M | [08](08-corelare-conflicte-publicare.md) |
| R-15 | Reprogramările locale se rezolvă cu un **micro-solver**, fără a reporni o generare completă. | M | [06](06-algoritmul.md), [08](08-corelare-conflicte-publicare.md) |
| R-16 | Toate părțile implicate primesc email cu anunțul conflictului și cu propuneri (A, B, C); alegerea uneia poate genera alte conflicte, deci propunerile trec printr-o buclă de validare. | M | [08](08-corelare-conflicte-publicare.md), [10](10-api-si-timp-real.md) |
| R-17 | La „Publică orarul” se rulează verificarea între facultăți: fără conflicte, orarul se publică direct; cu conflicte, se deschide un thread, se trimit notificări și propuneri (mută, interschimbă, cere forță majoră), se evaluează efectul lor, se obține acordul tuturor și se aplică atomic, după care threadul se închide. | M | [08](08-corelare-conflicte-publicare.md), [10](10-api-si-timp-real.md) |
| R-18 | Trei tipuri de clienți, fiecare cu vederea lui: secretariatul general, secretariatul de facultate, profesorii și studenții. | M | [09](09-interfata.md), [11](11-securitate.md) |
| R-19 | Facultățile lucrează simultan, cu interdependențe (profesori comuni, săli partajate, cuplaje). | M | [08](08-corelare-conflicte-publicare.md), [04](04-arhitectura.md) |
| R-20 | Orarele se publică, se ajustează în timp, iar conflictele se rezolvă prin discuție între părți. | M | [08](08-corelare-conflicte-publicare.md), [05](05-modelul-de-date.md) |
| R-21 | Integrarea cu fluxurile reale ale universității: notificări pe email, threaduri de conflict, forțe majore aprobate formal. | M | [08](08-corelare-conflicte-publicare.md), [10](10-api-si-timp-real.md) |
| R-22 | O instalare deservește o singură universitate cu mai multe facultăți (*single-tenant*): facultățile sunt izolate, resursele comune sunt la nivel de universitate. | M | [04](04-arhitectura.md), [11](11-securitate.md), [12](12-instalare-si-operare.md) |

### 2.2 Exemplele de recurență ca teste de acceptanță

Exemplele din R-10 și R-11 sunt cazuri de test: sistemul trebuie să derive automat, din numărul de ședințe și din perioada de predare, seriile de întâlniri ale fiecărei formații. Tabelul 2.2 le fixează.

*Tabelul 2.2 — Derivarea recurenței pentru exemplele din cerințe.*

| Componentă | Ședințe în plan | Perioada | Rezultat derivat |
|------------|-----------------|----------|------------------|
| Curs săptămânal | 14 | `FULL` (săpt. 1–14) | o serie săptămânală (`S`) |
| Curs la două săptămâni | 7 | `FULL` | o serie la două săptămâni, în săptămânile impare (`I`) sau pare (`P`) |
| Curs pe modul (R-10) | 14 | `M1` (săpt. 1–7) | două serii pe săptămână, săptămânale în modul (`M1`, `M1 ×2`) |
| Seminar pe modul (R-10) | 14 pe formație | `M1` | pentru fiecare formație de seminar, două serii pe săptămână |
| Curs la două săptămâni, trecut pe modul (R-11) | 7 | `M1` | o serie săptămânală în modul |
| Seminar săptămânal, trecut pe modul (R-11) | 14 | `M1` | două serii pe săptămână în modul |
| Recurență ambiguă | 10 | `FULL` | componenta e marcată „alege tiparul”, cu o mască propusă, uniform distribuită (săpt. 1, 2, 4, 5, 7, 8, 10, 11, 13, 14), confirmată de secretariat |

Cazurile care nu se descompun într-un tipar săptămânal sau la două săptămâni nu se rezolvă tacit: o derivare greșită ar produce un orar fezabil, dar cu numărul greșit de ședințe. Modelul de recurență este prezentat în [06 · Algoritmul](06-algoritmul.md).

### 2.3 Modulele funcționale

Specificația detaliată organizează cerințele funcționale pe optsprezece module. Fiecare modul corespunde unei capabilități a produsului ([01 · Prezentare](01-prezentare.md#31-capabilitățile)) și unui pachet de cazuri de utilizare.

*Tabelul 2.3 — Modulele funcționale și cerințele sursă acoperite.*

| Modul | Funcția principală | Cerințe | M / S / C | Cerințe sursă |
|-------|--------------------|--------:|:---------:|---------------|
| `SPA` | registrul clădirilor, sălilor și dotărilor; căutarea sălilor | 11 | 7 / 4 / 0 | R-01, R-02 |
| `CAL` | semestre, săptămâni didactice, paritate, perioade de predare, zile libere, faze, grile orare | 11 | 8 / 3 / 0 | R-09, R-10, R-19 |
| `ACA` | programe, grupe, discipline, oferte, componente, formații, profesori, cuplaje, derivarea seriilor | 17 | 15 / 2 / 0 | R-06, R-08 … R-12, R-19 |
| `AVL` | disponibilitatea unică a fiecărui profesor | 6 | 3 / 2 / 1 | R-03, R-08, R-14 |
| `RUL` | restricțiile secretariatelor și combinarea lor pentru profesorii comuni | 8 | 6 / 1 / 1 | R-03 |
| `PRE` | verificarea datelor (diagnosticul de fezabilitate) | 8 | 6 / 2 / 0 | R-04, R-06 … R-08 |
| `GEN` | generările motorului memetic, progresul în timp real, replanificarea | 19 | 16 / 3 / 0 | R-04, R-07, R-08, R-12, R-20; T-10 |
| `EDT` | editorul de orar, harta de fezabilitate, *what-if*, propunerile | 14 | 11 / 3 / 0 | R-05, R-08, R-15, R-16 |
| `PUB` | raportul de prepublicare, publicarea serializată, republicarea | 14 | 13 / 1 / 0 | R-17, R-19 … R-21 |
| `CNF` | threadurile de conflict: propuneri, vot, termene, escaladare, aplicare atomică | 17 | 13 / 3 / 1 | R-13 … R-17, R-20 |
| `OVR` | cererea, aprobarea, revocarea și efectul forței majore | 10 | 10 / 0 / 0 | R-07 |
| `BKG` | rezervările de săli din afara orarului | 6 | 4 / 2 / 0 | R-01 |
| `RSC` | indisponibilitățile punctuale, reprogramările, recuperările | 11 | 6 / 5 / 0 | R-13 … R-15 |
| `NOT` | notificările în aplicație, emailul, acțiunile din email, notificările push | 14 | 10 / 3 / 1 | R-16, R-21; T-12 |
| `EXC` | importul Excel/CSV; exporturile PDF, Excel, ICS, ITC-2019; importul CB-CTT | 10 | 7 / 3 / 0 | R-20; T-11 |
| `IAM` | autentificarea (email și parolă sau cod de 6 cifre, doar pe domeniile instituției), invitațiile personalului, înscrierea studenților, rolurile cu domeniu | 10 | 10 / 0 / 0 | R-18; T-04 |
| `AUD` | jurnalul de audit | 5 | 4 / 1 / 0 | N-05 |
| `ADM` | instalarea, setările instituției, tabloul de bord al semestrului, arhivarea | 9 | 6 / 2 / 1 | R-18, R-19, R-22 |
| **Total** | | **200** | **155 / 40 / 5** | R-01 … R-22 |

Figura 2.1 arată dependențele principale dintre module. Un modul aflat la capătul unei săgeți folosește datele sau serviciile modulului de la origine; modulele transversale `IAM`, `AUD` și `ADM` sunt folosite de toate celelalte, iar dependențele lor nu sunt desenate.

```mermaid
flowchart TB
    subgraph RES["Resurse și calendar"]
        SPA["SPA · Săli"]
        CAL["CAL · Calendar"]
        BKG["BKG · Rezervări"]
    end
    subgraph DAT["Date academice"]
        ACA["ACA · Structură și cuplaje"]
        AVL["AVL · Disponibilitate"]
        RUL["RUL · Restricții"]
    end
    subgraph PLN["Planificare"]
        PRE["PRE · Verificarea datelor"]
        GEN["GEN · Generare"]
        EDT["EDT · Editare și what-if"]
    end
    subgraph CRD["Coordonare și exploatare"]
        PUB["PUB · Publicare"]
        CNF["CNF · Threaduri de conflict"]
        OVR["OVR · Forță majoră"]
        RSC["RSC · Reprogramări"]
    end
    subgraph TRV["Servicii transversale"]
        NOT["NOT · Notificări"]
        EXC["EXC · Import și export"]
        IAM["IAM · Identitate și roluri"]
        AUD["AUD · Audit"]
        ADM["ADM · Administrare"]
    end
    SPA --> BKG
    CAL --> ACA
    SPA --> PRE
    ACA --> PRE
    AVL --> PRE
    RUL --> PRE
    PRE --> GEN
    GEN --> EDT
    EDT --> PUB
    PUB --> CNF
    BKG --> CNF
    RSC --> CNF
    CNF --> OVR
    OVR --> GEN
    PUB --> NOT
    CNF --> NOT
    EXC --> SPA
    EXC --> ACA
    PUB --> EXC
```

*Figura 2.1 — Harta modulelor funcționale și dependențele dintre ele.*

Modulele cu cele mai multe cerințe — generarea, structura academică și threadurile de conflict — sunt cele în care se concentrează cele trei trăsături ale problemei: recurența neuniformă, resursele partajate și coordonarea după publicare. Modulele de forță majoră și de identitate au doar cerințe obligatorii: o excepție aprobată greșit sau o autorizare permisivă nu au o variantă „minimă” acceptabilă.

### 2.4 Cerințele cu greutate și funcțiile de prioritate redusă

Câteva cerințe rafinate poartă greutatea întregii specificații:

- **Derivarea seriilor.** Sistemul derivă automat recurența fiecărei formații din numărul de ședințe și din perioada de predare (§2.2); altfel, munca dublată de programele modulare s-ar muta doar în platformă.
- **Snapshotul cu ocupare externă.** La pornirea unei generări, sistemul construiește o imagine imutabilă a problemei, care include ca ocupare indisponibilă orarele publicate ale celorlalte facultăți, cuplajele ancorate, rezervările secretariatului general și indisponibilitățile profesorilor. Este traducerea directă a lui R-08.
- **Compararea lexicografică și determinismul.** Un orar cu 0 violări obligatorii și penalizare 900 e preferat unuia cu o violare obligatorie și penalizare 10; aceeași intrare, aceeași sămânță (*seed*) și aceeași configurație produc același rezultat, indiferent de numărul de fire.
- **Harta de fezabilitate.** La ridicarea unei activități, fiecare celulă a grilei se colorează verde, galben sau roșu, iar o celulă roșie se explică prin resursa în conflict, partea care o ocupă și săptămânile afectate.
- **Publicarea atomică și serializată.** Publicarea se execută într-o singură tranzacție, serializată pe semestru, cu reverificare pe starea curentă; într-un test cu două facultăți care publică simultan resurse suprapuse, exact una reușește.
- **„Întâi te muți tu”.** Conflictele interne se repară direct în versiunea de lucru, fără threaduri și fără emailuri; pentru conflictele cu alte părți se caută întâi variante care modifică doar orarul facultății care publică.
- **Votul prin aprobare.** O propunere care introduce conflicte noi nu poate fi votată; fiecare participant obligatoriu poate aproba oricâte propuneri valide, iar prima aprobată de toți se aplică atomic, după reverificare. Bucla de validare din R-16 se închide astfel înainte de vot, nu după aplicare.
- **Republicarea cu săptămână de efect.** O modificare după publicare se aplică de la o săptămână dată, iar ocurențele deja ținute nu se rescriu niciodată.

Funcțiile de prioritate redusă completează experiența, dar nu condiționează livrarea. Printre cele recomandate (**S**): ordonarea sălilor după potrivirea capacității, sălile divizibile, politicile de rezervare pe facultate, fixarea manuală a parității, profilurile de ponderi pe facultate, compararea a două versiuni, prezența colegilor în editor, publicarea parțială autorizată de SG, anularea automată a threadurilor al căror conflict a dispărut, cererile de rezervare ale facultăților, recuperările pentru zilele libere, rezumatul zilnic al notificărilor, tabloul de bord al semestrului, copierea structurii unui semestru în următorul. Opționale (**C**) sunt: invitația profesorului de a-și verifica disponibilitatea la prima autentificare, estimarea procentuală a impactului unei restricții, legarea a două threaduri înrudite, emailul la terminarea unei generări pentru utilizatorul deconectat și mementoul trimis de SG facultăților rămase în urmă.

## 3. Cerințele tehnice

Cerințele tehnice T-01 … T-11 provin din propunerea inițială de arhitectură; T-12 a fost adăugată ulterior, odată cu decizia privind performanța interfeței și aplicația instalabilă. Pentru fiecare, coloana „Decizie” arată dacă a fost păstrată ca atare sau ajustată, și de ce.

*Tabelul 3.1 — Cerințele tehnice.*

| ID | Cerință | Decizie | P | Rezolvată în |
|----|---------|---------|:-:|--------------|
| T-01 | Arhitectură pe patru straturi: clienți → frontend Next.js și React → API ASP.NET și motorul de generare, ca proces separat (*worker*) gestionat de API → date persistente. | Păstrată: monolit modular (API) plus worker pentru generare. | M | [04](04-arhitectura.md) |
| T-02 | PostgreSQL cu securitate la nivel de rând (*row-level security*, RLS) pentru izolarea facultăților. | Păstrată, dar RLS e strat secundar de apărare; autorizarea principală se face în API. | M | [11](11-securitate.md), [05](05-modelul-de-date.md) |
| T-03 | Redis pentru cozile de joburi dintre API și motor (o generare durează minute). | Ajustată: coada durabilă e Hangfire pe PostgreSQL; Redis rămâne pentru progresul în timp real, magistrala SignalR dintre instanțe (*backplane*) și cache. | M | [04](04-arhitectura.md), [10](10-api-si-timp-real.md) |
| T-04 | Supabase Auth, cu jetoane JWT. | Păstrată, cu chei asimetrice validate local în API. | M | [11](11-securitate.md) |
| T-05 | Resend și React Email (șabloane JSX) pentru emailuri. | Păstrată; șabloanele se exportă la build în HTML și se completează de serverul .NET. | M | [10](10-api-si-timp-real.md) |
| T-06 | Timp real prin SignalR (sau Supabase Realtime). | SignalR. | M | [10](10-api-si-timp-real.md) |
| T-07 | `react-big-calendar` pentru drag & drop. | Ajustată: folosit pentru vederile cu date calendaristice; editorul orarului-șablon e o grilă proprie (dnd-kit). | M | [09](09-interfata.md) |
| T-08 | Găzduire: motorul și API-ul pe mașini dedicate în cloud sau pe infrastructura universității; frontendul pe o platformă administrată sau la universitate; baza de date administrată sau proprie. | Ambele variante (cloud UE și găzduire proprie, *self-hosted*) sunt descrise. | M | [12](12-instalare-si-operare.md) |
| T-09 | Ultimele versiuni stabile pentru .NET și Next.js. | .NET 11, Next.js 16.5, React 19.3. | M | [04](04-arhitectura.md) |
| T-10 | Motorul de generare este un algoritm genetic memetic: GA ca schelet, căutare locală pe fiecare descendent, scor lexicografic, evaluare incrementală, insule. | Decizie fundamentată pe analiza literaturii. | M | [06](06-algoritmul.md), [03](03-stadiul-cunoasterii.md) |
| T-11 | Export și import al unei probleme în format XML compatibil ITC-2019 și import `.ectt` (CB-CTT), pentru experimente pe instanțele competițiilor și comparații cu alte metode. | Din prima iterație a modelului de date. Exportul pune măștile de săptămâni în corespondență unu-la-unu cu atributul `weeks`; importul ITC-2019 e parțial și produce un raport cu clasele importate exact, aproximate și excluse. | M | [10](10-api-si-timp-real.md), [13](13-testare-si-evaluare.md) |
| T-12 | Aplicația web este instalabilă ca aplicație web progresivă (*progressive web app*, PWA), cu citirea offline a orarului propriu și notificări push, și este construită pentru încărcare rapidă: cache în browser și pe server, preîncărcare, o singură cerere de date pentru ecranele-tablou, bugete de performanță verificate în integrarea continuă. | Adăugată ulterior propunerii, pentru că profesorii și studenții își consultă orarul mai ales pe telefon, iar o modificare trebuie să ajungă la ei și când aplicația e închisă (ADR-0015). Aplicațiile native rămân în afara scopului (§8). | M | [04](04-arhitectura.md), [09](09-interfata.md), [10](10-api-si-timp-real.md) |

## 4. Cerințele nefuncționale

### 4.1 Catalogul

*Tabelul 4.1 — Cerințele nefuncționale.*

| ID | Cerință | Țintă | P | Rezolvată în |
|----|---------|-------|:-:|--------------|
| N-01 | Durata unei generări complete pentru o facultate medie (≈ 300–900 de serii de întâlniri). | ≤ 5 min (p95) pe 8 vCPU dedicate, cu 0 violări ale constrângerilor obligatorii în ≥ 95 % din rulări; progres vizibil în timp real (cel mult 4 actualizări pe secundă). | M | [06](06-algoritmul.md), [07](07-parametri-si-reglaje.md), [13](13-testare-si-evaluare.md) |
| N-02 | Verificarea *what-if* a unei propuneri sau a unei ținte de drag & drop. | ≤ 300 ms (p95) pentru o mutare; ≤ 2 s pentru primele trei propuneri cu lanț de mutări. | M | [06](06-algoritmul.md), [13](13-testare-si-evaluare.md) |
| N-03 | Verificarea între facultăți la publicare. | ≤ 5 s pentru o facultate, inclusiv materializarea ocurențelor. | M | [08](08-corelare-conflicte-publicare.md), [13](13-testare-si-evaluare.md) |
| N-04 | Imposibilitatea dublei rezervări a unei săli sau a unui profesor; o grupă poate avea două activități suprapuse doar printr-o forță majoră aprobată. | Garantată în baza de date (constrângere de excludere), nu doar în cod. | M | [05](05-modelul-de-date.md), [08](08-corelare-conflicte-publicare.md) |
| N-05 | Auditabilitate: cine a mutat ce, cine a aprobat o forță majoră și de ce. | Jurnal de audit pentru toate modificările de plasări, forțele majore și publicările. | M | [11](11-securitate.md), [05](05-modelul-de-date.md) |
| N-06 | Date personale minime: nume, email instituțional, apartenență la grupă (conform Regulamentului general privind protecția datelor [European Parliament and Council of the European Union, 2016]). | Date găzduite în UE; politică de retenție la arhivarea semestrului. | M | [11](11-securitate.md) |
| N-07 | Interfață în română, cu suport pentru engleză. | Internaționalizare din prima zi (`ro` implicit, `en`). | M | [09](09-interfata.md) |
| N-08 | Reproductibilitate: o generare se poate repeta identic. | Sămânța și snapshotul imutabil al problemei se salvează cu fiecare rulare; identitatea bit cu bit e garantată pe aceeași arhitectură de procesor și aceeași versiune a runtime-ului .NET. | M | [06](06-algoritmul.md), [13](13-testare-si-evaluare.md) |
| N-09 | Disponibilitate pe perioada de planificare. | Un singur nod; backup zilnic, restaurare testată; pierderea maximă de date admisă (RPO) ≤ 24 h în afara perioadelor de planificare și ≤ 15 min în ele; timpul maxim de revenire (RTO) ≤ 4 h. | M | [12](12-instalare-si-operare.md) |
| N-10 | Încărcarea rapidă a interfeței, inclusiv pe telefon. | Încărcarea conținutului principal (LCP) ≤ 2,5 s, răspunsul la interacțiune (INP) ≤ 200 ms, deplasarea neașteptată a conținutului (CLS) ≤ 0,1, toate la percentila 75, pe o rețea 4G simulată; JavaScript la prima încărcare ≤ 250 KB comprimat pe rută (editorul ≤ 350 KB); o singură cerere de date la prima încărcare a unui ecran-tablou. Verificate automat la fiecare cerere de integrare (*pull request*). | M | [09](09-interfata.md), [13](13-testare-si-evaluare.md) |
| N-11 | Orarul propriu se poate citi fără rețea, iar modificările ajung la utilizator și când aplicația e închisă. | Profesorul și studentul văd offline ultima versiune primită a orarului, marcată cu data actualizării; o notificare push pentru o modificare „imediată” pleacă în ≤ 1 min de la evenimentul care o produce. | M | [09](09-interfata.md), [10](10-api-si-timp-real.md) |

### 4.2 Rafinarea pe caracteristicile de calitate

Fiecare cerință nefuncțională este rafinată într-una sau mai multe ținte măsurabile, cu condiția de măsurare (mașina de referință, instanțele, numărul de rulări) și cu metoda de verificare.

*Tabelul 4.2 — Cerințele nefuncționale rafinate, pe caracteristicile ISO/IEC 25010.*

| Caracteristică | Cerințe (M / S) | Surse | Ținte reprezentative |
|----------------|:---------------:|-------|----------------------|
| Adecvare funcțională | 5 (5 / 0) | N-01, N-08 | evaluarea incrementală dă același cost ca evaluarea completă pe ≥ 10⁶ mutări aleatoare; același verdict de fezabilitate în generare, hartă, *what-if* și publicare |
| Eficiența performanței | 14 (8 / 6) | N-01 … N-03, N-10 | generare ≤ 300 s (p95); hartă și *what-if* ≤ 300 ms; propuneri ≤ 2 s; publicare ≤ 5 s; citiri uzuale ≤ 500 ms la 200 de utilizatori; LCP ≤ 2,5 s, INP ≤ 200 ms, CLS ≤ 0,1; o singură cerere de date pe ecran-tablou; răspuns `304` la resursele nemodificate; preîncărcarea ecranelor grele |
| Compatibilitate | 5 (4 / 1) | T-11, T-12, N-11 | fluxuri ICS corecte în Google Calendar, Outlook și Apple Calendar; exportul și reimportul ITC-2019 reproduc exact măștile; aplicația instalabilă pe desktop, Android și iOS; orarul propriu citit fără rețea, cu data actualizării |
| Capacitate de interacțiune | 6 (2 / 4) | N-07 | toate textele în română și engleză; WCAG 2.2 nivel AA [W3C, 2023]; ≥ 90 % dintre participanți citesc corect săptămânile unei activități; SUS ≥ 72 (secretariate) și ≥ 68 (profesori) [Brooke, 1996]; o mutare fezabilă în ≤ 3 acțiuni |
| Fiabilitate | 8 (7 / 1) | N-09 | disponibilitate ≥ 99,5 % în fazele de planificare; RPO și RTO din N-09; nicio generare și niciun email pierdut la reporniri |
| Securitate | 11 (10 / 1) | N-04 … N-06, T-02 | dubla ocupare imposibilă inclusiv sub 50 de tranzacții concurente; RLS pe toate tabelele; corecturi critice aplicate în ≤ 72 h; OWASP ASVS nivel 2 |
| Mentenabilitate | 6 (5 / 1) | T-01 | granițele modulelor verificate automat; acoperire cu teste ≥ 85 % pentru motor și ≥ 70 % pentru restul serverului; migrații compatibile înapoi |
| Flexibilitate | 6 (2 / 4) | T-08, R-22 | aceleași imagini în cloud și în găzduirea proprie; o universitate nouă instalată în ≤ 1 zi de lucru, fără modificări de cod |
| Siguranță | 5 (5 / 0) | R-20, N-04 | ocurențele deja ținute nu se rescriu; nicio ocurență pierdută în tăcere; eșec în stare sigură; registrul de angajamente are ultimul cuvânt |
| **Total** | **66 (48 / 18)** | N-01 … N-11 | |

Țintele de performanță decurg din ritmul de lucru al secretariatelor: cinci minute pentru o generare permit mai multe rulări pe zi în faza de generare; 300 ms pentru harta de fezabilitate este pragul sub care tragerea unei activități rămâne fluidă; 2 s pentru propunerile A/B/C permit deschiderea unui thread fără așteptare perceptibilă. Caracteristica de **siguranță** este interpretată ca evitarea pagubelor operaționale pe care sistemul le poate produce instituției — ore pierdute, istoric rescris, acțiuni ireversibile accidentale —, de unde confirmarea explicită cerută pentru publicare, aprobarea forței majore și arhivarea semestrului.

## 5. Cazurile de utilizare

### 5.1 Actorii și pachetele

Cerințele spun *ce* trebuie să facă sistemul; cazurile de utilizare arată *în ce context* și *în ce ordine* sunt exercitate. Fiecare caz are un actor, un declanșator, precondițiile, fluxul principal, alternativele și excepțiile, rezultatul și cerințele pe care le acoperă. Redactarea detaliată urmează șablonul *fully dressed* [Cockburn, 2000], cu garanțiile minime (ce rămâne adevărat la orice ieșire, inclusiv la eșec), care devin direct cazuri de test de acceptanță.

Cazurile sunt grupate pe actori; actorii sunt personajele din [01 · Prezentare](01-prezentare.md#42-personajele), plus sistemul însuși, pentru procesele automate.

```mermaid
flowchart LR
    SG(["Elena · SG"])
    SF(["Andrei · SF inițiator"])
    SM(["Mihaela · SF primitor"])
    PR(["Radu · profesor"])
    ST(["Ioana · studentă"])
    AD(["Bogdan · IT"])
    DE(["Decanatul"])

    SG --- A1["Calendar, săli, rezervări"]
    SG --- A2["Forță majoră, escaladări"]
    SF --- B1["Date, oferte, restricții"]
    SF --- B2["Generare, drag & drop"]
    SF --- B3["Publicare, threaduri"]
    SM --- C1["Acceptarea cuplajului, ancorare"]
    SM --- B3
    PR --- D1["Disponibilitate, orarul meu"]
    PR --- D2["Absențe, vot"]
    PR --- B3
    ST --- E1["Orarul grupei, notificări"]
    AD --- F1["Instalare, autentificare, utilizatori"]
    DE --- G1["Urmărire, aprobări configurabile"]
```

*Figura 5.1 — Actorii și pachetele de cazuri de utilizare.*

Modelul are 51 de cazuri de utilizare ale actorilor și 7 subfuncții comune, reutilizate de mai multe cazuri.

### 5.2 Secretariatul general

*Tabelul 5.1 — Cazurile de utilizare ale secretariatului general.*

| ID | Caz | Rezumat | Cerințe |
|----|-----|---------|---------|
| UC-SG-01 | Configurează anul universitar și semestrele | Creează anul cu ambele semestre; aplicația propune cele 14 săptămâni didactice, sărind peste vacanțe, și perioadele `FULL`, `M1`, `M2` cu paritatea fiecărei săptămâni; preia zilele libere legale, adaugă zilele universității, fixează fazele 0–5 și deschide semestrul pentru planificare. După prima publicare, structura semestrului nu se mai modifică; doar zilele libere și datele fazelor rămân editabile. | R-09 … R-11, R-19 |
| UC-SG-02 | Gestionează clădirile și sălile | Importă sălile din Excel, cu previzualizare și erori pe rând; setează facultatea cu prioritate, politica de rezervare și sălile divizibile. Dezactivarea unei săli cu ocurențe publicate e blocată până la mutarea lor. | R-01, R-02 |
| UC-SG-03 | Caută o sală potrivită | Filtrează după capacitate, dotări, etaj și disponibilitate într-un interval; vede harta de ocupare a săptămânii și pornește de acolo o rezervare. | R-02 |
| UC-SG-04 | Rezervă o sală pentru o activitate din afara orarului | Un interval liber se rezervă imediat și devine ocupare pentru toate facultățile; un interval care acoperă ocurențe publicate deschide un thread de rezervare, cu săli alternative propuse, iar părțile libere se țin provizoriu. | R-01 |
| UC-SG-05 | Aprobă sau respinge o cerere de forță majoră | Vede perechea de activități, săptămânile, grupele, motivarea și variantele încercate; aprobă (insigna „forță majoră” apare în orar) sau respinge și cere variante noi. La dubla aprobare, decanatele grupelor afectate decid în paralel. | R-07 |
| UC-SG-06 | Rezolvă un thread escaladat | Alege o propunere în numele părților, cu motivare; aplicația o reverifică și o aplică atomic, inclusiv în orarul altei facultăți. | R-13, R-16 |
| UC-SG-07 | Urmărește stadiul planificării | Tabloul de bord al semestrului arată, pe facultăți, faza, ultima generare, conflictele, cuplajele neancorate și data publicării; trimite mementouri; poate permite publicarea parțială. | R-19, R-20 |
| UC-SG-08 | Închide și arhivează semestrul | Exportă rapoartele finale; tot ce era deschis se închide ca „expirat”; orarele devin doar pentru citire; arhivarea e definitivă. | N-05, N-06 |

### 5.3 Secretariatul de facultate

*Tabelul 5.2 — Cazurile de utilizare ale secretariatelor de facultate.*

| ID | Caz | Rezumat | Cerințe |
|----|-----|---------|---------|
| UC-SF-01 | Încarcă datele facultății | Parcurge lista de verificare (programe, grupe, planuri, profesori, disponibilități, restricții), importă din Excel, definește arborele grupelor, leagă sau invită profesorii, alege grila orară a fiecărui program. | R-03, R-04 |
| UC-SF-02 | Creează ofertele semestrului și verifică recurența | Generează ofertele din plan; aplicația setează perioadele modulare și arată recurența derivată; secretariatul confirmă, fixează paritatea sau alege tiparul pentru cazurile ambigue; alocă profesorii pe formații. | R-09 … R-11 |
| UC-SF-03 | Inițiază un cuplaj | Adaugă la audiența unei oferte grupele altei facultăți, împarte formațiile, trimite cererea, plasează cursul comun și trimite plasarea spre confirmare. | R-06 |
| UC-SF-04 | Introduce restricții | Adaugă reguli obligatorii sau preferințe pe profesori, discipline, grupe sau programe; regulile pe profesorii comuni se combină cu ale celorlalte facultăți după valoarea cea mai restrictivă; contradicțiile obligatorii blochează generarea până la clarificare. | R-03 |
| UC-SF-05 | Completează disponibilitatea unui profesor în numele lui | Marchează intervalele „indisponibil”, „de evitat”, „preferat”; profesorul și celelalte facultăți sunt anunțați, iar auditul reține cine a introdus-o. | R-03, R-08 |
| UC-SF-06 | Rulează verificarea datelor | Problemele sunt grupate în blocante și avertismente, fiecare cu explicație și legătură spre corectură; generarea pornește doar fără blocante. | R-04 |
| UC-SF-07 | Generează orarul | Alege profilul de parametri și pornește generarea; urmărește progresul în timp real; la final obține o versiune nouă, în lucru, pe care o compară cu cea anterioară. | R-04, R-08, R-12 |
| UC-SF-08 | Ajustează orarul prin drag & drop | Ridică o activitate, vede harta de fezabilitate, o lasă pe o celulă fezabilă; cere propuneri sau deschide un thread pentru o celulă în conflict; blochează plasările. | R-05, R-15 |
| UC-SF-09 | Publică orarul | Raportul de prepublicare arată conflictele interne, conflictele cu alte părți și avertismentele; fără blocante, publicarea rulează atomic și anunță profesorii și studenții. | R-17, R-19, R-20 |
| UC-SF-10 | Participă la un thread de conflict | Compară propunerile, aprobă una sau mai multe, scrie o propunere proprie sau cere forță majoră; prima propunere aprobată de toți se aplică automat. | R-13, R-16 |
| UC-SF-11 | Modifică orarul după publicare | Creează o versiune nouă din cea publicată, cu efect de la o săptămână dată; republică; fiecare persoană afectată primește „ce s-a schimbat pentru tine”. | R-20 |
| UC-SF-12 | Gestionează absența punctuală a unui profesor | Primește threadurile create automat pentru ocurențele afectate, cu propuneri în aceeași săptămână, apoi în următoarea, niciodată după perioada de predare; poate alege un înlocuitor. | R-14, R-15 |
| UC-SF-13 | Exportă și distribuie orarul | Exportă pe grupe, profesori sau săli, pe o săptămână sau pe tot semestrul, în PDF sau Excel. | R-20 |
| UC-SF-14 | Acceptă sau respinge un cuplaj (primitor) | Vede disciplina, componentele, cine planifică fiecare formație; acceptă, respinge cu motiv sau cere o modificare. Cât nu decide, nu își poate publica orarul. | R-06 |
| UC-SF-15 | Confirmă ancorarea unui curs cuplat (primitor) | Vede plasarea trimisă și efectul asupra grupelor proprii; o confirmă, propune altă plasare sau respinge cuplajul. Cursul ancorat apare fix în generarea proprie. | R-06, R-19 |
| UC-SF-16 | Cere o rezervare de sală | Trimite secretariatului general o cerere pentru un eveniment al facultății; cererea nu ocupă sala până la decizie. | R-01 |
| UC-SF-17 | Cere forță majoră | Depune, dintr-un thread sau din verificarea datelor, o cerere motivată, cu obiectul precompletat; pe o propunere, locul ei se ține provizoriu până la decizie. | R-07 |

### 5.4 Profesorul, studentul, administratorul și decanatul

*Tabelul 5.3 — Cazurile de utilizare ale celorlalți actori.*

| ID | Caz | Rezumat | Cerințe |
|----|-----|---------|---------|
| UC-PR-01 | Prima autentificare | Deschide invitația, se autentifică cu emailul instituțional, prin parolă sau cu un cod primit pe email; contul se leagă de profilul existent, cu afilierile la toate facultățile. Personalul intră doar pe invitație (SG și administratorul invitează oricând, un SF doar profesori ai facultății lui); studenții de pe domeniul studenților se înscriu singuri și rămân fără grupă până îi leagă secretariatul. | R-18 |
| UC-PR-02 | Își declară disponibilitatea | Pictează pe grila săptămânală intervalele „indisponibil”, „de evitat”, „preferat”; aceeași disponibilitate e folosită de toate facultățile. | R-03, R-08 |
| UC-PR-03 | Își vede orarul la toate facultățile | Vede săptămâna curentă, cu activitățile colorate pe facultate, și tiparul semestrului. | R-08, R-18 |
| UC-PR-04 | Declară o indisponibilitate punctuală | Alege intervalul; vede ocurențele afectate; la confirmare se deschide câte un thread cu propuneri pentru fiecare. | R-14, R-15 |
| UC-PR-05 | Votează o propunere din email | Apasă butonul propunerii din email și confirmă pe o pagină fără parolă, cu un jeton de unică folosință. | R-16 |
| UC-PR-06 | Se abonează la orar în calendarul personal | Adaugă adresa ICS personală în calendar; orele și mutările apar automat. | R-20 |
| UC-PR-07 | Cere o schimbare de oră sau de sală | Din orarul propriu, deschide un thread cu secretariatul facultății, cu propuneri ale micro-solverului. | R-13 |
| UC-PR-08 | Își exportă datele personale | Cere exportul datelor proprii; îl primește în fundal, cu un link de descărcare temporar. | N-06 |
| UC-ST-01 | Își vede orarul pe telefon | Vede ziua curentă ca listă, cu săptămâna didactică, paritatea și modulul. | R-18 |
| UC-ST-02 | Află de o modificare | Primește banner, notificare și email, în limba contului, pentru oră mutată, profesor înlocuitor, oră online sau anulată. | R-16, R-20 |
| UC-ST-03 | Se abonează la calendar | Generează adresa ICS personală, secretă și revocabilă. | R-20 |
| UC-ST-04 | Înțelege săptămânile și modulele | Atinge insigna unei activități și vede banda săptămânilor în care are loc. | R-09, R-10 |
| UC-AD-01 | Instalează și inițializează instanța | Alege varianta de găzduire, inițializează instituția, facultățile și primele conturi, verifică starea serviciilor, își înrolează al doilea factor de autentificare. | R-22 |
| UC-AD-02 | Configurează autentificarea și emailul | Stabilește domeniile de email permise ale instituției (ale personalului și ale studenților) și domeniul de trimitere al emailurilor; trimite un email de test; conectează SSO-ul doar dacă instituția are un director propriu. | T-04, T-05 |
| UC-AD-03 | Gestionează utilizatorii și rolurile | Invită personalul în bloc, atribuie și retrage roluri cu efect imediat, dezactivează conturi; execută cererile privind datele personale. | R-18, N-06 |
| UC-AD-04 | Monitorizează sistemul | Primește alerte, urmărește generările, cozile, emailurile și backupurile; aplică la termen corecturile de securitate. | N-09 |
| UC-DE-01 | Urmărește orarul facultății | Vede stadiul și orarul publicat al facultății, citește și comentează threadurile care o ating, consultă jurnalul de audit al facultății. | R-18 |
| UC-DE-02 | Aprobă forța majoră | Dacă instituția cere dubla aprobare, decide cererile care privesc grupele facultății, în paralel cu secretariatul general. | R-07 |

### 5.5 Procesele automate

*Tabelul 5.4 — Cazurile de utilizare ale sistemului.*

| ID | Ce face | Când |
|----|---------|------|
| UC-SY-01 | Rulează generarea pe snapshot, publică progresul și scrie versiunea nouă. | la pornirea unei generări |
| UC-SY-02 | Detectează generările întrerupte (fără semnal de viață sau oprite la o actualizare) și le reia cu același snapshot și aceeași sămânță, de cel mult 3 ori. | periodic |
| UC-SY-03 | Escaladează la secretariatul general threadurile peste termen. | periodic |
| UC-SY-04 | Trimite emailurile din coada de ieșire, reîncearcă la erori, trimite rezumatele zilnice, procesează respingerile. | continuu |
| UC-SY-05 | Deschide threaduri cu propuneri de recuperare pentru ocurențele căzute într-o zi liberă adăugată după publicare. | la adăugarea unei zile libere |
| UC-SY-06 | La o indisponibilitate punctuală, găsește ocurențele afectate și deschide threadurile de reprogramare, cu propunerile micro-solverului. | la declararea indisponibilității |
| UC-SY-07 | Expiră rezervările provizorii ajunse la termen. | periodic |
| UC-SY-08 | Anonimizează mesajele threadurilor la sfârșitul perioadei de retenție. | periodic |

### 5.6 Trei cazuri detaliate

Cele trei cazuri de mai jos sunt nucleul produsului: generarea, publicarea și rezolvarea unui conflict. Fluxurile lor complete, cu diagramele de secvență, sunt în [08](08-corelare-conflicte-publicare.md) și [10](10-api-si-timp-real.md).

**UC-SF-07 · Generează orarul.**

- *Precondiții:* verificarea datelor nu are probleme blocante; orarul nu are o generare activă.
- *Flux principal:* (1) secretariatul alege profilul de parametri și apasă „Generează orarul”; (2) sistemul construiește snapshotul cu ocuparea externă — orarele publicate ale celorlalte facultăți, cuplajele ancorate sau cu plasarea trimisă, rezervările secretariatului general, indisponibilitățile — și pune rularea în coadă; (3) secretariatul urmărește în timp real graficul conflictelor și al scorului și poate închide pagina; (4) la final, sistemul creează o versiune nouă, în lucru, și îl notifică; (5) secretariatul o compară cu versiunea anterioară și o alege pe cea mai bună.
- *Alternative:* dacă workerele sunt ocupate, rularea așteaptă în coadă, cu poziția afișată; oprirea păstrează cel mai bun rezultat de până atunci ca versiune nouă; o întrerupere a workerului reia automat rularea, cu același snapshot; o rulare încheiată cu conflicte produce totuși o versiune, cu conflictele marcate și propuneri.
- *Garanția minimă:* versiunea pe care se lucra nu este modificată.

**UC-SF-09 · Publică orarul.**

- *Precondiții:* există o versiune în lucru.
- *Flux principal:* (1) secretariatul apasă „Publică orarul”; (2) sistemul produce raportul de prepublicare, fără scriere; (3) fără conflicte, publicarea rulează atomic: ocurențele se materializează pe săptămâni, sălile, profesorii și grupele se rezervă, cuplajele trec din ocupare provizorie în ocupare confirmată; (4) profesorii și studenții sunt notificați, iar calendarele personale se actualizează.
- *Alternative:* conflictele interne se repară cu propunerile micro-solverului, fără threaduri; pentru conflictele cu alte facultăți se caută întâi mutări doar în orarul propriu, apoi se deschid threadurile și publicarea așteaptă; un cuplaj nedecis blochează publicarea la ambele facultăți; dacă altă facultate publică exact în același moment și apare un conflict nou, nimic nu se publică, iar secretariatul revine la raport.
- *Garanția minimă:* nicio resursă nu este rezervată de două ori; publicarea e totul sau nimic.

**UC-SF-10 · Participă la un thread de conflict.**

- *Precondiții:* secretariatul este participant la un thread deschis.
- *Flux principal:* (1) deschide threadul: activitățile în conflict, facultățile, săptămânile, termenul; (2) compară propunerile A, B, C, fiecare cu efectul ei; (3) aprobă toate propunerile care îi convin; (4) când o propunere are aprobarea tuturor participanților obligatorii, sistemul o reverifică și o aplică automat, atomic; threadul devine rezolvat.
- *Alternative:* participantul scrie o propunere proprie, validată pe loc; la termen depășit, threadul se escaladează la secretariatul general; dacă singura variantă e o suprapunere de grupă, se cere forță majoră.
- *Garanția minimă:* o propunere care ar introduce conflicte noi nu poate fi votată și nu se aplică.

### 5.7 Trasabilitatea

*Tabelul 5.5 — Cerințele funcționale și cazurile de utilizare care le exercită.*

| Cerință | Cazuri de utilizare |
|---------|---------------------|
| R-01, R-02 | UC-SG-02, UC-SG-03, UC-SG-04, UC-SF-16 |
| R-03 | UC-SF-04, UC-SF-05, UC-PR-02 |
| R-04 | UC-SF-06, UC-SF-07, UC-SY-01 |
| R-05 | UC-SF-08 |
| R-06 | UC-SF-03, UC-SF-14, UC-SF-15 |
| R-07 | UC-SG-05, UC-SF-10, UC-SF-17, UC-DE-02 |
| R-08 | UC-PR-02, UC-PR-03, UC-SF-07 |
| R-09 … R-11 | UC-SG-01, UC-SF-02, UC-ST-04 |
| R-12 | UC-SF-07 |
| R-13, R-16 | UC-SF-10, UC-SG-06, UC-PR-05, UC-PR-07 |
| R-14, R-15 | UC-PR-04, UC-SF-12, UC-SY-06 |
| R-17 | UC-SF-09 |
| R-18 | UC-PR-01, UC-ST-01, UC-AD-03, UC-DE-01 |
| R-19 | UC-SG-07, UC-SF-09, UC-SF-15 |
| R-20 | UC-SF-11, UC-SF-13 |
| R-21 | UC-SF-09, UC-PR-05, UC-SY-04 |
| R-22 | UC-AD-01 |

Trasabilitatea este completă: fiecare cerință sursă este rafinată în specificația detaliată și exercitată de cel puțin un caz de utilizare, iar fiecare caz de utilizare are teste de acceptanță ([13](13-testare-si-evaluare.md)).

## 6. Ipotezele de lucru

### 6.1 Principiul

O parte din regulile domeniului — mai ales cele despre cuplaje și forța majoră — nu sunt fixate formal de universitate și urmează să fie confirmate de secretariate. Sistemul nu amână proiectarea până la aceste clarificări: fiecare întrebare deschisă primește o **ipoteză de lucru**, aleasă astfel încât un alt răspuns să schimbe o configurație, un parametru sau un flux, nu modelul de date. Validarea ipotezelor este prima activitate a pilotului.

### 6.2 Ipotezele

*Tabelul 6.1 — Ipotezele de lucru ale sistemului.*

| ID | Ipoteza | Ce se schimbă dacă ipoteza cade |
|----|---------|---------------------------------|
| IPZ-01 | Se presupune că forța majoră o aprobă secretariatul general. Dubla aprobare este o opțiune de configurare: când e activă, aprobă în paralel și decanatul fiecărei facultăți ale cărei grupe suportă excepția; fără ea, acel decanat e doar informat. | configurarea fluxului de aprobare |
| IPZ-02 | Se presupune că se pot aproba ca forță majoră doar suprapunerile de grupă și depășirea capacității; un profesor în două locuri și dubla ocupare a unei săli fizice nu se aprobă niciodată. Activitățile online nu ocupă sală. | lista tipurilor aprobabile |
| IPZ-03 | Se presupune că paritatea se calculează pe săptămâna didactică a semestrului (vacanțele nu se numără); săptămâna 8, prima din modulul 2, este pară. | calculul parității |
| IPZ-04 | Se presupune că, pentru o activitate la două săptămâni pe un modul de 7 săptămâni, se alege paritatea care dă numărul de ședințe din plan; dacă planul nu impune, implicit paritatea primei săptămâni a modulului. | regula de derivare a seriilor |
| IPZ-05 | Se presupune că modulele sunt implicit săptămânile 1–7 și 8–14; secretariatul general poate defini alte perioade (de exemplu, un program intensiv). | perioadele de predare |
| IPZ-06 | Se presupune că profesorii trebuie să accepte mutările care îi privesc, nu doar să fie informați, cu escaladare la termen. | participanții obligatorii ai unui thread |
| IPZ-07 | Se presupune că termenul unui thread este de 3 zile lucrătoare în perioada de planificare și de 24 h pentru reprogramările care afectează săptămâna următoare. | parametrii de escaladare |
| IPZ-08 | Se presupune că un orar cu conflicte între facultăți nerezolvate nu se publică; secretariatul general poate permite, motivat, publicarea parțială pentru o facultate și un semestru, fără activitățile în conflict. | regula de publicare |
| IPZ-09 | Se presupune că grila orară diferă pe program (la universitatea pilot e comună facultăților, dar diferă pe forma de învățământ, cu ședințe de 80 de minute); motorul lucrează pe unități de 5 minute. | modelul de timp |
| IPZ-10 | Se presupune că proprietarul unui cuplaj este facultatea care deține disciplina în plan. | fluxul cuplajelor |
| IPZ-11 | Se presupune că disponibilitatea o introduce profesorul sau secretariatul în numele lui; „indisponibil” este obligatoriu, „de evitat” și „preferat” sunt preferințe. | constrângerile de disponibilitate |
| IPZ-12 | Se presupune că restricțiile pe un profesor comun sunt universitare și se combină după valoarea cea mai restrictivă; contradicțiile obligatorii se semnalează tuturor facultăților implicate. | compilarea regulilor |
| IPZ-13 | Se presupune că „1 curs și 3 seminarii pe săptămână” înseamnă trei formații de seminar, fiecare cu frecvența dublată pe modul. | regula de derivare |
| IPZ-14 | Se presupune că clădirile diferite cer cel puțin o pauză între două activități consecutive ale aceleiași persoane; matricea timpilor de deplasare este opțională. | preferința de deplasare |
| IPZ-15 | Se presupune că sursele de date existente sunt fișiere Excel/CSV. | importurile |
| IPZ-16 | Se presupune că studenții au conturi și își văd orarul doar din cont: își creează singuri contul, cu adresa de pe domeniul studenților, iar secretariatul facultății îi leagă de grupă, manual sau din importul grupelor (ADR-0017); abonarea la calendar folosește o adresă personală, secretă și revocabilă. Nu există orar public, fără cont. | autentificarea, datele personale |
| IPZ-17 | Se presupune că mesajele din threaduri se anonimizează la 2 ani după arhivarea semestrului, iar jurnalul de audit se păstrează cât se păstrează semestrul arhivat. | politica de retenție |
| IPZ-18 | Se presupune că universitatea pilot nu oferă autentificare unică (SSO): utilizatorii se autentifică cu emailul instituțional și parolă sau cu un cod de 6 cifre primit pe email, doar de pe domeniile permise (într-o instalare de demonstrație, `ura.example` pentru personal și `stud.ura.example` pentru studenți). SSO-ul cu Microsoft Entra ID sau Google Workspace rămâne o capacitate opțională, pentru instituțiile cu director propriu (ADR-0017). | configurarea autentificării |
| IPZ-19 | Se presupune că găzduirea în cloud, în UE, este acceptabilă pentru pilot; varianta găzduită integral de universitate rămâne pregătită. | varianta de instalare |
| IPZ-20 | Se presupune că pilotul se face cu o facultate cu program standard, una cu program modular în limba engleză și un master, cu cel puțin un cuplaj și profesori comuni între ele. | planul pilotului |
| IPZ-21 | Se presupune că instanțele universității pot fi publicate anonimizat (identificatori în loc de nume, structura păstrată), după verificarea că persoanele nu pot fi reidentificate și cu aprobarea secretariatului general. | setul de date publicat |

Ipotezele cu efectul cel mai larg sunt IPZ-02, IPZ-04 și IPZ-06: prima decide ce poate face forța majoră și o verificare din baza de date, a doua schimbă regula de derivare pentru toate programele modulare, a treia decide dacă un thread poate converge fără profesori. Toate trei sunt formulate astfel încât răspunsul să fie un parametru: o listă de tipuri, o funcție de alegere a parității, un indicator de acceptare obligatorie.

### 6.3 Deciziile de proiectare fără sursă externă

Câteva cerințe nu provin din cerințele secretariatelor, ci completează specificația pentru a o face verificabilă. Ele sunt marcate explicit și sunt primele care se revizuiesc după pilot: ținta de 500 ms pentru citirile uzuale, pragul de disponibilitate de 99,5 %, pragurile de acoperire cu teste, lista browserelor suportate, confirmarea acțiunilor greu reversibile, jurnalul de audit nemodificabil de aplicație, orarul vizibil doar cu cont, urmărirea threadurilor de către decanat, importul repetat sigur, echilibrul dintre dreptul la ștergere și integritatea auditului, viteza verificării datelor (cel mult 10 s pentru o facultate medie) și conformitatea legală de accesibilitate.

## 7. Constrângerile și limitările

Pe lângă ipoteze, cerințele sunt limitate de constrângeri de proiectare care nu se renegociază la nivel de cerință, pentru că provin din decizii de arhitectură deja luate:

- stack-ul tehnologic (T-09; [04 · Arhitectura](04-arhitectura.md));
- o instalare per universitate, cu facultățile ca partiții logice ale aceleiași baze de date (R-22);
- tabelele aplicației într-o schemă dedicată a bazei de date, `genesis`;
- recurența exprimată exclusiv prin măști de săptămâni pe 64 de biți ([06](06-algoritmul.md));
- ocuparea efectivă înregistrată exclusiv în registrul de angajamente ([05](05-modelul-de-date.md));
- motorul memetic cu scor lexicografic și insule deterministe, într-un worker separat ([06](06-algoritmul.md));
- generarea pe un snapshot imutabil, cu ocupare externă ([08](08-corelare-conflicte-publicare.md));
- autorizarea principală în API, cu RLS ca strat secundar ([11](11-securitate.md)).

Din aceste decizii decurg limitările asumate, prezentate în [01 · Prezentare](01-prezentare.md#53-limitările-asumate): generarea pe facultate, nu globală; aceeași zi, oră și sală pentru toate săptămânile unei serii; cel mult 63 de săptămâni didactice pe semestru; versiunile de lucru ale altor facultăți contează doar ca preferință; un singur nod de aplicație; dependența de calitatea datelor.

## 8. În afara scopului

Pentru ca versiunea 2.0 să rămână livrabilă, următoarele **nu** intră în ea, dar modelul de date nu le blochează:

- planificarea sesiunii de examene (se poate modela ulterior ca rezervare de tip `exam`);
- statul de funcții și normarea cadrelor didactice (se importă, nu se gestionează);
- înscrierea studenților la discipline opționale (se importă dimensiunile grupelor);
- aplicațiile mobile native (aplicația web este responsivă și instalabilă ca PWA, care acoperă instalarea pe telefon, citirea offline a orarului propriu și notificările push, iar fluxurile ICS acoperă calendarul personal);
- mai multe universități în aceeași instalare (*multi-tenancy*);
- integrarea directă cu un sistem de școlaritate (contractul de import poate primi un adaptor);
- animația completă a evoluției algoritmului pe cardurile orarului;
- expunerea în produs a unui al doilea motor de generare (o variantă de referință rămâne doar pentru experimente).

Motivele și calea prin care fiecare element rămâne posibil ulterior sunt în [01 · Prezentare](01-prezentare.md#52-ce-nu-intră).
