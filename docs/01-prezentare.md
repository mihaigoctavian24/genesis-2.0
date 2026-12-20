# 01 · Prezentare

Capitolul prezintă GENESIS 2.0 pentru un cititor care nu îl cunoaște: problema pe care o rezolvă, scopul și obiectivele produsului, ce face aplicația pe scurt, cine o folosește, ce intră și ce nu intră în versiunea 2.0 și care sunt deciziile de proiectare care o definesc. Se încheie cu un glosar al termenilor cheie, folosiți în toate capitolele următoare, și cu un ghid de lectură al documentației. Capitolul nu intră în detalii tehnice: fiecare secțiune trimite la capitolul care tratează subiectul pe larg.

> **Stadiu:** aplicația este proiectată complet (cerințe, arhitectură, model de date, algoritm, interfață, securitate, operare); implementarea urmează în 2027. Capitolul descrie sistemul așa cum este proiectat.

## 1. Problema

### 1.1 Orarul într-o universitate cu mai multe facultăți

Orarul semestrial este instrumentul prin care o universitate își organizează activitatea didactică: fixează utilizarea sălilor, sarcina săptămânală a profesorilor și programul fiecărei grupe de studenți. Problema construirii lui este cunoscută în literatură ca problema orarului universitar (*university course timetabling problem*) și este studiată de peste patru decenii [de Werra, 1985; Schaerf, 1999; Lewis, 2008]. Capitolul [03 · Stadiul cunoașterii](03-stadiul-cunoasterii.md) prezintă formulările ei clasice și metodele de rezolvare.

Într-o universitate cu mai multe facultăți, orarul nu este opera unui singur planificator. Planificarea are două niveluri:

- **secretariatul general** (SG) ține registrul tuturor sălilor universității — cu numărul, etajul, capacitatea și dotarea fiecăreia — și al activităților care se țin acolo: orarul de cursuri și seminarii, dar și evenimente, examene și lucrări de mentenanță; tot el stabilește calendarul academic;
- **secretariatele facultăților** (SF) introduc datele programelor de studii și restricțiile pentru profesori și discipline, generează orarul propriilor programe și îl ajustează manual.

Profesorii își declară disponibilitatea și sunt afectați direct de orice mutare, iar studenții, organizați ierarhic în ani, serii, grupe și semigrupe, sunt beneficiarii finali ai orarului.

### 1.2 Resursele comune

Cele două niveluri sunt legate prin resurse pe care nicio facultate nu le deține singură:

- **sălile** aparțin universității, nu facultăților; o sală poate fi folosită de mai multe facultăți în același semestru;
- **profesorii comuni**: o parte dintre profesori predau la mai multe facultăți. În profilul unui asemenea profesor nu există nicio restricție — el este disponibil, în principiu, oricând —, dar intervalele în care predă la prima facultate devin indisponibile pentru a doua și a treia. Restricția apare *dinamic*, din ce au planificat celelalte facultăți;
- **cuplajele**: unele discipline sunt inițiate de o facultate și urmate și de grupe ale altor facultăți sau ale altor programe. Un curs cuplat constrânge simultan mai multe orare: plasarea lui trebuie să găsească un interval liber pentru toate grupele din audiență. Când un asemenea interval nu există, suprapunerea cu o activitate proprie a uneia dintre grupe devine inevitabilă, iar practica o acceptă ca **forță majoră** — o excepție aprobată formal, acordată doar când nu există altă variantă.

Facultățile lucrează simultan, cu aceste interdependențe, iar orarele publicate se ajustează pe parcursul semestrului.

### 1.3 Recurența pe săptămâni

Semestrul are 14 săptămâni didactice, numerotate fără vacanțe. Majoritatea activităților se țin săptămânal, dar orarul nu mai este o singură „săptămână-tip” repetată de 14 ori:

- unele activități se țin **o dată la două săptămâni**, în săptămânile impare sau în cele pare;
- programele organizate **pe module de 7 săptămâni** (la universitatea pilot, Universitatea Româno-Americană din București, masteratele și o parte din programele în limba engleză) comprimă predarea unei discipline într-un modul, cu frecvențele săptămânale dublate;
- peste tiparul regulat se suprapun **evenimentele punctuale** — o conferință a unui profesor, o zi liberă, o sală închisă pentru renovare —, care cer reprogramarea unor ședințe individuale.

Tabelul 1.1 arată cum se transformă același plan de învățământ când trece pe module.

*Tabelul 1.1 — Același plan, în regim de 14 săptămâni și în regim modular.*

| Plan de învățământ | Regim de 14 săptămâni | Regim modular (7 săptămâni) |
|--------------------|-----------------------|------------------------------|
| 1 curs + 3 seminarii pe săptămână | 1 curs săptămânal; 3 formații de seminar, fiecare săptămânal | 2 cursuri pe săptămână; fiecare formație de seminar de 2 ori pe săptămână |
| curs la două săptămâni + seminar săptămânal | curs în săptămânile impare (sau pare); seminar săptămânal | 1 curs pe săptămână + 2 seminarii pe săptămână |

Consecința este că două activități pot „părea” suprapuse fără să fie: un seminar în săptămânile impare și unul în cele pare, în aceeași sală și la aceeași oră, nu se întâlnesc niciodată. Invers, un program modular și unul standard care împart săli și profesori intră în conflict doar în săptămânile lor comune. Verificarea suprapunerilor trebuie deci făcută săptămână cu săptămână, nu doar pe zi și oră.

### 1.4 Procesul actual și cauzele lui de fond

Fără un instrument comun, orarul se construiește pe tabele întreținute separat de fiecare secretariat și se coordonează prin email și telefon. Efectele sunt previzibile: rezervări duble de săli descoperite în prima săptămână de cursuri, cuplaje renegociate la fiecare semestru, profesori comuni care își descoperă singuri suprapunerile, excepții acordate informal și neauditate, muncă dublată pentru programele modulare, studenți care află de mutări din grupurile de mesagerie.

Analiza acestor situații conduce la patru cauze de fond, pe care soluția le tratează separat:

1. **Lipsa unei surse unice de adevăr pentru ocupare.** Fiecare secretariat are propria copie a ocupării sălilor și a profesorilor; nimic nu împiedică două facultăți să scrie aceeași sală în același interval.
2. **Recurența nu este un concept de prim rang.** Paritatea și modulele sunt notate informal („I”, „P”, „M1”), deci nu pot fi verificate automat.
3. **Dependențele dintre facultăți sunt implicite.** Restricția unui profesor comun apare din planificările celorlalte facultăți; fără o vedere comună, ea se descoperă abia după publicare.
4. **Rezolvarea conflictelor nu are un proces.** Nu există un loc în care să se vadă cine e implicat, ce variante există, cine a fost de acord și cine a aprobat o excepție.

Primele două cauze nu sunt algoritmice. De aceea, un generator de orar, oricât de bun, nu este suficient: produsul trebuie să cuprindă și coordonarea dintre facultăți, excepțiile formale și comunicarea modificărilor. Distanța dintre problemele studiate pe instanțele de referință și cerințele practicii — model de date complet, flux pe etape, acceptare umană — este semnalată explicit în literatură [McCollum, 2007; Chen et al., 2021].

### 1.5 Enunțul problemei

*Tabelul 1.2 — Enunțul problemei.*

| Element | Conținut |
|---------|----------|
| **Problema** | Orarele facultăților se construiesc izolat, pe instrumente care nu cunosc ocuparea resurselor comune și nu pot exprima recurența neuniformă (paritate, module, reprogramări punctuale). |
| **Afectează** | Secretariatul general, secretariatele facultăților, profesorii care predau la mai multe facultăți, studenții, conducerea facultăților. |
| **Impactul** | Suprapuneri de săli și de profesori descoperite târziu; săptămâni de muncă manuală la fiecare semestru; negocieri repetate pentru aceleași cuplaje; excepții neauditate; comunicare lentă a modificărilor. |
| **O soluție reușită** | generează automat, pentru fiecare facultate, un orar fezabil care ține cont de ce au planificat celelalte; face imposibilă dubla rezervare a unei resurse; transformă conflictele rămase în discuții structurate, cu propuneri validate și rezultat formal; comunică imediat fiecărei persoane ce s-a schimbat pentru ea. |

## 2. Scopul și obiectivele

### 2.1 Scopul

GENESIS 2.0 este o **platformă web colaborativă pentru generarea și gestionarea orarelor unei universități cu mai multe facultăți**. Fiecare secretariat de facultate își generează orarul cu un algoritm genetic memetic, iar resursele comune — săli, profesori care predau la mai multe facultăți, discipline cuplate — sunt corelate automat între facultăți. Conflictele care rămân se rezolvă în *threaduri* de conflict (discuții dedicate fiecărui conflict), cu propuneri validate automat și, la nevoie, cu forță majoră aprobată de secretariatul general.

Poziționarea produsului se poate rezuma astfel: **pentru** secretariatele unei universități cu mai multe facultăți, care trebuie să construiască și să întrețină orare corelate, cu săli și profesori partajați, cu discipline cuplate și cu recurență pe săptămâni pare, impare și pe module, **GENESIS 2.0** produce automat, pentru fiecare facultate, un orar fezabil față de tot ce au planificat celelalte, garantează la nivelul bazei de date că nicio resursă nu e rezervată de două ori și transformă conflictele rămase în discuții cu propuneri validate și cu rezultat formal. **Spre deosebire de** tabelele întreținute separat și de instrumentele concepute pentru o singură facultate și o săptămână-tip, GENESIS 2.0 tratează universitatea ca un întreg partajat, recurența ca un concept de prim rang și colaborarea dintre facultăți ca un proces cu termene, vot și aprobare.

Principiul care împacă interesele divergente ale părților este: **resursele sunt ale universității, deciziile sunt ale facultăților**. Fiecare facultate decide pentru orarul ei, dar nimeni nu poate ocupa ce a ocupat deja altcineva.

### 2.2 Obiectivele

Obiectivele produsului (`BO-xx`) sunt rezultatele pe care universitatea le așteaptă de la el. Fiecare are o metrică și o țintă verificabilă; valorile de pornire și cele atinse se măsoară în pilot (capitolul [13 · Testare și evaluare](13-testare-si-evaluare.md)).

*Tabelul 2.1 — Obiectivele produsului și metricile lor.*

| ID | Obiectiv | Metrică | Țintă | Cerințe legate |
|----|----------|---------|-------|----------------|
| BO-01 | Eliminarea rezervărilor duble de săli, profesori și grupe | suprapuneri efective neaprobate pe semestru | 0 | N-04 |
| BO-02 | Reducerea timpului de construire a orarului unei facultăți | timpul de la „date complete” la o versiune de lucru fezabilă | ≤ 1 zi lucrătoare; o generare ≤ 5 min (p95) | N-01 |
| BO-03 | Generarea unor orare fezabile | fracția generărilor cu 0 violări ale constrângerilor obligatorii, pe date reale | ≥ 95 % | N-01 |
| BO-04 | Rezolvarea structurată a conflictelor dintre facultăți | mediana duratei unei discuții de conflict; fracția rezolvate fără escaladare | ≤ 3 zile lucrătoare; ≥ 85 % | R-13 |
| BO-05 | Comunicarea promptă a modificărilor | timpul de la aplicarea unei modificări la notificarea persoanelor afectate | ≤ 5 min pentru 99 % din notificări | R-16, R-21 |
| BO-06 | Excepții formale și auditabile | forțele majore cu motivare, aprobator și obiect precis | 100 % | R-07, N-05 |
| BO-07 | Adopția de către secretariate | facultățile pilot care publică exclusiv prin platformă; scorul SUS mediu [Brooke, 1996] | 100 %; SUS ≥ 72 (secretariate), ≥ 68 (profesori) | — |
| BO-08 | Stabilitatea orarului în timpul semestrului | activitățile mutate la o replanificare, raportat la cele atinse de schimbare | raportat la fiecare republicare; nicio ședință deja ținută rescrisă | R-20 |
| BO-09 | Replicabilitatea la alte universități | efortul de instalare a unei universități noi | ≤ 1 zi de lucru, fără modificări de cod | R-22 |

Pe lângă obiectivele de produs, proiectul are o componentă de evaluare științifică: motorul de generare se măsoară pe instanțe reale și pe instanțe standard internaționale, cu un protocol reproductibil (capitolul [13](13-testare-si-evaluare.md)).

## 3. Ce face aplicația pe scurt

### 3.1 Capabilitățile

*Tabelul 3.1 — Capabilitățile principale ale GENESIS 2.0.*

| ID | Capabilitate | Pe scurt | Capitole |
|----|--------------|----------|----------|
| CAP-01 | Registrul resurselor universitare | clădiri, săli cu dotări filtrabile, politici de rezervare, rezervări din afara orarului | [05](05-modelul-de-date.md), [08](08-corelare-conflicte-publicare.md) |
| CAP-02 | Calendarul academic | semestre, săptămâni didactice cu paritate, module, zile libere, faze de planificare | [05](05-modelul-de-date.md), [06](06-algoritmul.md) |
| CAP-03 | Structura academică | programe, ierarhia grupelor, discipline, oferte, componente, formații, cuplaje; derivarea automată a recurenței | [05](05-modelul-de-date.md) |
| CAP-04 | Restricții și disponibilități | o singură disponibilitate per profesor, restricțiile secretariatelor, combinarea lor pentru profesorii comuni | [06](06-algoritmul.md) |
| CAP-05 | Verificarea datelor (*preflight*) | diagnosticul de fezabilitate dinaintea generării, cu explicații și trimiteri la corectură | [06](06-algoritmul.md) |
| CAP-06 | Generarea automată | algoritm memetic cu evaluare incrementală, cu ocuparea celorlalte facultăți, cu progres vizibil în timp real | [06](06-algoritmul.md), [07](07-parametri-si-reglaje.md) |
| CAP-07 | Editarea asistată | *drag & drop* (tragere și plasare) cu hartă de fezabilitate, evaluare fără salvare (*what-if*), plasări blocate, editare concurentă | [09](09-interfata.md) |
| CAP-08 | Publicarea corelată | verificare între facultăți, publicare serializată și atomică, republicare cu efect de la o săptămână dată | [08](08-corelare-conflicte-publicare.md) |
| CAP-09 | Rezolvarea colaborativă a conflictelor | threaduri cu propuneri A/B/C validate, vot prin aprobare, termene, escaladare, aplicare atomică | [08](08-corelare-conflicte-publicare.md) |
| CAP-10 | Excepții formale | cererea, aprobarea și revocarea forței majore, cu obiect precis și audit | [08](08-corelare-conflicte-publicare.md) |
| CAP-11 | Exploatarea în timpul semestrului | absențe punctuale, reprogramări cu micro-solverul, recuperări pentru zilele libere | [06](06-algoritmul.md), [08](08-corelare-conflicte-publicare.md) |
| CAP-12 | Comunicare și integrare | notificări în aplicație și pe email, vot din email, calendare personale (ICS), import Excel/CSV, export PDF/Excel și ITC-2019 | [10](10-api-si-timp-real.md) |
| CAP-13 | Guvernanța platformei | identitate, roluri cu domeniu, jurnal de audit, arhivare, administrare | [11](11-securitate.md), [12](12-instalare-si-operare.md) |

### 3.2 Ciclul unui semestru

Capabilitățile se succed pe etapele ciclului de planificare a unui semestru. Secretariatul general fixează datele a șase **faze de planificare**; fazele nu sunt bariere stricte pentru fiecare acțiune, dar stabilesc ce vede o generare și ordinea în care facultățile își corelează orarele (capitolul [08](08-corelare-conflicte-publicare.md)).

```mermaid
flowchart LR
    F0["Faza 0 · SG<br/>calendar, săli,<br/>rezervări fixe"]
    F1["Faza 1 · facultățile<br/>date, profesori,<br/>restricții, disponibilități"]
    F2["Faza 2 · cuplaje<br/>acceptare și ancorare"]
    F3["Faza 3 · generare<br/>în paralel, ajustări"]
    F4["Faza 4 · publicare<br/>verificare între facultăți,<br/>discuții de conflict"]
    F5["Faza 5 · exploatare<br/>absențe, reprogramări,<br/>republicări"]
    F0 --> F1 --> F2 --> F3 --> F4 --> F5
    F5 -. "semestrul următor" .-> F0
```

*Figura 3.1 — Fazele de planificare ale unui semestru și activitatea principală din fiecare.*

Ordinea fazelor are un rost precis. Cuplajele se **ancorează** (se fixează de comun acord) înaintea generării, astfel încât fiecare facultate primitoare își construiește orarul în jurul lor, nu peste ele. În faza de generare, facultățile lucrează în paralel, fiecare pe o imagine a ocupării celorlalte. La publicare, orarele se verifică unul față de altul, iar conflictele rămase devin discuții.

### 3.3 Un exemplu de capăt la capăt

Exemplul de mai jos, construit cu personajele din §4.2, arată cum se leagă capabilitățile.

1. **Pregătirea.** Elena (secretariatul general) creează semestrul, cu cele 14 săptămâni didactice, modulele și zilele libere, și importă registrul sălilor. Andrei (secretariatul unei facultăți de informatică) importă planurile de învățământ, grupele și profesorii, iar aplicația derivă singură recurența fiecărei componente: „Curs, 7 ședințe pe 14 săptămâni → la două săptămâni”.
2. **Cuplajul.** Cursul de Statistică din anul II, inițiat de facultatea lui Andrei, e urmat și de trei grupe ale unei facultăți de management. Andrei propune cuplajul, plasează cursul comun și trimite plasarea; Mihaela, de la facultatea primitoare, o acceptă. Cursul devine fix pentru ambele facultăți.
3. **Generarea.** Andrei apasă „Generează orarul”. Algoritmul vede ca ocupate sălile și orele deja angajate de celelalte facultăți, inclusiv intervalele în care profesorul comun Radu predă în altă parte. În câteva minute rezultă o versiune nouă, fără conflicte.
4. **Ajustarea.** Andrei mută un seminar prin drag & drop. Când ridică activitatea, grila se colorează: verde unde mutarea e posibilă, galben unde e posibilă cu un cost, roșu unde ar produce un conflict, cu explicația („Prof. Marin predă la altă facultate · joi 13:30 · săpt. 1–14”).
5. **Publicarea.** Raportul dinaintea publicării arată un conflict de sală cu o facultate care a publicat între timp. Aplicația caută întâi mutări în orarul lui Andrei; dacă nu există, deschide o discuție de conflict cu propunerile A, B, C. Părțile aprobă propunerea B, care se aplică automat, iar orarul se publică.
6. **Exploatarea.** În săptămâna 7, Radu declară o conferință. Aplicația găsește cele trei ședințe afectate, la trei facultăți, și deschide câte o discuție, cu propuneri în aceeași săptămână. După vot, ședințele se mută doar în săptămâna 7; Ioana, studentă la un master modular, primește notificarea pe telefon, iar calendarul ei personal se actualizează singur.

## 4. Actorii și personajele

### 4.1 Rolurile

*Tabelul 4.1 — Rolurile aplicației.*

| Rol | Identificator | Domeniu | Ce face |
|-----|---------------|---------|---------|
| Secretariatul general (SG) | `general_secretariat` | universitatea | administrează calendarul, sălile și rezervările; decide cererile de forță majoră și discuțiile escaladate; urmărește stadiul tuturor facultăților |
| Secretariatul facultății (SF) | `faculty_secretariat` | o facultate | încarcă datele, definește cuplajele și restricțiile, generează, ajustează și publică orarul; participă la discuții |
| Decanatul | `dean_office` | o facultate | urmărește orarul și discuțiile facultății, vede jurnalul ei de audit; aprobă forța majoră, dacă instituția o cere |
| Profesorul | `teacher` | propriul profil, la toate facultățile de afiliere | își declară disponibilitatea și absențele, își vede orarul unificat, votează propuneri, cere modificări |
| Studentul | `student` | o grupă | își consultă orarul, pe telefon și în calendarul personal, și află de modificări |
| Administratorul IT | `admin` | instalarea | instalează și configurează platforma, gestionează utilizatorii și rolurile, monitorizează sistemul |

Un utilizator poate avea mai multe roluri (de exemplu, un profesor care lucrează și în secretariatul facultății). Rolurile, domeniile lor și regulile de autorizare sunt descrise în capitolul [11 · Securitate](11-securitate.md).

### 4.2 Personajele

Exemplele din documentație folosesc câteva personaje fictive, construite din situațiile reale descrise de secretariate. Ele dau un chip fiecărui rol și apar în cazurile de utilizare ([02](02-cerinte.md)), în descrierea interfeței ([09](09-interfata.md)) și în ghidul de utilizare ([14](14-ghid-de-utilizare.md)).

*Tabelul 4.2 — Personajele.*

| Personaj | Rol | Ce vrea | Ce îl doare azi |
|----------|-----|---------|-----------------|
| **Elena** | secretariatul general | o singură sursă de adevăr pentru ocuparea sălilor; să nu mai arbitreze manual fiecare suprapunere; să știe oricând cât de aproape e universitatea de orarul final | rezervări duble descoperite în prima săptămână de cursuri; evenimente planificate peste ore; orare primite în formate diferite |
| **Andrei** | secretariatul unei facultăți, inițiator de cuplaje | un orar fără conflicte în câteva ore, nu în câteva săptămâni; ajustare ușoară; fără negocieri prin email pentru fiecare profesor comun | cuplaje negociate la telefon; suprapunerile profesorilor comuni aflate după publicare; munca dublată de modulele de 7 săptămâni |
| **Mihaela** | secretariatul unei facultăți, primitoare de cuplaje | să știe din timp ce cuplaje are, să le poată accepta sau negocia, și ca orarul ei să fie construit în jurul lor | află ora cursului cuplat după ce și-a făcut orarul; refacerea durează zile |
| **Radu** | profesor la trei facultăți și la un master modular | un singur orar cu tot ce are; să nu mai fie programat în două locuri deodată; să-și poată muta o oră fără zece emailuri | trei orare separate, în formate diferite; suprapuneri descoperite de el; reprogramări prin telefon |
| **Ioana** | studentă la un master modular în limba engleză | să știe pe telefon unde și când are ore săptămâna aceasta; să afle imediat de o mutare | nu e clar ce se ține în săptămâna pară și ce în cea impară; află de mutări din grupul de mesagerie |
| **Bogdan** | administrator IT | o instalare simplu de întreținut, cu autentificare pe emailul instituțional, backup verificat și fără surprize de securitate | — |
| **Decanatul** | conducerea facultății | vizibilitate asupra orarului, a discuțiilor și a excepțiilor facultății | excepții acordate fără urmă scrisă |

### 4.3 Contextul sistemului

Figura 4.1 arată părțile interesate și serviciile externe de care depinde platforma. Granița figurii este universitatea: o instalare deservește o singură universitate, cu toate facultățile ei.

```mermaid
flowchart LR
    subgraph U["Universitatea (o instalare)"]
        SG["Secretariatul general"]
        SF["Secretariatele facultăților"]
        DE["Decanatele"]
        PR["Profesorii"]
        ST["Studenții"]
        IT["Administratorul IT"]
    end
    G["GENESIS 2.0"]
    IDP["Furnizorul de identitate<br/>(autentificare cu emailul instituțional)"]
    MAIL["Serviciul de email"]
    CAL["Calendarele personale (ICS)"]
    SRC["Surse de date existente<br/>(Excel / CSV)"]
    COM["Formate științifice<br/>(ITC-2019, CB-CTT)"]

    SG -->|"săli, calendar, rezervări, aprobări"| G
    SF -->|"date, generare, publicare"| G
    DE -->|"urmărire, aprobări configurabile"| G
    PR -->|"disponibilitate, voturi, orarul meu"| G
    ST -->|"consultarea orarului"| G
    IT -->|"instalare, roluri, monitorizare"| G
    G -->|"autentificare"| IDP
    G -->|"notificări"| MAIL
    G -->|"fluxuri de abonare"| CAL
    SRC -->|"import"| G
    G <-->|"export și import de instanțe"| COM
```

*Figura 4.1 — Contextul GENESIS 2.0: utilizatorii și serviciile externe.*

## 5. Domeniul versiunii 2.0

### 5.1 Ce intră

Versiunea 2.0 cuprinde toate capabilitățile din §3.1, în măsura descrisă de cerințele din capitolul [02](02-cerinte.md). Concret:

- o universitate are o singură instalare, cu toate facultățile ca partiții logice ale aceleiași baze de date;
- secretariatul general configurează semestrul (săptămâni, module, zile libere, faze) și registrul sălilor;
- fiecare secretariat de facultate își încarcă datele, își definește cuplajele, restricțiile și disponibilitățile, generează, ajustează și publică orarul;
- conflictele cu alte facultăți, cu secretariatul general sau cu profesorii comuni se rezolvă în discuții, cu email și vot din email;
- profesorii și studenții își văd orarul în aplicație, pe telefon și în calendarul personal, în română sau în engleză;
- orarul se poate modifica după publicare, cu efect de la o săptămână dată, fără a rescrie ce s-a ținut deja;
- o problemă de orar se poate exporta într-un format compatibil cu competiția internațională ITC-2019 [Müller et al., 2018] și importa din el, iar instanțele clasice CB-CTT se pot importa pentru experimente.

### 5.2 Ce nu intră

*Tabelul 5.1 — Elementele din afara versiunii 2.0.*

| Element | Motiv | Cum rămâne posibil |
|---------|-------|--------------------|
| Planificarea sesiunii de examene | alt tip de problemă (o singură ocurență, supraveghetori, săli mari) | examenele se pot înregistra ca rezervări de tip `exam` în registrul de ocupare |
| Statul de funcții și normarea cadrelor didactice | proces administrativ distinct | alocarea profesorilor pe formații se importă |
| Înscrierea studenților la discipline opționale | proces al școlarității | dimensiunile grupelor se importă |
| Aplicații mobile native | aplicația web e responsivă și se instalează ca PWA, cu orarul citit offline și notificări push; fluxurile ICS acoperă calendarul personal | API-ul permite un client nativ |
| Mai multe universități într-o instalare (*multi-tenancy*) | decizie de arhitectură: o instalare per universitate | se poate reconsidera dacă numărul de universități crește |
| Integrarea directă cu un sistem de școlaritate | sursele de date presupuse sunt fișiere Excel/CSV | contractul de import e documentat și poate primi un adaptor |
| Animația completă a evoluției algoritmului pe cardurile orarului | valoare mică față de cost | progresul se afișează ca grafic și hartă de căldură |
| Un al doilea motor de generare expus în produs | produsul expune un singur motor | o variantă de referință rămâne disponibilă pentru experimente |

### 5.3 Limitările asumate

Limitările de mai jos sunt consecințe ale deciziilor care țin produsul livrabil, nu defecte:

1. **Generarea este pe facultate, nu globală.** Orarul universității nu este optim global; ordinea fazelor și discuțiile de conflict compensează această limitare.
2. **O activitate recurentă are aceeași zi, oră și sală în toate săptămânile ei.** Variațiile se exprimă prin mai multe activități, prin măști de săptămâni explicite sau prin reprogramări punctuale.
3. **Cel mult 63 de săptămâni didactice pe semestru**, consecință a reprezentării pe 64 de biți; suficient pentru orice semestru real.
4. **Versiunile de lucru ale altor facultăți contează doar ca preferință.** Două facultăți care generează simultan pot alege aceeași resursă; conflictul se prinde la publicare.
5. **Un singur nod de aplicație**, cu backup zilnic și restaurare testată, nu înaltă disponibilitate.
6. **Calitatea orarului depinde de calitatea datelor.** Verificarea datelor semnalează incoerențele detectabile, dar nu poate ghici regulile nescrise ale unei facultăți până nu sunt introduse ca restricții.
7. **Forța majoră acoperă doar suprapunerile de grupă și depășirea capacității.** Un profesor nu poate fi, nici cu aprobare, în două locuri deodată, iar o sală fizică nu poate găzdui două activități simultan.

## 6. Principalele decizii

Deciziile de mai jos definesc produsul. Fiecare este justificată pe larg în capitolul indicat.

1. **O instalare per universitate** (*single-tenant*). Facultățile sunt partiții logice ale aceleiași baze de date; resursele comune (săli, profesori) sunt ale universității. Vezi [04 · Arhitectura](04-arhitectura.md).
2. **Masca de săptămâni.** Orice activitate recurentă ocupă aceeași zi și oră într-o mulțime de săptămâni didactice, reprezentată ca un șir de 64 de biți. Activitățile la două săptămâni, modulele de 7 săptămâni și reprogramările punctuale devin același caz, iar suprapunerea a două activități se verifică printr-o singură operație pe biți. Recurența se exprimă **doar** prin măști. Vezi [06 · Algoritmul](06-algoritmul.md) și [05 · Modelul de date](05-modelul-de-date.md).
3. **Ocuparea externă.** Fiecare facultate generează pe o imagine imutabilă a problemei (*snapshot*), în care ce au planificat deja celelalte facultăți — săli, profesori, grupe din cuplaje — apare ca indisponibil. Așa apare restricția dinamică a profesorului comun, fără să fie declarată în profilul lui. Vezi [06](06-algoritmul.md) și [08](08-corelare-conflicte-publicare.md).
4. **Registrul de angajamente cu garanție în baza de date.** Ocuparea efectivă a fiecărei resurse trece printr-un singur registru, protejat de o constrângere de excludere (*exclusion constraint*) a bazei de date: dubla rezervare a unei săli, a unui profesor sau a unei grupe este imposibilă fără o forță majoră aprobată, chiar și sub concurență. Vezi [05](05-modelul-de-date.md).
5. **Planificare pe faze și publicare serializată.** Cuplajele se ancorează înaintea generării; orarele facultăților se publică pe rând, fiecare verificat față de ocuparea deja publicată, într-o tranzacție atomică. Vezi [08 · Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).
6. **Același evaluator peste tot.** Generarea, micro-solverul, harta de fezabilitate de la drag & drop și verificarea de la publicare folosesc același cod de evaluare, astfel încât o regulă nu poate fi interpretată diferit pe ecrane diferite. Vezi [04](04-arhitectura.md) și [06](06-algoritmul.md).
7. **Algoritm memetic cu evaluare incrementală.** Algoritmul genetic rămâne scheletul (populație, insule, vizualizarea evoluției), dar fiecare descendent trece printr-o căutare locală, scorul este lexicografic (întâi constrângerile obligatorii, apoi preferințele), iar costul unei mutări se calculează incremental. Este forma de algoritm genetic cu rezultate de referință pe orarele universitare [Burke et al., 1996; Ceschia et al., 2023]. Vezi [03](03-stadiul-cunoasterii.md), [06](06-algoritmul.md) și [07](07-parametri-si-reglaje.md).
8. **Conflictele ca proces.** Fiecare conflict între părți devine o discuție cu participanți obligatorii, propuneri validate înainte de vot, vot prin aprobare, termen, escaladare la secretariatul general și aplicare atomică. Vezi [08](08-corelare-conflicte-publicare.md).
9. **Stack-ul tehnologic.** .NET 11 (ASP.NET Core, EF Core cu Npgsql), PostgreSQL, Hangfire pe PostgreSQL, SignalR, Redis 8; Next.js 16.5, React 19.3, TypeScript, Tailwind 4 cu shadcn/ui, TanStack Query; Supabase Auth; Resend. Vezi [04](04-arhitectura.md) și [12 · Instalare și operare](12-instalare-si-operare.md).
10. **Denumiri în engleză, interfață bilingvă.** Codul, baza de date, API-ul și evenimentele folosesc denumiri în engleză; interfața, emailurile și exporturile sunt în română și în engleză. Vezi [09 · Interfața](09-interfata.md).

## 7. Glosarul termenilor cheie

Tabelul 7.1 definește termenii de domeniu folosiți în toată documentația, cu corespondentul lor în cod. Interfața folosește uneori o etichetă mai simplă, indicată în ultima coloană.

*Tabelul 7.1 — Termenii cheie.*

| Termen | În cod | Înțeles | Eticheta din interfață |
|--------|--------|---------|------------------------|
| Secretariat general (SG) | `general_secretariat` | Administrează resursele universității (săli, calendar, rezervări) și decide cererile de forță majoră. | — |
| Secretariat de facultate (SF) | `faculty_secretariat` | Construiește și publică orarul unei facultăți. | — |
| Program de studii | `program` | Specializare la un ciclu (licență, master), într-o limbă, cu un regim de calendar (standard sau modular). | — |
| Disciplină | `course` | O materie din planul de învățământ. | — |
| Ofertă | `course_offering` | Predarea unei discipline într-un semestru concret, de către o facultate inițiatoare, pe o perioadă de predare. | — |
| Componentă | `offering_component` | Cursul, seminarul, laboratorul sau proiectul unei oferte, cu numărul și durata ședințelor. | — |
| Formație de studiu | `component_section` | Grupul de studenți care participă împreună la o componentă (seria la curs, grupa la seminar), cu profesorul ei. | formație |
| An / serie / grupă / semigrupă | `student_group` | Nivelurile ierarhiei de studenți; suprapunerile se verifică pe nivelul cel mai de jos (grupa-frunză). | — |
| Serie de întâlniri | `meeting_series` | Unitatea plasată de motor: aceeași zi, oră și sală într-o mulțime de săptămâni. | activitate |
| Plasare | `placement` | Ziua, ora, sala și masca de săptămâni alese pentru o serie într-o versiune de orar. | — |
| Ocurență | `session_occurrence` | O întâlnire concretă, la o dată anume, materializată la publicare. | ocurență |
| Săptămână didactică | `teaching_week` | Săptămână de cursuri numerotată în semestru (1–14); vacanțele nu se numără. | săptămână |
| Paritate | `parity` | Săptămână impară sau pară, după numărul săptămânii didactice; săptămâna 8 este pară. | impară / pară |
| Perioadă de predare, modul | `delivery_period` | Intervalul de săptămâni al unei oferte: `FULL` (1–14), `M1` (1–7), `M2` (8–14). | modul |
| Mască de săptămâni | `week_mask` | Mulțimea săptămânilor în care are loc o serie, reprezentată pe biți. | banda de săptămâni |
| Grilă orară | `time_grid` | Orele de început permise și fereastra zilnică a unui program. | — |
| Cuplaj | `offering_audience` | Disciplină inițiată de o facultate și urmată și de grupe din alte facultăți sau programe. | cuplaj |
| Ancorare | `anchor_status` | Fixarea, de comun acord, a plasării unei activități cuplate înainte de publicare. | ancorat |
| Restricție | `scheduling_rule` | Regulă introdusă de secretariat pentru un profesor, o disciplină, o grupă sau un program; obligatorie (*hard*) sau preferință (*soft*). | regulă obligatorie / preferință |
| Angajament | `commitment` | Ocuparea unei resurse (sală, profesor, grupă-frunză) într-un interval de timp; registrul care garantează lipsa suprapunerilor. | — |
| *Snapshot* | `ProblemSnapshot` | Intrarea imutabilă și completă a unei generări, cu ocuparea externă inclusă. | — |
| Ocupare externă | — | Ce au ocupat deja alte facultăți și secretariatul general, văzut de o generare ca indisponibil. | ocupat de altă facultate |
| *Preflight* | — | Diagnosticul de fezabilitate al datelor dinaintea generării. | verificarea datelor |
| Rulare | `generation_run` | O execuție a algoritmului pentru un orar. | generare |
| Versiune de orar | `timetable_version` | O stare a orarului unei facultăți: `draft`, `candidate`, `published`, `superseded`, `discarded`. | versiune |
| *Draft* | `status = draft` | Versiunea editabilă a unui orar. | versiune în lucru |
| Plasare blocată | `is_locked` | Plasare fixată manual, pe care generarea nu o mai mută. | blocat (lacăt) |
| *What-if* | — | Evaluarea efectului unei modificări înainte de a o aplica. | încearcă fără să salvezi |
| Micro-solver | — | Căutare locală rapidă pentru o activitate sau o ocurență, fără o generare completă. | variante găsite automat |
| *Thread* de conflict | `conflict_thread` | Discuția dedicată unui conflict, cu participanți, propuneri, voturi și rezultat. | discuție |
| Propunere (A/B/C) | `conflict_proposal` | O variantă de rezolvare a unui conflict, validată înainte de vot. | propunere |
| Escaladare | `escalated` | Trecerea unei discuții nerezolvate până la termen la decizia secretariatului general. | trimis la SG |
| Forță majoră | `constraint_override` | Excepție aprobată formal de la o constrângere obligatorie, permisă doar pentru suprapunerea unei grupe sau depășirea capacității. | forță majoră (FM) |
| Raport de prepublicare | `PrePublishReport` | Verificarea unei versiuni față de ocuparea celorlalți, fără scriere, afișată înainte de publicare. | raportul înainte de publicare |
| Publicare serializată | — | Publicarea pe rând a orarelor facultăților, fiecare verificat față de ocuparea deja publicată. | — |
| Algoritm memetic | `MemeticEngine` | Algoritm genetic în care fiecare descendent trece printr-o căutare locală înainte de a intra în populație. | — |
| Scor lexicografic | `(hard, soft)` | Compararea a două orare întâi după violările obligatorii, apoi după penalizarea preferințelor. | conflicte, scor |
| Insulă | `Island` | Subpopulație care evoluează independent; insulele schimbă periodic indivizi (migrare). | insulă |

Termenii englezești consacrați (*thread*, *draft*, *snapshot*, *seed*, *worker*, *job*) se scriu în cursiv la prima apariție într-un capitol și se articulează fără cratimă când finala se pronunță cum se scrie („threadul”, „draftul”, „snapshotul”).

## 8. Cum se citește documentația

*Tabelul 8.1 — Capitolele documentației.*

| # | Capitol | Conținut |
|---|---------|----------|
| 01 | Prezentare | capitolul de față |
| 02 | [Cerințe](02-cerinte.md) | catalogul cerințelor funcționale, tehnice și nefuncționale; cazurile de utilizare; ipotezele de lucru |
| 03 | [Stadiul cunoașterii](03-stadiul-cunoasterii.md) | orarele universitare în literatură; algoritmii genetici și forma memetică |
| 04 | [Arhitectura](04-arhitectura.md) | principii, straturi, componente, fluxuri, stack |
| 05 | [Modelul de date](05-modelul-de-date.md) | entitățile, registrul de angajamente, invarianții |
| 06 | [Algoritmul](06-algoritmul.md) | masca de săptămâni, cromozomul, constrângerile, motorul memetic, micro-solverul |
| 07 | [Parametri și reglaje](07-parametri-si-reglaje.md) | parametrii motorului și reglarea lor |
| 08 | [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md) | fazele, cuplajele, threadurile, forța majoră, publicarea |
| 09 | [Interfața](09-interfata.md) | ecranele, interacțiunile cheie, bilingvismul, accesibilitatea |
| 10 | [API și timp real](10-api-si-timp-real.md) | endpoint-uri, joburi, evenimente, notificări, import și export |
| 11 | [Securitate](11-securitate.md) | autentificare, roluri, autorizare, protecția datelor |
| 12 | [Instalare și operare](12-instalare-si-operare.md) | găzduire, configurare, backup, observabilitate |
| 13 | [Testare și evaluare](13-testare-si-evaluare.md) | strategia de testare și protocolul experimental |
| 14 | [Ghid de utilizare](14-ghid-de-utilizare.md) | pașii principali pentru fiecare rol |
| — | [Bibliografie](bibliografie.md) | sursele citate |

Cititorul grăbit poate parcurge 01 → 04 → 06. Cine vrea să înțeleagă aplicația din perspectiva utilizatorilor citește 01 → 02 → 08 → 09 → 14, iar cine o implementează sau o operează, 04 → 05 → 10 → 11 → 12.
