# 8. Corelarea facultăților, conflicte și publicare

Capitolul descrie cum lucrează facultățile unei universități **în același timp**, pe resurse comune, fără să-și strice orarele una alteia. El urmărește fluxul complet al unui semestru: fazele de planificare, ocuparea externă văzută de fiecare facultate, cuplajele (disciplinele urmate în comun de grupe din mai multe facultăți), detectarea conflictelor, *threadurile* de conflict cu propunerile validate de micro-solver, forța majoră aprobată de secretariatul general, publicarea serializată și modificările de după publicare, cu notificările care le însoțesc. Capitolul este partea de proces a corelării; modelul de date pe care se sprijină (registrul de angajamente, versiunile de orar, ocurențele) este în [Modelul de date](05-modelul-de-date.md), algoritmul de generare și micro-solverul sunt în [Algoritmul](06-algoritmul.md), iar endpoint-urile și evenimentele citate aici sunt detaliate în [API și timp real](10-api-si-timp-real.md).

Abrevieri folosite în capitol: **SG** — secretariatul general al universității; **SF** — secretariatul unei facultăți.

## 1. Problema coordonării între facultăți

### 1.1 Resursele comune

Fiecare facultate își construiește singură orarul, dar nu lucrează pe resurse proprii. Trei categorii de resurse sunt partajate:

- **sălile**, administrate de SG pentru toată universitatea (cerința R-01), folosite de mai multe facultăți și de evenimente din afara orarului;
- **profesorii**, care predau adesea la mai multe facultăți; restricția unui profesor comun nu stă în profilul lui, ci decurge din ce au planificat deja celelalte facultăți (R-08);
- **grupele de studenți din cuplaje**, adică grupele unei facultăți care urmează o disciplină inițiată de altă facultate (R-06).

Cerința de bază este ca facultățile să lucreze simultan, cu aceste interdependențe (R-19), fără ca una să o aștepte pe cealaltă și fără ca o sală, un profesor sau o grupă să ajungă vreodată ocupate de două ori fără o aprobare formală (N-04).

### 1.2 Principiul: autonomie la generare, serializare la publicare

Problema seamănă cu orarul distribuit din literatură, unde unitățile unei instituții își construiesc separat orarele, sub constrângeri care le leagă [Meisels și Kaplansky, 2003]. Modelele de orar distribuit coordonează unitățile printr-un agent central sau prin negociere [Meisels și Kaplansky, 2003; Kaplansky și Meisels, 2007]. Sistemele universitare în producție descompun problema pe departamente: fiecare își rezolvă partea, iar soluțiile deja angajate ale celorlalte devin constrângeri fixe [Murray et al., 2007; Rudová et al., 2011].

GENESIS 2.0 pornește de la descompunerea pe facultăți, dar nu introduce un coordonator în timpul generării. Coordonarea se face prin trei mecanisme:

1. **Ocupare externă.** Fiecare generare lucrează pe o imagine imutabilă a problemei (*snapshot*), în care ce au ocupat deja celelalte facultăți și SG apare ca indisponibil. Generarea este deci concurentă și optimistă.
2. **Registrul de angajamente.** Orice ocupare efectivă a unei săli, a unui profesor sau a unei grupe-frunză este un rând în registrul `commitment`, protejat de o constrângere de excludere (*exclusion constraint*) în baza de date. Dubla rezervare este imposibilă indiferent de codul aplicației.
3. **Publicare serializată.** Orarele facultăților se publică pe rând, sub un lacăt pe semestru, fiecare verificat față de ocuparea deja publicată. Conflictele care rămân se rezolvă prin discuție, în *threaduri*, nu prin arbitraj manual.

Rezultatul este o combinație de concurență optimistă pe durata lucrului și serializare pesimistă doar în momentul scrierii în registru: facultățile rămân autonome, iar garanția de nesuprapunere este dată de baza de date.

### 1.3 Termenii folosiți în capitol

*Tabelul 8.1 — Termenii principali ai corelării.*

| Termen | În cod | Înțeles |
|--------|--------|---------|
| Ocupare externă | — | Ce au ocupat alte facultăți și SG, văzut de o generare ca indisponibil. |
| Angajament | `commitment` | Ocuparea unei resurse (sală, profesor, grupă-frunză) într-un interval; rândul din registrul care garantează lipsa suprapunerilor. |
| Angajament provizoriu / definitiv | `held` / `confirmed` | `held` ține locul înainte de publicare sau de o decizie; `confirmed` este ocuparea publicată. Ambele ocupă resursa la fel de ferm. |
| Cuplaj | `offering_audience` cu grupe din altă facultate | Disciplină inițiată de o facultate și urmată și de grupe din alte facultăți. |
| Ancorare | `meeting_series.anchor_status` | Fixarea plasării unei serii cuplate înainte de publicare. |
| Raport de prepublicare | `PrePublishReport` | Verificarea, fără scriere, a unui *draft* față de angajamentele celorlalți, cu amprenta ei. |
| Lacăt pe semestru | `pg_advisory_xact_lock` | Lacăt consultativ (*advisory lock*) luat de orice operație care scrie în registru, ca aceste operații să se execute una câte una. |
| *Thread* de conflict | `conflict_thread` | Discuția dedicată unui conflict, cu participanți, propuneri, voturi și un rezultat. În interfață: „discuție”. |
| Propunere | `conflict_proposal` | O variantă de rezolvare (A, B, C sau scrisă de un participant), validată prin *what-if* (evaluare fără salvare). |
| Micro-solver | — | Căutare locală rapidă pentru o serie sau o ocurență, fără o generare completă. |
| Forță majoră | `constraint_override` | Excepție aprobată formal de la o constrângere hard, când nu există altă variantă. |

## 2. Fazele planificării

Pentru ca facultățile să lucreze simultan fără să se încurce, semestrul de planificare este împărțit în faze, configurate de SG pentru fiecare semestru.

```mermaid
flowchart LR
    P0["Faza 0 · SG<br/>calendar, săli,<br/>rezervări fixe"]
    P1["Faza 1 · Facultăți<br/>programe, grupe, discipline,<br/>profesori, restricții,<br/>disponibilități"]
    P2["Faza 2 · Cuplaje și ancore<br/>seriile cuplate<br/>și profesorii comuni<br/>foarte încărcați → held"]
    P3["Faza 3 · Generare în paralel<br/>fiecare facultate:<br/>GA + ajustări"]
    P4["Faza 4 · Publicare<br/>serializată, cu verificare<br/>cross-facultate"]
    P5["Faza 5 · Exploatare<br/>reprogramări punctuale,<br/>republicări, rezervări SG"]
    P0 --> P1 --> P2 --> P3 --> P4 --> P5
```

*Figura 8.1 — Fazele planificării unui semestru.*

- **Faza 0.** SG configurează calendarul (săptămânile didactice, perioadele de predare, zilele libere), sălile și rezervările fixe (evenimente, mentenanță).
- **Faza 1.** Secretariatele facultăților încarcă datele (programe, grupe, oferte, restricții), iar profesorii își declară disponibilitatea. Activitățile se desfășoară în paralel.
- **Faza 2.** Facultățile inițiază cuplajele, iar facultatea care planifică fiecare serie cuplată îi trimite plasarea. Plasarea trimisă devine imediat angajament provizoriu (`held`) pentru sală, profesor și grupele tuturor facultăților din audiență.
- **Faza 3.** Fiecare facultate generează și ajustează orarul în jurul cuplajelor deja fixate. Generările rulează independent; ocuparea externă a fiecăreia cuprinde angajamentele din faza 2 și orarele deja publicate.
- **Faza 4.** Fiecare facultate publică atunci când este gata. Publicările se serializează, iar conflictele rămase între facultăți deschid *threaduri* (secțiunile 6 și 8).
- **Faza 5.** La data de început a semestrului, un job programat trece semestrul în exploatare. Urmează reprogramările punctuale, republicările și rezervările din afara orarului (secțiunea 9).

**De ce faza 2 precede generarea.** Seriile cuplate leagă grupe din mai multe facultăți și sunt cel mai greu de mutat după ce restul orarului s-a construit în jurul lor. Fixate primele, ca angajamente `held`, ele devin ocupare externă stabilă pentru toți, iar faza 3 poate rula în paralel fără ca o facultate să aștepte după alta.

**Fazele sunt îndrumătoare, nu blocante.** O facultate poate genera și înainte de faza 3; vede atunci mai puțină ocupare externă și are șanse mai mari de conflicte la publicare. La fel, o facultate care nu a publicat până la începutul semestrului publică și după aceea. SG urmărește stadiul fiecărei facultăți pe ecranul de comandă și poate trimite mementouri, dar nu publică în locul facultăților.

Figura 8.2 arată cum se împart fazele între actori.

```mermaid
flowchart TD
    subgraph SG["Secretariat general"]
        A1["Configurează semestrul<br/>și fazele"]
        A2["Faza 0 · săli, rezervări fixe"]
    end
    subgraph SFI["SF inițiator"]
        B1["Faza 1 · date proprii"]
        B2["Faza 2 · inițiază cuplajul<br/>și trimite plasarea"]
        B3["Faza 3 · generează și ajustează"]
        B4["Faza 4 · publică"]
    end
    subgraph SFP["SF primitor"]
        C1["Faza 1 · date proprii"]
        C2{"Acceptă cuplajul<br/>și plasarea?"}
        C3["Faza 3 · generează în jurul<br/>cuplajelor ancorate"]
        C4["Faza 4 · publică"]
    end
    subgraph SYS["Sistem"]
        D1["Publicare serializată<br/>cu verificare cross-facultate"]
        D2{"Conflicte<br/>cross-facultate?"}
        D3["Threaduri de conflict"]
        D4["Semestrul trece în exploatare<br/>la data de început"]
    end
    A1 --> A2
    A2 --> B1
    A2 --> C1
    B1 --> B2 --> C2
    C1 --> C2
    C2 -- "nu · altă plasare sau respingere" --> B2
    C2 -- "da" --> B3
    C2 -- "da" --> C3
    B3 --> B4 --> D1
    C3 --> C4 --> D1
    D1 --> D2
    D2 -- "da" --> D3 --> D1
    D2 -- "nu" --> D4
```

*Figura 8.2 — Planificarea pe faze, împărțită pe actori. După ancorare, cele două facultăți generează independent, iar fiecare publică atunci când este gata.*

## 3. Ocuparea externă din perspectiva fluxului

### 3.1 Ce vede o generare

La pornirea unei generări, API-ul construiește un *snapshot* imutabil: seriile facultății, cu domeniile lor de valori precalculate, plus ocuparea externă. *Snapshotul* se salvează împreună cu sămânța generatorului pseudoaleator (*seed*), astfel încât rularea se poate repeta identic (N-08). Tabelul 8.2 arată sursele ocupării externe; mecanismul intern (hărțile de ocupare pe măști de săptămâni) este descris în [Algoritmul](06-algoritmul.md).

*Tabelul 8.2 — Sursele ocupării externe și tratarea lor de către generare.*

| Sursă | Resurse ocupate | Tratare |
|-------|-----------------|---------|
| Orarele publicate ale celorlalte facultăți (angajamente `confirmed`) | săli, profesori, grupe-frunză | hard |
| Angajamentele `held`: plasările trimise ale seriilor cuplate (chiar cu acordul încă nedecis), rezervările provizorii ale SG, locurile ținute de cererile de forță majoră | săli, profesori, grupe | hard |
| Rezervările SG (evenimente, examene, mentenanță) | săli | hard |
| Seriile cuplate planificate de alte facultăți, care includ grupe ale facultății curente | grupe-frunză, profesori | hard, fixe |
| Indisponibilitățile profesorilor (recurente și punctuale, în perioada de predare) | profesori | hard |
| *Drafturile* curente ale celorlalte facultăți | săli, profesori | soft, opțional |

Așa se rezolvă cerința R-08: un profesor care predă la trei facultăți nu are nicio restricție declarată în profil, dar la a doua și la a treia facultate intervalele ocupate deja de el apar automat ca indisponibile. La fel pentru sălile partajate.

Componenta soft, cu *drafturile* celorlalte facultăți, reduce coliziunile când două facultăți generează în paralel: fiecare evită, pe cât posibil, resursele pe care cealaltă le folosește deja în versiunea de lucru. Un secretariat nu vede însă detaliile *drafturilor* altor facultăți, ci doar această ocupare agregată (vezi [Securitate](11-securitate.md)).

### 3.2 Un snapshot poate îmbătrâni

O generare durează minute, timp în care altă facultate poate publica. Arhitectura nu încearcă să împiedice acest lucru, pentru că ar însemna să blocheze facultățile una după alta pe toată durata generării. În schimb, îl detectează în trei puncte succesive, fiecare mai strict decât precedentul:

```mermaid
flowchart LR
    G["Generare pe snapshot<br/>ocupare externă la pornire"]
    R["1 · Raport de prepublicare<br/>ocuparea curentă, fără scriere"]
    T["2 · Reverificare în tranzacție<br/>sub lacătul pe semestru"]
    X["3 · Constrângerea de excludere<br/>la fiecare rând scris"]
    G --> R --> T --> X
```

*Figura 8.3 — Cele trei puncte de detectare a unui conflict apărut după pornirea generării.*

Probabilitatea de a ajunge la al doilea sau la al treilea punct este redusă de fazele de planificare (cuplajele sunt fixate înainte de generare) și de penalizarea soft pentru resursele din *drafturile* celorlalte facultăți.

## 4. Cuplajele

### 4.1 Cine participă

Un **cuplaj** este o ofertă (predarea unei discipline într-un semestru) inițiată de o facultate și urmată și de grupe din alte facultăți sau programe (R-06). Rolurile sunt:

- **facultatea inițiatoare** deține oferta și o propune celorlalte, adăugând grupele lor în audiență;
- **facultatea primitoare** acceptă sau refuză includerea grupelor ei;
- **facultatea planificatoare** a fiecărei formații de studiu: implicit cea inițiatoare, dar seminariile grupelor unei facultăți primitoare pot fi planificate și ținute de acea facultate. Formațiile comune, de obicei cursul, le plasează inițiatoarea în faza 2, cu algoritmul sau manual, și le publică în orarul ei.

În exemplele capitolului, Andrei este secretariatul facultății inițiatoare, iar Mihaela secretariatul facultății primitoare, ale cărei grupe 320, 321 și 322 urmează împreună cursul de Statistică.

### 4.2 Două niveluri de stare

Un cuplaj are două niveluri de stare, care nu sunt strict succesive:

- **acordul** dintre facultăți, pe audiență: `proposed`, `accepted` sau `rejected`;
- **ancorarea** fiecărei serii cuplate: `none`, `pending_confirmation` sau `anchored`, urmată de publicarea orarului planificatorului.

Plasarea se poate trimite cât acordul este încă `proposed`, deci un cuplaj poate fi simultan cu acordul nedecis și cu plasarea trimisă.

```mermaid
stateDiagram-v2
    state "Acord pe audiență" as acord {
        [*] --> proposed: inițiatorul adaugă grupe<br/>din altă facultate
        proposed --> accepted: primitorul acceptă
        proposed --> rejected: primitorul refuză
        rejected --> proposed: renegociere
    }
    state "Ancorarea seriei cuplate" as serie {
        [*] --> none
        none --> pending_confirmation: planificatorul trimite plasarea<br/>ocurențe provizorii, angajamente held
        pending_confirmation --> anchored: confirmată de toate<br/>facultățile primitoare
        pending_confirmation --> none: respinsă<br/>held anulate
        anchored --> pending_confirmation: modificare prin thread
    }
```

*Figura 8.4 — Stările unui cuplaj: acordul dintre facultăți și ancorarea seriei cuplate.*

### 4.3 Trimiterea plasării și confirmarea ei

Algoritmul nu trimite nimic singur. Planificatorul alege explicit *draftul* a cărui plasare o trimite („Trimite plasarea”, `POST /series/{id}/anchor`). La trimitere, sub lacătul pe semestru, ca orice scriere în registru:

1. ocurențele seriei se materializează provizoriu;
2. angajamentele ei devin `held` pentru sală, profesor și grupele tuturor facultăților din audiență;
3. seria trece din `none` în `pending_confirmation`;
4. secretariatele primitoare primesc cererea de confirmare, ca *thread* de tip `coupling_anchor`, cu plasarea trimisă ca propunere unică.

Din acel moment, nimeni altcineva nu mai poate lua intervalele respective pentru acea sală, acele grupe și acel profesor. La primitor, seria apare în editor marcată „propunere · de validat”, iar generarea lui o vede ca ocupare externă.

Primitorul are trei răspunsuri:

- **Acceptă.** Dacă plasarea a fost deja trimisă, acceptarea cuplajului confirmă și ancorarea, în aceeași tranzacție. Când au confirmat toate facultățile primitoare, seria devine `anchored`; rândurile rămân `held` până la publicarea orarului planificatorului, când trec în `confirmed`.
- **Propune altă plasare.** Este o propunere nouă în *threadul* `coupling_anchor`, cu regulile de vot obișnuite (secțiunea 6). Seria rămâne `pending_confirmation` până la acord, iar la aplicarea propunerii rândurile `held` se mută pe noua plasare, în aceeași tranzacție.
- **Respinge**, cu motiv. Seria revine în `none`, ocurențele provizorii și rândurile `held` se anulează, iar *threadul* se închide. Inițiatorul vede motivul, iar *draftul* lui primește un avertisment de cuplaj respins.

```mermaid
sequenceDiagram
    autonumber
    actor A as Andrei · SF inițiator
    participant API as API
    participant DB as Registrul de angajamente
    participant C as Threaduri
    actor M as Mihaela · SF primitor
    A->>API: Trimite plasarea seriei cuplate (draftul ales)
    API->>DB: lacăt pe semestru, apoi reverificare
    API->>DB: ocurențe provizorii, angajamente held pentru sală, profesor, grupe
    API->>C: deschide thread coupling_anchor cu propunerea unică
    C-->>M: notificare și email, cerere de confirmare
    alt acceptă
        M->>API: acceptă cuplajul
        API->>DB: acord accepted, ancorare confirmată
        API-->>A: seria devine anchored când confirmă toți primitorii
    else propune altă plasare
        M->>C: propunere nouă, validată prin what-if
        C-->>A: vot pe noua plasare
    else respinge
        M->>API: respinge, cu motiv
        API->>DB: held anulate, seria revine în none
        API-->>A: motivul și avertismentul de cuplaj respins
    end
```

*Figura 8.5 — Trimiterea și confirmarea plasării unei serii cuplate.*

### 4.4 Garanțiile cuplajului

- **Pentru primitor:** un cuplaj neacceptat nu intră în orarul lui publicat; plasarea trimisă se ține provizoriu până la decizia lui, iar ancorarea nu se face fără confirmarea lui.
- **Pentru ambele părți:** cât timp un cuplaj este nedecis (acord `proposed` sau serie `pending_confirmation`), nici inițiatorul, nici primitorul nu poate publica. Cuplajul nedecis este doar avertisment la verificarea datelor și la generare, unde cursul se planifică provizoriu cu grupele ambelor facultăți, dar devine blocant la publicare (secțiunea 8). Inițiatorul se deblochează când cuplajul este acceptat sau retras; primitorul se deblochează singur, acceptând sau respingând.
- **La plasare,** motorul vede ocuparea tuturor grupelor din audiență, inclusiv a celor din alte facultăți, deci alege, dacă există, un interval liber pentru toți.
- **Capacitatea.** Audiența cumulată poate depăși cea mai mare sală. Verificarea datelor semnalează situația, iar soluțiile sunt împărțirea în două formații (două serii de curs), o sală virtuală sau hibridă ori, în ultimă instanță, o forță majoră de tip capacitate.
- **Când nu există alt interval** (R-07), suprapunerea dintre seria cuplată și o altă activitate obligatorie a grupei devine o cerere de forță majoră (secțiunea 7).

## 5. Detectarea conflictelor

### 5.1 Ce este un conflict

Un conflict hard este o încălcare a uneia dintre constrângerile obligatorii ale orarului: o sală ocupată de două activități, un profesor în două locuri, o grupă cu două activități suprapuse, o sală sub capacitate sau nepotrivită, un profesor indisponibil, o sală rezervată de SG. Catalogul complet al constrângerilor hard și soft este în [Algoritmul](06-algoritmul.md).

Recurența se exprimă prin **măști de săptămâni**: fiecare activitate ocupă aceeași zi și oră într-o mulțime de săptămâni didactice, reprezentată pe biți. Două activități se suprapun doar dacă au aceeași resursă, intervale orare care se intersectează **și** măști care au săptămâni comune. Un seminar în săptămânile impare și altul în cele pare, în aceeași sală și la aceeași oră, nu sunt în conflict. Gravitatea unei suprapuneri este numărul de săptămâni comune.

### 5.2 Conflicte interne și conflicte cu alte părți

Distincția centrală a fluxului este între:

- **conflictele interne**, care implică doar seriile unei facultăți și resurse pe care doar ea le folosește. Ele **nu deschid threaduri și nu produc emailuri**: se rezolvă în editor, cu reparările propuse de micro-solver. Prima publicare după generarea în paralel nu inundă astfel pe nimeni cu zeci de discuții;
- **conflictele cu resursele altor părți** (altă facultate, SG, un profesor comun). Doar acestea pot deveni *threaduri*.

### 5.3 Unde se detectează

Toate verificările folosesc **același evaluator**: algoritmul genetic, micro-solverul, harta de fezabilitate afișată la *drag & drop*, raportul de prepublicare și reverificarea din tranzacția de publicare. O plasare nu poate fi fezabilă în editor și în conflict la publicare pentru aceeași stare a datelor.

*Tabelul 8.3 — Momentele în care se detectează conflictele.*

| Moment | Ce se verifică | Efect |
|--------|----------------|-------|
| Verificarea datelor (*preflight*), înainte de generare | fezabilitatea structurală a datelor: capacități, recurențe ambigue, cuplaje nedecise | blocante sau avertismente, cu legături spre corectură |
| Mutarea în editor | fiecare poziție posibilă a activității ridicate (harta de fezabilitate) | verde, galben sau roșu; o plasare pe roșu nu se salvează, ci deschide propuneri sau o discuție |
| Raportul de prepublicare | *draftul* față de ocuparea externă curentă, fără angajamentele proprii | conflicte interne, conflicte cu alte părți, cuplaje nedecise, avertismente |
| Tranzacția de publicare | același raport, recalculat sub lacăt | publicare, refuz cu raport actualizat sau deschiderea *threadurilor* |
| Scrierea în registru | constrângerea de excludere pe fiecare rând | plasă de siguranță: o violare anulează tranzacția |
| După publicare | indisponibilități punctuale, rezervări SG, zile libere peste ocurențe publicate | deschiderea automată a unui *thread* |

### 5.4 „Întâi te muți tu” și gruparea

Pentru fiecare conflict cu o altă parte, micro-solverul caută **întâi** variante care modifică doar *draftul* facultății care publică, pentru că resursele celorlalți sunt deja publicate sau ancorate. Dacă există, secretariatul le aplică direct, fără *thread*. Un *thread* se deschide doar când singura soluție cere ca altcineva să se mute sau o forță majoră.

Un *thread* acoperă un **conflict logic**: aceeași pereche de serii sau aceeași resursă în același interval, nu fiecare săptămână sau fiecare grupă-frunză în parte. Deschiderea folosește o cheie de deduplicare (`dedupe_key`), deci o nouă încercare de publicare nu creează discuții duplicate.

## 6. Threadurile de conflict

Un *thread* este un conflict, o discuție și un rezultat (R-13). În interfață se numește „discuție”.

### 6.1 Originea unui thread

*Tabelul 8.4 — Situațiile care deschid automat un thread.*

| Origine (`origin`) | Când |
|--------------------|------|
| `publish_check` | verificarea cross-facultate de la publicare găsește o suprapunere pe care facultatea nu o poate rezolva singură |
| `unavailability` | un profesor declară o indisponibilitate punctuală care afectează ocurențe publicate (R-14) |
| `booking` | SG rezervă o sală pentru un eveniment peste ocurențe publicate |
| `coupling_anchor` | planificatorul trimite plasarea unei serii cuplate, pe care facultățile primitoare o confirmă |
| `holiday` | ocurențe căzute într-o zi liberă, care trebuie recuperate |
| `manual` | un participant deschide o discuție pe o plasare |

### 6.2 Participanții

*Tabelul 8.5 — Rolurile într-un thread.*

| Rol în *thread* | Cine | Votul este obligatoriu |
|-----------------|------|------------------------|
| `owner` | secretariatul facultății care deține seria ce se mută (și, la un *thread* `booking`, facultatea care se mută) | da |
| `affected` | secretariatele celorlalte facultăți implicate | da |
| `affected` | profesorii ale căror ore se mută | da |
| `approver` | secretariatul general, pentru forța majoră și escaladări; la un *thread* `booking` nu votează mutările, ci decide la escaladare | doar pentru forța majoră |
| `observer` | studenții grupelor afectate | nu; află rezultatul din notificările de modificare a orarului |

Se presupune, ca ipoteză de lucru a sistemului, că profesorii trebuie să accepte explicit mutarea orelor lor, nu doar să fie informați; termenul cu escaladare evită blocarea.

**Decanatul** facultăților implicate nu este participant: citește *threadul* în timp real și scrie mesaje, dar nu votează și nu propune. Îl poate urmări („Urmărește discuția”), iar cât îl urmărește primește notificările de activitate. Independent de urmărire, primește anunțurile despre *threadurile* facultății (deschidere, escaladare, rezolvare).

### 6.3 Propunerile

O propunere are un tip de acțiune și o listă de modificări.

*Tabelul 8.6 — Tipurile de propuneri.*

| `action_type` | Ce face |
|---------------|---------|
| `move` | mută o serie sau o ocurență în altă zi, oră, sală sau paritate |
| `swap` | interschimbă două serii, de obicei ale aceleiași facultăți |
| `change_room` | schimbă doar sala |
| `split_weeks` | schimbă paritatea sau împarte seria pe săptămâni |
| `cancel_occurrence` + `makeup` | anulează o ocurență și programează recuperarea |
| `substitute_teacher` | păstrează ocurența, cu alt profesor, verificat la disponibilitate |

Propunerile vin din trei surse: **micro-solverul** (variantele A, B, C, calculate la deschidere), **participanții** (orice participant poate scrie o variantă) și **SG**, la escaladare. Fiecare propunere afișează efectul calculat prin *what-if*, de exemplu „0 conflicte noi · grupa 621 are o fereastră de 2 h marți · profesorul începe la 08:30 în loc de 10:00”. Calculul este rapid: cel mult 300 ms pentru verificarea unei mutări și cel mult 2 s pentru trei propuneri cu lanț de mutări (N-02).

**Bucla de validare** (R-16). O propunere care ar crea conflicte hard noi este marcată `invalid` și nu poate fi votată. Validitatea se reevaluează ori de câte ori starea de referință se schimbă: la deschiderea paginii, înainte de înregistrarea unui vot și, obligatoriu, în tranzacția de aplicare. O propunere devenită invalidă nu mai redevine validă; dacă situația se schimbă, se adaugă o propunere nouă, astfel încât voturile date unei variante nu se transferă tacit asupra alteia. O propunere invalidă care este totuși singura variantă poate deveni punctul de plecare pentru o cerere de forță majoră (secțiunea 7) sau pentru un *thread* nou, legat de cel curent.

```mermaid
stateDiagram-v2
    [*] --> valid: what-if fără conflicte noi
    [*] --> invalid: what-if cu conflicte noi
    valid --> valid: vot
    valid --> invalid: starea s-a schimbat
    valid --> accepted: aprobată de toți obligatorii<br/>sau aleasă de SG
    accepted --> applied: aplicare reușită
    accepted --> invalid: reverificare eșuată
    valid --> withdrawn: retrasă de autor, fără aprobări
    valid --> superseded: thread închis cu altă propunere
    invalid --> superseded: thread închis
    applied --> [*]
    withdrawn --> [*]
    superseded --> [*]
```

*Figura 8.6 — Ciclul de viață al unei propuneri.*

### 6.4 Votul prin aprobare și ciclul de viață al threadului

Votul este **prin aprobare** [Brams și Fishburn, 1978]: fiecare participant obligatoriu poate aproba oricâte dintre propunerile valide. Câștigă **prima propunere aprobată de toți participanții obligatorii**. Dacă participanții aleg variante diferite, *threadul* îi arată fiecăruia ce au aprobat ceilalți („Mai lipsește aprobarea Mihaelei”), ca să poată converge; dacă nu converg până la termen, *threadul* se escaladează.

```mermaid
stateDiagram-v2
    [*] --> open
    open --> voting: propuneri calculate
    voting --> voting: vot, propunere nouă, mesaj
    voting --> applying: o propunere aprobată<br/>de toți obligatorii
    applying --> resolved: aplicare reușită
    applying --> voting: reverificare eșuată<br/>după vot
    applying --> escalated: reverificare eșuată<br/>după decizia SG
    voting --> escalated: termen depășit<br/>sau cerere de forță majoră
    escalated --> applying: SG alege o propunere
    escalated --> overridden: forță majoră aprobată
    escalated --> voting: forță majoră respinsă,<br/>se cer variante noi
    overridden --> resolved
    open --> cancelled: conflictul a dispărut
    voting --> cancelled: conflictul a dispărut
    escalated --> cancelled: conflictul a dispărut
    open --> expired: arhivarea semestrului
    voting --> expired: arhivarea semestrului
    escalated --> expired: arhivarea semestrului
    resolved --> [*]
    cancelled --> [*]
    expired --> [*]
```

*Figura 8.7 — Ciclul de viață al unui thread de conflict.*

La deschidere, *threadul* primește direct propunerile A, B și C, deja validate, deci intră în `voting` fără să aștepte; starea `open` durează doar cât se calculează propunerile, de exemplu când calculul trece pe coada de lucru a micro-solverului. Un *thread* se anulează singur (`cancelled`) dacă o altă modificare face conflictul să dispară, iar la arhivarea semestrului discuțiile încă deschise se închid ca expirate.

### 6.5 Aplicarea atomică

Aplicarea este **automată**: votul care completează aprobările tuturor participanților obligatorii, din aplicație sau din email, o declanșează în aceeași cerere, fără un buton „Aplică”. Cât rulează, toți participanții văd „Se aplică B…”, apoi „Rezolvat: B a fost aplicată”. O decizie explicită („Decide”) există doar pentru SG, la escaladări.

Pașii se execută într-o singură tranzacție (R-17):

1. lacătul pe semestru, luat ca primă instrucțiune, apoi reverificarea *what-if* pe starea curentă;
2. actualizarea plasărilor, cu o republicare incrementală a versiunii publicate, sau a ocurențelor punctuale;
3. mutarea angajamentelor; constrângerea de excludere validează din nou fiecare rând;
4. închiderea *threadului* (`resolved`, propunerea acceptată, mesaj de sistem) și evenimentul de audit;
5. după *commit*: notificări și emailuri către participanți, decanate și urmăritori, notificările de modificare pentru studenții afectați, actualizarea fluxurilor de calendar ICS.

Dacă reverificarea sau registrul resping propunerea, nimic nu se aplică: propunerea devine `invalid`, iar *threadul* revine, cu explicația, în starea din care a intrat (`voting` sau, după o decizie a SG, `escalated`).

Aplicarea poate modifica orarul **altei facultăți** decât a celei care votează. Ea rulează într-un context de sistem auditat, în care propunerea acceptată este autorizarea, iar politicile de securitate la nivel de rând permit scrierea doar pe obiectele listate în propunere (vezi [Securitate](11-securitate.md)).

```mermaid
sequenceDiagram
    autonumber
    participant SRC as Sursa · publicare
    participant CT as Threaduri
    participant WI as Evaluator what-if
    participant DB as Baza de date
    participant N as Notificări
    actor A as SF proprietar
    actor M as SF afectat
    actor P as Profesor
    SRC->>CT: deschide thread pentru conflictul logic
    CT->>WI: cere 3 propuneri
    WI-->>CT: A, B, C cu efectele lor
    CT->>N: thread deschis
    N-->>A: in-app și email cu butoanele Aprob A / B / C
    N-->>M: in-app și email
    N-->>P: in-app și email
    M->>CT: aprobă B
    A->>CT: aprobă A și B
    P->>CT: aprobă B, din email
    CT->>DB: B are toate aprobările, începe tranzacția
    DB->>DB: lacăt pe semestru, prima instrucțiune
    CT->>WI: reverifică B pe starea curentă
    alt B încă validă
        CT->>DB: plasări, ocurențe, angajamente, thread resolved
        CT->>N: thread rezolvat, după commit
        N-->>A: rezolvat
        N-->>M: rezolvat
        N-->>P: rezolvat, calendar actualizat
    else B a devenit invalidă
        CT->>DB: B invalid, thread înapoi la vot
        CT->>N: propunere invalidată, cu motivul
    end
```

*Figura 8.8 — Un thread cross-facultate, de la deschidere la aplicarea atomică.*

### 6.6 Emailul și acțiunile rapide

Fiecare participant obligatoriu primește un email cu descrierea conflictului, propunerile cu efectele lor și butoanele „Aprob A / B / C” sau „Discută în aplicație” (R-16). Butoanele poartă ***tokenuri* de acțiune** opace: de unică folosință, cu un singur scop (votul pentru o propunere, confirmarea ancorării unui cuplaj sau deschiderea discuției), legate de destinatar și de obiectul acțiunii, stocate doar ca amprentă criptografică. Linkul deschide o pagină de confirmare; acțiunea se execută doar la confirmarea explicită pe pagină, nu la simpla deschidere, ca să nu fie declanșată de scanerele de linkuri ale clienților de email. Mecanismul este detaliat în [Securitate](11-securitate.md) și în [API și timp real](10-api-si-timp-real.md).

Un *token* expiră la termenul *threadului* (cel mult 7 zile) și este invalidat de orice schimbare de stare a *threadului* sau a propunerii. Pagina de confirmare arată atunci starea actuală („Discuția a fost rezolvată între timp cu propunerea A.”).

Propunerile noi și cererile de vot ajung **imediat** la participanții obligatorii, altfel bucla de validare ar încetini. Mesajele de discuție pot merge în rezumatul periodic (*digest*), după preferințe. Actualizările din *thread* sosesc în timp real pentru cine este conectat.

### 6.7 Termenele și escaladarea

Fiecare *thread* are un termen (`due_at`). Ca ipoteză de lucru, implicit 3 zile lucrătoare în faza de planificare și 24 de ore în timpul semestrului, pentru reprogramările care afectează săptămâna următoare; valorile sunt configurabile. La depășire, un job periodic escaladează *threadul* la SG, care poate:

- **alege o propunere** în numele părților, cu motivare; alegerea trece prin același mecanism de aplicare (tranzacție, lacăt, reverificare), iar o reverificare eșuată lasă *threadul* escaladat;
- **cere variante noi**, cu un termen nou, iar discuția revine la vot.

SG nu depune cereri de forță majoră; o cere secretariatul unei facultăți implicate, iar SG o decide (secțiunea 7).

## 7. Forța majoră

Forța majoră este excepția formală de la o constrângere hard, acordată când nu există altă variantă (R-07). Ea transformă o suprapunere inevitabilă dintr-o eroare într-o decizie asumată, auditată și vizibilă.

### 7.1 Ce se poate aproba

*Tabelul 8.7 — Tipurile de suprapuneri și admisibilitatea lor ca forță majoră.*

| Tip | Permis? | Motiv |
|-----|---------|-------|
| `group_overlap` — o grupă are două activități suprapuse (tipic: cuplaj față de o disciplină proprie) | da, cu motivare | studenții pot recupera o activitate; decizia este a instituției |
| `capacity` — sală sub capacitate pentru o audiență cuplată | da, cu motivare | se poate compensa prin transmisie sau prin locuri suplimentare |
| `room_double` — două activități în aceeași sală | nu | fizic imposibil; activitățile online nu ocupă sală, iar sălile divizibile se modelează ca săli separate |
| `teacher_double` — un profesor în două locuri | nu | fizic imposibil |

Lista tipurilor aprobabile este o ipoteză de lucru a sistemului, de confirmat cu secretariatele. Sălile și profesorii nu pot fi niciodată scutiți, iar regula este impusă chiar de baza de date.

### 7.2 Cine cere și pe ce

- **Cine cere:** orice secretariat de facultate implicat, dintr-un *thread* sau din verificarea datelor. Din editor nu se cere: o plasare pe roșu duce la propuneri sau la discuție. SG nu depune cereri.
- **Pe ce se cere:** pe conflictul existent al *threadului* sau pe o propunere a *threadului*, invalidă doar din cauza unei suprapuneri de grupă. În al doilea caz, obiectul cererii este conflictul pe care îl creează propunerea (de exemplu, grupa 322, marți 11:30, săptămânile 9, 11 și 13), nu conflictul inițial.
- **Obiectul este precis:** perechea de serii, săptămânile și grupele-frunză afectate. Forța majoră nu este o scutire generală, ci permite exact suprapunerea descrisă.

### 7.3 Cine aprobă

Aprobă **secretariatul general**. Instituția poate configura **dubla aprobare**: atunci aprobă și decanatul facultății ale cărei grupe suportă excepția (fiecare decanat, dacă sunt afectate grupe din mai multe facultăți). Aprobatorii primesc cererea în paralel și decid în orice ordine; fiecare decizie se înregistrează separat. Cererea este aprobată când au aprobat toți cei ceruți și respinsă dacă oricare o respinge. Fără dubla aprobare, decanatul facultății afectate este doar informat de cerere și de decizie, la fel ca decanatul facultății care cere.

### 7.4 Locul ținut și rezultatele posibile

Fiecare pas se execută într-o tranzacție, sub lacătul pe semestru:

- **La depunerea unei cereri pe o propunere**, locul propunerii se ține: angajamentele ei (sala, profesorul, grupele) se scriu `held`, pe numele propunerii, **fără** angajamentele de grupă ale suprapunerii care face obiectul cererii. Dacă locul s-a ocupat între timp, cererea este refuzată, iar propunerea devine invalidă.
- **La ultima aprobare cerută**, propunerea se aplică: rândurile `held` trec în `confirmed`, se scriu angajamentele suprapunerii, singurele cu marcajul de forță majoră, ocupările vechi ale seriei se anulează, iar *threadul* trece în `overridden`, apoi în `resolved`. O rezervare SG aflată în discuție devine definitivă.
- **La respingere**, de către oricare aprobator, rândurile `held` se anulează și *threadul* revine la vot.
- **Eșecul rezidual la aprobare.** În cazuri rare, aplicarea tot eșuează (o sală scoasă din uz, o indisponibilitate nouă a profesorului). Tranzacția se anulează, iar într-o tranzacție nouă cererea este respinsă **automat**, ca decizie a sistemului: propunerea devine invalidă, locul ținut se eliberează, *threadul* revine la vot, iar solicitantul, aprobatorii și participanții sunt anunțați. Cererea nu rămâne în așteptare.
- **Threadul anulat sau semestrul arhivat.** Dacă *threadul* se anulează pentru că între timp conflictul a dispărut, ori semestrul se arhivează, cererile încă în așteptare se resping automat, iar locurile lor ținute se eliberează.

```mermaid
stateDiagram-v2
    [*] --> requested: cerere cu motivare<br/>locul propunerii ținut held
    state requested {
        [*] --> awaiting_approvals
        awaiting_approvals --> awaiting_approvals: o aprobare,<br/>mai sunt aprobatori
    }
    requested --> approved: toți au aprobat<br/>și reverificarea reușește
    requested --> rejected: respinsă de un aprobator
    requested --> rejected: eșec rezidual,<br/>decizie a sistemului
    requested --> rejected: thread anulat<br/>sau semestru arhivat
    approved --> revocation_pending: revocată de SG
    revocation_pending --> revoked: suprapunerea mutată<br/>sau anulată
    rejected --> [*]
    revoked --> [*]
```

*Figura 8.9 — Ciclul de viață al unei forțe majore.*

### 7.5 Efectul în orar și în baza de date

- **În registru,** doar angajamentele de **grupă** ale suprapunerii aprobate primesc legătura cu forța majoră (`override_id`) și sunt scoase din constrângerea de excludere. Un *trigger* amânat verifică la *commit* că suprapunerea rămasă este exact cea aprobată. Sala și profesorul rămân protejați.
- **În algoritm,** forța majoră aprobată intră în *snapshoturi*: perechea respectivă nu mai este penalizată pentru acele săptămâni și grupe.
- **În interfață,** cardurile activităților au o insignă vizibilă „forță majoră”, cu motivarea.
- **Durata:** valabilă pe semestru și revocabilă de SG. Revocarea redeschide conflictul ca *thread* nou, legat de cel inițial, și trece forța majoră în `revocation_pending`: ea nu mai intră în *snapshoturi* și nu mai marchează angajamente noi, dar cele existente își păstrează marcajul (altfel ar încălca imediat constrângerea). Forța majoră devine `revoked` abia după ce suprapunerea a fost mutată sau anulată.
- **Auditul:** cine a cerut, cine a aprobat, când și de ce, cu un raport exportabil pe semestru (N-05).

## 8. Publicarea serializată

### 8.1 Două etape, două cereri

Publicarea are două etape, cu câte o cerere:

1. **Raportul de prepublicare** (`POST /versions/{id}/publish-report`) rulează în afara oricărei tranzacții și nu scrie nimic. Evaluatorul verifică *draftul* față de ocuparea externă curentă, fără angajamentele proprii ale facultății, iar raportul întoarce lista problemelor și o amprentă a rezultatului (`reportHash`). Aici facultatea își repară singură ce ține doar de ea.
2. **Publicarea propriu-zisă** (`POST /versions/{id}/publish`) retrimite amprenta raportului văzut (`expectedReportHash`), eticheta de versiune a *draftului* (`If-Match`) și o cheie de idempotență. Ea rulează într-o singură tranzacție, sub lacătul pe semestru, și reface raportul pe starea curentă. Raportul de la pasul 1 poate fi depășit între timp; decide reverificarea din tranzacție.

```mermaid
flowchart TD
    A(["SF apasă «Publică orarul»"]) --> R["Raport de prepublicare<br/>fără scriere"]
    R --> RI{"Conflicte interne?"}
    RI -- "da" --> RF["Micro-solverul propune reparări<br/>SF le aplică în draft<br/>fără threaduri, fără email"]
    RF --> R
    RI -- "nu" --> RX{"Conflicte cu<br/>alte părți?"}
    RX -- "da" --> Q["Întâi te muți tu:<br/>mutări doar în draftul propriu"]
    Q --> RX2{"Mai rămân?"}
    RX2 -- "nu" --> R
    RX2 -- "da" --> P
    RX -- "nu" --> P["SF confirmă rezumatul<br/>cererea de publicare"]
    P --> C["Tranzacție · lacăt pe semestru<br/>raport recalculat"]
    C --> E{"Amprenta diferă?"}
    E -- "da" --> K["409 · raport actualizat"] --> R
    E -- "nu" --> XI{"Conflicte interne<br/>sau cuplaj nedecis?"}
    XI -- "da" --> KI["409 · blocante"] --> R
    XI -- "nu" --> X{"Conflicte cu<br/>alte părți?"}
    X -- "da" --> L["409 · threaduri deschise<br/>propuneri A, B, C, notificări"]
    L --> O(["Rezolvare în threaduri"])
    O -. "reia" .-> A
    X -- "nu" --> V{"Versiunea e încă draft<br/>și nemodificată?"}
    V -- "nu" --> K2["409 sau 412 · starea curentă"] --> R
    V -- "da" --> F["Materializare ocurențe<br/>scriere angajamente"]
    F --> G2{"Violarea constrângerii<br/>de excludere?"}
    G2 -- "da" --> K3["Rollback · 409"] --> R
    G2 -- "nu" --> H["Versiunea devine publicată<br/>commit"]
    H --> I["Notificări, calendar ICS,<br/>rebase pentru drafturile deschise"]
    I --> J(["Orar publicat"])
```

*Figura 8.10 — Fluxul publicării, de la raport la orarul publicat.*

### 8.2 Ordinea verificărilor în tranzacție

Tranzacția de publicare face verificările într-o ordine fixă. Prima verificare care eșuează oprește publicarea, iar *draftul* rămâne neschimbat.

*Tabelul 8.8 — Rezultatele tranzacției de publicare, în ordinea verificărilor.*

| # | Verificare | Rezultat dacă eșuează |
|---|------------|-----------------------|
| 1 | Amprenta raportului recalculat este egală cu `expectedReportHash` | `409 publishing.publish.concurrent_change`, cu raportul actualizat; interfața îl reafișează („Între timp, altă facultate a publicat…”) |
| 2 | Nu există conflicte interne | `409 publishing.publish.internal_conflicts` |
| 3 | Facultatea nu este parte la un cuplaj nedecis | `409 publishing.publish.coupling_pending`, cu legătura spre cuplaj |
| 4 | Nu există conflicte noi cu alte părți | se deschid *threadurile* (fără duplicate), iar răspunsul este `409 publishing.publish.conflicts_found`; se confirmă doar crearea *threadurilor* |
| 5 | Versiunea este încă `draft`, fără reconciliere în curs, iar eticheta ei corespunde cu `If-Match` | `409 publishing.publish.already_published`, `409 publishing.version.needs_reconciliation` sau `412` |
| 6 | Scrierea angajamentelor respectă constrângerea de excludere | *rollback* și `409 publishing.publish.conflicts_found` |
| — | Toate verificările trec | `200`, cu rezultatul publicării (ocurențe, angajamente, diferențe) |

Doar pe un raport curat versiunea trece în starea tranzitorie `candidate`, printr-o actualizare condiționată. Se calculează diferența față de versiunea publicată, la nivel de ocurență, se materializează ocurențele și se scriu angajamentele în lot. Rândurile `held` ale seriilor cuplate ale facultății trec în `confirmed` printr-o actualizare pe loc, nu prin inserarea unui rând nou, care s-ar ciocni cu el însuși. La final, versiunea nouă devine `published`, iar cea anterioară `superseded`.

```mermaid
sequenceDiagram
    autonumber
    actor SF as Secretariat facultate
    participant API as Serviciul de publicare
    participant WI as Evaluator
    participant DB as PostgreSQL
    participant AFT as Efecte după commit
    SF->>API: publish-report
    API->>WI: draft și ocupare externă actuală
    WI-->>API: probleme și amprentă
    API-->>SF: 200 raport și reportHash, fără scrieri
    SF->>API: publish cu expectedReportHash și If-Match
    API->>DB: BEGIN READ COMMITTED
    API->>DB: lacăt pe semestru, prima instrucțiune
    API->>WI: recalculează raportul pe starea curentă
    alt raportul nu e curat
        API->>DB: ROLLBACK sau COMMIT doar pentru threaduri
        API-->>SF: 409 cu codul verificării
    else raport curat
        API->>DB: draft în candidate, actualizare condiționată
        API->>DB: ocurențe, angajamente în lot, held în confirmed
        alt violare a constrângerii de excludere
            DB-->>API: eroare 23P01
            API->>DB: ROLLBACK
            API-->>SF: 409 conflicts_found
        else scrieri acceptate
            API->>DB: candidate în published, anterioara în superseded
            API->>DB: COMMIT, triggerul verifică forța majoră
            API-->>SF: 200 rezultatul publicării
            API-)AFT: rebase drafturi, emailuri, timp real, ICS
        end
    end
```

*Figura 8.11 — Tranzacția de publicare cu verificare cross-facultate.*

### 8.3 Lacătul pe semestru

Lacătul pe semestru este un lacăt consultativ al tranzacției (`pg_advisory_xact_lock`), cu o cheie derivată din identificatorul semestrului. **Toate** operațiile care scriu în registrul de angajamente îl iau, ca primă instrucțiune:

- publicarea, inclusiv cea parțială;
- aplicarea unei propuneri, inclusiv decizia SG la escaladare;
- trimiterea plasării unui cuplaj și respingerea ei;
- rezervările SG;
- cererea de forță majoră pe o propunere, aprobarea, respingerea și revocarea forței majore, inclusiv respingerea automată de către sistem;
- reprogramările punctuale;
- arhivarea semestrului, care anulează rândurile `held` rămase.

Dacă una dintre aceste operații ar scrie fără lacăt, reverificarea unei publicări concurente nu i-ar vedea angajamentul, iar conflictul ar fi prins doar de constrângerea de excludere, ca eroare tehnică, fără un raport explicativ. Mutările din editor, care modifică doar *draftul*, nu iau lacătul, pentru că nu scriu în registru.

Trei detalii fac mecanismul corect:

- **Nivelul de izolare.** Tranzacțiile rulează în `READ COMMITTED`: fiecare instrucțiune primește o imagine nouă a datelor, deci reverificarea de după obținerea lacătului vede tot ce au comis operațiile serializate anterior. În `REPEATABLE READ`, imaginea s-ar fixa la prima instrucțiune, adică înainte de așteptarea la lacăt, iar reverificarea ar fi oarbă la publicarea concurentă.
- **Ordinea blocărilor.** După lacătul pe semestru, blocările pe rânduri se iau mereu în aceeași ordine (versiune, ocurențe, angajamente, *thread*), ca să nu apară interblocaje.
- **Efectele din afara bazei** (rebase, notificări, mesaje în timp real, fluxuri ICS) rulează după *commit*. Tranzacția scrie mesajele într-un tabel de *outbox*, iar un dispecer le pune în coadă după confirmare; nu există astfel notificări pentru o publicare anulată.

Scrierile devin strict secvențiale pe semestru. La volumul unei universități (câteva publicări pe zi în faza 4, rezervări ocazionale) așteptarea este de ordinul secundelor. Ținta pentru verificarea cross-facultate la publicare este de cel mult 5 s pentru o facultate, inclusiv materializarea ocurențelor (N-03); de aceea angajamentele se inserează în lot, cu `INSERT … SELECT FROM unnest(…)`. Încadrarea în țintă se măsoară la implementare (vezi [Testare și evaluare](13-testare-si-evaluare.md)).

### 8.4 Plasa de siguranță

Constrângerea de excludere pe registrul `commitment` interzice două angajamente active suprapuse pe aceeași sală, același profesor sau aceeași grupă-frunză, cu excepția angajamentelor de grupă marcate cu o forță majoră aprobată [The PostgreSQL Global Development Group, 2025a; The PostgreSQL Global Development Group, 2025b]. Dacă, printr-un defect, reverificarea scapă ceva, constrângerea respinge scrierea, tranzacția se anulează și cererea primește `409 publishing.publish.conflicts_found`, iar conflictul apare în raportul următor. Nu se poate ajunge la o sală rezervată de două ori (N-04). Detaliile constrângerii sunt în [Modelul de date](05-modelul-de-date.md).

### 8.5 Stările versiunii de orar

```mermaid
stateDiagram-v2
    [*] --> draft: versiune nouă sau generare încheiată
    draft --> draft: mutări, rebase, publicare refuzată
    draft --> candidate: raport curat sub lacăt
    candidate --> draft: violarea constrângerii, rollback
    candidate --> published: materializare reușită
    [*] --> candidate: propunere acceptată<br/>pe o serie publicată
    published --> superseded: altă versiune publicată
    draft --> discarded: renunțare sau arhivare
    superseded --> [*]
    discarded --> [*]
```

*Figura 8.12 — Ciclul de viață al unei versiuni de orar.*

Starea `draft` este singura editabilă. Starea `candidate` există doar în interiorul tranzacției de publicare: intrarea și ieșirea din ea au loc în aceeași tranzacție, deci o eroare nu lasă versiunea blocată. Un orar are cel mult o versiune publicată. A doua intrare în `candidate`, direct din starea inițială, este publicarea „patch”: o propunere acceptată într-un *thread*, care mută o serie publicată, produce o versiune nouă, publicată imediat.

### 8.6 Totul sau nimic, cu o excepție

Un orar cu conflicte cross-facultate nerezolvate nu se publică: fie se publică întreaga versiune, cu toate ocurențele și angajamentele ei, fie nimic. Se presupune că, atunci când calendarul o impune, SG poate permite **publicarea parțială** pentru o facultate și un semestru, cu motivare. Permisiunea se înregistrează, iar publicarea o face tot secretariatul facultății, fără seriile în conflict, care rămân marcate „în rezolvare”. SG nu publică orarul unei facultăți.

## 9. Modificările după publicare

### 9.1 Republicarea

Orarele se publică, apoi evoluează (R-20). O versiune publicată nu se mai modifică: orice schimbare se face într-un *draft* nou, cu o **săptămână de efect** (`effective_from_week`, implicit săptămâna următoare).

- Săptămânile anterioare săptămânii de efect nu se modifică: ce s-a ținut deja nu se rescrie.
- Diferențele se calculează la nivel de ocurență, doar de la săptămâna de efect încolo; profesorii și studenții afectați primesc „ce s-a schimbat pentru tine”.
- Reprogramările punctuale făcute deja pe seriile nemodificate se păstrează; cele ale seriilor modificate devin „de revăzut”.
- O generare de replanificare poate folosi criteriul de **stabilitate**, care penalizează mutările față de orarul publicat, ca problemă de perturbare minimă [Müller et al., 2005] (vezi [Algoritmul](06-algoritmul.md)).

### 9.2 Rebase și reconciliere

Când versiunea publicată a unei facultăți se schimbă (de exemplu, după aplicarea unei propuneri dintr-un *thread*), *drafturile* deschise bazate pe versiunea veche primesc automat modificările pe seriile pe care nu le-au atins. Seriile modificate în ambele părți intră într-o **listă de reconciliere**, iar un *draft* nereconciliat nu se poate publica (`409 publishing.version.needs_reconciliation`). Rebase-ul rulează ca job separat, după *commit*, ca tranzacția de publicare să rămână scurtă.

### 9.3 Indisponibilitățile punctuale și reprogramările

Un profesor declară o indisponibilitate punctuală, de exemplu o conferință (R-14). Aplicația identifică ocurențele afectate, la toate facultățile, iar micro-solverul propune variante pentru fiecare, fără a reporni generarea (R-15). O reprogramare punctuală privește o singură ocurență și folosește o mască de un singur bit.

```mermaid
sequenceDiagram
    autonumber
    actor P as Profesor
    participant API as API
    participant MS as Micro-solver
    participant C as Threaduri
    participant N as Notificări
    actor SF as Secretariate
    P->>API: declar indisponibil 12–14 noiembrie
    API->>API: identifică ocurențele afectate, 3 la 3 facultăți
    loop pentru fiecare ocurență
        API->>MS: propuneri în aceeași săptămână
        MS-->>API: A, B, C cu efecte
    end
    API->>C: câte un thread pe ocurență
    C->>N: email și notificare către secretariate și profesor
    SF->>C: aprobă B
    P->>C: aprobă B
    C->>API: aplicare atomică, ocurență nouă, angajamente mutate
    API->>N: studenții află că ora s-a mutat
```

*Figura 8.13 — Reprogramarea după o indisponibilitate punctuală a unui profesor.*

Reguli:

- propunerile se caută întâi în aceeași săptămână, apoi în săptămâna următoare (recuperare), dar **niciodată după sfârșitul perioadei de predare** a disciplinei (semestrul întreg sau modulul de 7 săptămâni);
- dacă nu există niciun loc, rămân profesorul înlocuitor (`substitute_teacher`, verificat la disponibilitate și la ocupare) sau ședința online;
- aplicarea creează o ocurență nouă, care o înlocuiește pe cea veche (marcată mutată), și mută angajamentele în aceeași tranzacție.

**Zilele libere.** O ocurență care cade într-o zi liberă nu se pierde în tăcere: devine ocurență de recuperat și primește automat propuneri, într-un *thread* `holiday`.

### 9.4 Rezervările din afara orarului

SG gestionează rezervările de săli care nu provin din orar: evenimente, examene, mentenanță (R-01). Facultățile pot cere o rezervare, pe care SG o confirmă sau o respinge.

- O rezervare pe un interval liber se confirmă direct sau rămâne provizorie (`held`), cu o dată de expirare; la expirare, angajamentele ei se anulează.
- O rezervare peste ocurențe publicate **nu se poate face „în forță”**: trece în așteptarea rezolvării și deschide un *thread* `booking`, în care facultatea a cărei serie se mută este `owner`, iar SG este `approver`. Micro-solverul propune mutarea ocurențelor afectate, de obicei doar a sălii, la aceeași oră. Cât durează discuția, părțile libere ale intervalului se țin provizoriu pe numele rezervării; devin definitive la rezolvare și se eliberează dacă rezervarea se retrage.
- O suprapunere între două rezervări ale SG nu deschide *thread*, pentru că SG este singurul proprietar al ambelor: cererea întoarce o eroare, iar SG decide direct.
- Rezervările de mentenanță pe termen lung (o sală în renovare) intră în ocuparea externă a tuturor generărilor ulterioare.

```mermaid
stateDiagram-v2
    [*] --> requested: cerere a unei facultăți
    [*] --> confirmed: rezervare SG pe interval liber
    [*] --> held: rezervare SG provizorie
    [*] --> pending_resolution: peste ocurențe publicate<br/>thread booking
    requested --> confirmed: SG confirmă, interval liber
    requested --> pending_resolution: SG confirmă, ocurențe publicate
    requested --> rejected: SG respinge
    pending_resolution --> confirmed: thread rezolvat
    pending_resolution --> rejected: thread anulat sau retragere
    held --> confirmed: confirmare
    held --> expired: termen depășit
    held --> cancelled: anulare
    confirmed --> cancelled: anulare
    rejected --> [*]
    expired --> [*]
    cancelled --> [*]
```

*Figura 8.14 — Ciclul de viață al unei rezervări de sală.*

### 9.5 Concurența în aceeași facultate

Mai mulți membri ai aceluiași secretariat pot edita același *draft*. Fiecare mutare este o comandă mică, cu eticheta de versiune a rândului (`If-Match`); dacă un coleg a mutat între timp aceeași activitate, cererea primește `412` și starea actuală, iar utilizatorul reface mutarea. Prezența (cine este în editor, ce card mută) circulă în timp real; un card „ținut” de un coleg apare marcat, nu blocat. O generare pornită pe un *draft* produce o versiune nouă și nu suprascrie *draftul* pe care se lucrează; secretariatul compară versiunile și o alege pe cea potrivită.

## 10. Notificările

Fiecare eveniment al fluxului are destinatari precizi. Tabelul 8.9 rezumă matricea de notificări; livrarea (șabloanele bilingve, *outboxul*, reîncercările) este descrisă în [API și timp real](10-api-si-timp-real.md).

*Tabelul 8.9 — Notificările fluxului de corelare.*

| Eveniment | Cine primește | Email |
|-----------|---------------|-------|
| *Thread* deschis | participanții obligatorii; decanatul facultăților ale căror grupe sau profesori sunt implicați | imediat |
| Propunere nouă, cerere de vot | participanții obligatorii; urmăritorii | imediat |
| Vot, mesaj de discuție | participanții; urmăritorii | rezumat periodic, implicit |
| *Thread* escaladat | SG și participanții; decanatul facultăților implicate; urmăritorii | imediat, obligatoriu pentru SG |
| *Thread* rezolvat | participanții; decanatul facultăților implicate; urmăritorii | imediat |
| Cerere de cuplaj, confirmarea ancorării | secretariatul primitor | imediat |
| Cerere de forță majoră | SG; la dubla aprobare, și decanatul fiecărei facultăți ale cărei grupe sunt afectate; decanatul facultății care cere, informativ | imediat |
| Forță majoră decisă | solicitantul, participanții *threadului*, aprobatorii, decanatele implicate | imediat, cu motivul sistemului când decizia nu aparține unui aprobator |
| Orar publicat sau republicat | profesorii și studenții afectați; decanatul facultății | imediat, cu diferențele („ce s-a schimbat pentru tine”) |
| Absență declarată de un profesor | secretariatele facultăților afectate, prin *threaduri*; decanatele facultăților ale căror ore sunt atinse | imediat |
| Modificare punctuală aplicată (oră mutată, profesor înlocuitor, oră online, oră anulată) | profesorul și studenții afectați | imediat, cu banner în aplicație |

Reguli de livrare:

- toate notificările apar și în aplicație; cele marcate „imediat” pleacă și pe email;
- preferințele fiecărui utilizator pot trece orice email imediat pe rezumatul periodic, cu excepția celor marcate obligatorii de instituție; propunerile noi și cererile de vot ajung întotdeauna imediat la participanții obligatorii;
- emailurile se trimit în limba destinatarului, iar linkurile duc spre aceleași adrese canonice ale aplicației;
- fluxurile personale de calendar (ICS) reflectă ocurențele reale, inclusiv mutările punctuale, și se actualizează după fiecare publicare sau aplicare;
- studenții nu au o vedere a *threadurilor*: află rezultatul din notificările de modificare a orarului.

## 11. Rezumat: garanțiile fluxului

*Tabelul 8.10 — Garanțiile fluxului de corelare și cerințele pe care le acoperă.*

| Garanție | Mecanism | Cerințe |
|----------|----------|---------|
| Facultățile lucrează simultan, fără să se aștepte | ocupare externă în *snapshot*; faze de planificare; serializare doar la scrierea în registru | R-19, R-08 |
| Nicio sală, niciun profesor și nicio grupă dublu ocupate fără aprobare | constrângerea de excludere pe registrul `commitment`; forță majoră doar pe angajamente de grupă | N-04, R-07 |
| Nicio publicare nu ratează o publicare concurentă | lacăt pe semestru pentru toate scrierile în registru, `READ COMMITTED`, reverificare sub lacăt | R-17, R-19 |
| Cuplajele nu intră în orarul primitorului fără acordul lui | acord și ancorare separate; locul ținut `held` până la decizie; blocant la publicare | R-06 |
| Conflictele se rezolvă prin acord, nu prin arbitraj | *threaduri* cu propuneri validate, vot prin aprobare, aplicare atomică, escaladare la termen | R-13, R-16, R-17, R-21 |
| Reprogramările nu cer o generare nouă | micro-solverul, cu mască de un singur bit și garda perioadei de predare | R-14, R-15 |
| Orarul evoluează fără să rescrie trecutul | republicare cu săptămână de efect; rebase și reconciliere | R-20 |
| Fiecare decizie este trasabilă | jurnal de audit pentru plasări, publicări și forțe majore | N-05 |

Felul în care aceste mecanisme apar pe ecran (raportul înainte de publicare, discuția de conflict, coada de forță majoră) este descris în [Interfața](09-interfata.md), iar pașii fiecărui rol în [Ghidul de utilizare](14-ghid-de-utilizare.md).
