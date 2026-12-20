# 9. Interfața

Capitolul descrie interfața aplicației web GENESIS 2.0: cui se adresează, după ce principii este construită și cum arată identitatea ei vizuală, ce vede fiecare rol și cum se navighează între ecrane, cum funcționează ecranele cheie (grila orarului, mutarea prin *drag & drop* cu harta de fezabilitate, generarea urmărită în timp real, discuțiile de conflict, publicarea, orarul profesorului și al studentului), cum se folosește aplicația pe telefon, cum se tratează cele două limbi, română și engleză, și ce garanții de accesibilitate oferă. Capitolul descrie conținutul și comportamentul ecranelor; mecanismele din spatele lor (corelarea facultăților, *threadurile* de conflict, publicarea serializată) sunt explicate în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md), iar endpoint-urile pe care le folosesc ecranele, în [API și timp real](10-api-si-timp-real.md). Pașii concreți ai fiecărui rol sunt în [Ghidul de utilizare](14-ghid-de-utilizare.md).

> **Stadiu:** interfața este proiectată complet: structura ecranelor, datele, acțiunile, stările, textele, regulile de accesibilitate și criteriile de acceptanță. Implementarea urmează. Capturile de ecran se adaugă odată cu implementarea; până atunci, figurile capitolului sunt schițe de structură, care arată grupurile de conținut și legăturile dintre ele, nu așezarea exactă. Valorile măsurate (timpi pe sarcină, scoruri de utilizabilitate, performanță percepută) se completează după pilot; capitolul dă doar țintele.

Abrevieri: **SG** — secretariatul general; **SF** — secretariatul unei facultăți; **WCAG** — *Web Content Accessibility Guidelines*; **ARIA** — *Accessible Rich Internet Applications*; **ICS** — formatul iCalendar al calendarelor personale.

## 1. Utilizatorii și principiile de proiectare

### 1.1 Două interfețe într-un singur produs

Utilizatorii au contexte de lucru foarte diferite. Secretariatele petrec ore întregi în aplicație, pe ecrane mari. Profesorii o deschid de câteva ori pe lună, adesea de pe telefon, și preferă să reacționeze direct din email. Studenții caută un singur răspuns: unde și când au ore. Produsul are, de fapt, două interfețe care nu pot avea aceeași densitate:

- un **instrument dens** pentru secretariate, cu editor de orar, registre, cozi de decizie și discuții;
- o **suprafață de consultare simplă** pentru profesori și studenți, gândită întâi pentru telefon.

Platforma introduce și concepte fără corespondent în instrumentele obișnuite de planificare: masca de săptămâni, ocuparea externă, forța majoră, votul prin aprobare. Interfața trebuie să le explice, nu doar să le afișeze. Distanța dintre planificarea automată și acceptarea ei în practică a fost semnalată în literatură ca problemă de model și de flux de lucru, nu doar de algoritm [McCollum, 2007].

### 1.2 Principiile de experiență

Interfața respectă șase principii, derivate din personaje și din arhitectură:

1. **Același verdict peste tot.** Harta de fezabilitate, raportul de prepublicare, efectul unei încercări fără salvare și conflictele unei generări vin din același evaluator al motorului. Interfața nu calculează niciodată singură fezabilitatea: afișează verdictul serverului și îi păstrează formularea. Un card nu poate fi verde în editor și roșu la publicare pentru aceeași stare.
2. **Explicația înainte de interdicție.** Orice celulă roșie, propunere invalidă sau buton dezactivat are un „de ce” accesibil la trecerea cu pointerul, la focus și la atingere, în limbajul domeniului: „Prof. Marin predă la altă facultate · joi 13:30 · săpt. 1–14”. Un buton dezactivat fără explicație este un defect.
3. **Răspuns în ritmul gândului.** Ținta de cel mult 300 ms pentru verificarea unei mutări (N-02) este și o țintă de experiență: între ridicarea unui card și apariția hărții nu trebuie să existe o pauză perceptibilă. Mutările valide se afișează imediat, prin actualizare optimistă; scheletele de încărcare apar doar peste 300 ms.
4. **Nimic ireversibil fără confirmare, nimic reversibil cu confirmare.** Mutările în versiunea de lucru se salvează imediat și se anulează cu „Anulează”; publicarea, cererea de forță majoră, aprobarea ei și votul se confirmă explicit, cu rezumatul efectului.
5. **Lucrul nu se oprește la conflict.** Un conflict de concurență cu un coleg, pierderea conexiunii în timp real sau o generare eșuată nu blochează editorul: utilizatorul vede starea actuală și decide din nou.
6. **Fiecare rol vede întâi ce are nevoie de el.** Ecranul „acasă” al fiecărui rol pune în față decizia care îl așteaptă, apoi stadiul general.

Principiile acoperă caracteristica numită de standardul de calitate a produselor software capacitate de interacțiune [ISO/IEC, 2023]: recunoașterea adecvării (principiul 6), protecția împotriva erorilor (4), operabilitatea (3) și incluziunea (secțiunea 7).

### 1.3 Identitatea vizuală

Aspectul interfeței este fixat printr-un **set de ecrane de referință**, desenate pentru desktop și pentru telefon, în temă luminoasă și întunecată. Celelalte ecrane se construiesc din aceleași elemente, schimbând conținutul; nu se introduc componente, scări de spațiere sau raze noi. Documentația descrie conținutul și comportamentul, iar la orice neconcordanță dintre un text și ecranele de referință, câștigă ecranele.

**Două registre: Scena și Atelierul.** Interfața separă explicarea de lucru. **Scena** este o imagine-obiect, ca de lut, luminată cald: palatul universității, cu câte o fereastră pentru fiecare facultate, peisajul semestrului, clădirea facultății. Ea orientează și arată stadiul. **Atelierul** este format din plăcile de lucru de sub scenă și din ecranele de listă, tabel și decizie; el execută. Pe același ecran, scena ocupă partea de sus, iar plăcile de lucru stau dedesubt.

```mermaid
flowchart LR
    S["Scena<br/>imaginea-obiect luminată<br/>orientează, arată stadiul"]
    A["Atelierul<br/>plăci de lucru, liste, tabele<br/>execută"]
    S --> A
```

*Figura 9.1 — Cele două registre ale interfeței.*

Separarea produce o regulă verificabilă: **datele nu se scriu direct peste imaginea scenei**. Când o informație stă peste scenă (cifra „Orare publicate”, eticheta unei facultăți), ea stă pe o placă proprie, opacă sau translucidă. Grilele, tabelele, discuțiile și formularele nu stau niciodată peste scenă.

Șapte principii vizuale completează registrele:

*Tabelul 9.1 — Principiile vizuale și regulile care decurg din ele.*

| # | Principiu | Regula |
|---|-----------|--------|
| 1 | Scena orientează, atelierul execută. | Componentele de scenă nu se montează în interiorul componentelor de lucru (grila, tabelele, discuțiile). |
| 2 | Lumina este stare. | Fereastra aprinsă a unei facultăți înseamnă orar publicat, cea stinsă orar în lucru, cea blocată lipsa orarului; starea este scrisă și ca text. |
| 3 | Sticla marchează ce este activ și ce plutește peste scenă. | Efectul de sticlă se folosește doar pentru elementul activ al navigării, butoanele rotunde din antet și plăcile peste scenă. |
| 4 | Negrul conduce, verdele-lime decide și arată „acum”. | O singură pastilă neagră principală pe ecran; butonul care confirmă decizia („Aprobă”, „Confirmă”, „Decide”) este lime, cu text închis; lime marchează și elementul curent (fila, săptămâna, generarea în curs). |
| 5 | Culorile facultăților sunt identitate, nu stare. | Starea se transmite prin punct semantic și text (pe carduri, și prin iconiță); culoarea facultății apare doar lângă codul ei scris. |
| 6 | Unu pe ecran. | O singură scenă, un singur card întunecat (decizia care te așteaptă), o singură pastilă principală. |
| 7 | Materialul este cald și mat. | Suprafețele sunt griuri calde, cu umbre „de raft” sub plăci; umbrele și granulația sunt decor, nu poartă informație. |

**Culoare.** Paleta are trei familii. Suprafețele sunt griuri calde (fundalul ecranului `#E7E6E2`, plăcile `#FBFAF8` în tema luminoasă; nuanțe aproape negre în tema întunecată). Textul principal și acțiunea principală folosesc un negru cald (`#1C1C1E`), iar decizia și „acum” un verde-lime (`#D2F56B`). Stările au trei culori semantice (fezabil, atenție, conflict), folosite ca puncte lângă text; pentru textul colorat există variante mai închise, care ating pragul de contrast. Fiecare facultate are un pastel pentru umpleri mari (ferestre, carduri, blocuri de ocupare) și o culoare vie pentru punctul de lângă codul ei. Câteva culori de facultate seamănă cu stările (verzi, coral, nisip), de aceea regula 5 este obligatorie.

**Tipografie.** Trei familii: Urbanist pentru titlurile ecranelor și cifrele mari, Inter pentru textul de lucru, Geist Mono pentru coduri, ore și săptămâni. Cifrele din grile și grafice folosesc forme tabulare, ca să se alinieze pe coloane.

**Iconițe și teme.** Iconițele provin dintr-un set liniar unitar, cu sens fix pentru stări, și sunt întotdeauna însoțite de text sau de un nume accesibil. Ambele teme, luminoasă și întunecată, sunt proiectate pentru toate ecranele.

## 2. Personajele și ce vede fiecare

Interfața este proiectată pornind de la personaje: utilizatori fictivi, construiți din situațiile reale descrise de secretariate, fiecare cu obiective și cu un context de lucru [Cooper, 1999]. Tabelul 9.2 le reduce la implicațiile lor pentru interfață; cazurile de utilizare complete sunt în [Cerințe](02-cerinte.md).

*Tabelul 9.2 — Personajele și implicațiile lor pentru interfață.*

| Personaj | Rol | Context | Obiective | Ce vede întâi |
|----------|-----|---------|-----------|---------------|
| Elena | Secretariat general | desktop, zilnic în septembrie și februarie, săptămânal în rest | o singură sursă de adevăr pentru săli; să nu arbitreze manual; să știe cât de aproape e universitatea de orarul final | palatul facultăților cu stadiul fiecăreia; decizia de forță majoră care o așteaptă; escaladările |
| Andrei | Secretariat de facultate, inițiator de cuplaje | desktop cu ecran mare, ore întregi pe zi, uneori în paralel cu o colegă | un orar fără conflicte în câteva ore; ajustare ușoară; negociere fără emailuri | facultatea în construcție; conflictele de rezolvat; generarea în curs; editorul dens, utilizabil complet de la tastatură |
| Mihaela | Secretariat de facultate, primitoare de cuplaje | desktop | să afle din timp de cuplaje; orarul construit în jurul lor | podul cuplajelor: ancorările de confirmat și efectul lor asupra grupelor proprii |
| Radu | Profesor la trei facultăți | laptop și telefon, de câteva ori pe lună; restul prin email și calendar | un singur orar; să nu fie programat în două locuri; să-și mute o oră fără zece emailuri | săptămâna lui, la toate facultățile; voturile care îl așteaptă; declararea unei absențe |
| Ioana | Studentă la un master modular, cu contul în engleză | telefon | unde și când are ore; să afle imediat de o mutare | ziua de azi, cu săptămâna, paritatea și modulul; anunțurile de modificare |
| Bogdan | Administrator IT | desktop | o instalare ușor de întreținut, login cu emailul instituțional, fără surprize | starea serviciilor, a cozilor și a generărilor; utilizatorii și rolurile |
| Decanatul | Conducerea facultății | desktop, ocazional | stadiul orarului facultății; orarul publicat; aprobarea forței majore, dacă instituția o cere | clădirea facultății în secțiune; discuțiile facultății, în citire și cu mesaje |

## 3. Harta ecranelor pe roluri

### 3.1 Cadrul aplicației

Toate ecranele autentificate împart același cadru (*shell*):

- **pe desktop:** o bară laterală îngustă de navigare (*rail*), cu zonele rolului; un panou de proiect, cu utilizatorul, zonele cu contoare și lista de lucru a ecranului (pentru SG, stadiul tuturor facultăților); zona principală, cu antetul (titlu, subtitlu cu data și faza, clopoțelul notificărilor, pastilele de acțiune) și conținutul;
- **pe tabletă:** bara de navigare rămâne, iar panoul de proiect devine un sertar lateral;
- **pe telefon:** antetul (titlu, subtitlu, clopoțel, avatar), conținutul pe o coloană și o bară de file plutitoare, cu patru file: **Acasă**, **a doua zonă a rolului**, **Notificări** și **Mai multe**. „Mai multe” deschide un sertar cu celelalte zone, comutatorul de rol, profilul, preferințele, limba, abonarea la calendar și deconectarea.

Căutarea globală (`Ctrl+K`) găsește, de pe orice ecran, săli, profesori, discipline, grupe și discuții.

```mermaid
flowchart LR
    subgraph D["Desktop"]
        direction LR
        R["Bara de navigare<br/>zonele rolului<br/>preferințe"]
        PP["Panou de proiect<br/>utilizatorul, contoare<br/>lista de lucru"]
        subgraph MAIN["Zona principală"]
            direction TB
            HB["Antet<br/>titlu, subtitlu, clopoțel,<br/>pastilele de acțiune"]
            CT["Conținut<br/>scenă și plăci de lucru"]
            HB --> CT
        end
        R --- PP --- MAIN
    end
    subgraph M["Telefon"]
        direction TB
        TB1["Antet<br/>titlu, subtitlu, clopoțel, avatar"]
        MC["Conținut pe o coloană"]
        TABS["Bară de file<br/>Acasă · a doua zonă ·<br/>Notificări · Mai multe"]
        TB1 --> MC --> TABS
    end
```

*Figura 9.2 — Structura cadrului aplicației pe desktop și pe telefon.*

### 3.2 Navigarea pe roluri

Zonele din bara de navigare depind de rolul activ, iar fiecare rol are propriul ecran „acasă”. Un utilizator cu mai multe roluri are un comutator de rol; rolul activ determină doar navigarea, iar autorizarea rămâne cea a tuturor rolurilor lui, verificată de server la fiecare cerere (vezi [Securitate](11-securitate.md)).

Ecranele au coduri ierarhice, folosite în toată documentația: litera rolului (inițiala personajului: **E** pentru secretariatul general, **A** pentru secretariatul de facultate, **R** pentru profesor, **I** pentru student, **B** pentru administrator, **D** pentru decanat, **T** pentru ecranele comune), numărul zonei și, după punct, sub-ecranul sau pasul. De exemplu, A2.3 este raportul înainte de publicare, din zona „Editor orar”.

*Tabelul 9.3 — Zonele de navigare și ecranul „acasă” pe roluri.*

| Rol | Zonele, în ordine | Acasă |
|-----|-------------------|-------|
| Secretariat general | Centru de comandă (E1) · An universitar (E8) · Semestru (E2) · Săli și rezervări (E3) · Resurse (E9) · Forță majoră (E4) · Escaladări (E5) · Arhivă (E6) · Rapoarte (E7, cu jurnalul de audit) | E1 · palatul universității |
| Secretariat de facultate | Atelier (A1) · Editor orar (A2) · Generări (A3) · Versiuni (A4) · Conflicte (A5) · Cuplaje (A6) · Date (A7) · Jurnal de audit (A8) | A1 · facultatea în construcție, sau A1.2 · podul cuplajelor |
| Profesor | Săptămâna mea (R1) · Disponibilitate (R2) · Conflictele mele (R3) | R1 · săptămâna mea |
| Student | Azi (I1) · Săptămâna (I2) · Ghid (I3) | I1 · azi |
| Administrator | Sala mașinilor (B1) · Utilizatori (B2) · Setări (B3) · Jurnal de audit (B4) | B1 · sala mașinilor |
| Decanat | Clădirea facultății (D1) · Orarul publicat (D2) · Conflicte (D3) · Forță majoră (D4, dacă este configurată) · Jurnal de audit (D5) | D1 · clădirea facultății |

O facultate este de regulă și inițiatoare, și primitoare de cuplaje. Ecranul „acasă” al secretariatului se alege automat, după raportul dintre cuplajele primite și cele inițiate (atelierul pentru inițiator, podul cuplajelor pentru primitor), și se poate fixa din preferințe.

### 3.3 Harta ecranelor

```mermaid
flowchart LR
    LOGIN["T1 · Autentificare și invitație"] --> HOME{"Rolul activ"}

    subgraph SG["Secretariat general"]
        E1["E1 · Centru de comandă"] --> E2["E2 · Semestru"]
        E1 --> E3["E3 · Săli și rezervări"]
        E1 --> E4["E4 · Forță majoră"]
        E1 --> E5["E5 · Escaladări"]
        E1 --> E6["E6 · Arhivă"]
        E1 --> E7["E7 · Rapoarte"]
    end

    subgraph SF["Secretariat de facultate"]
        A1["A1 · Atelier"] --> A7["A7 · Date, oferte, restricții"]
        A1 --> A6["A6 · Cuplaje"]
        A1 --> A2["A2 · Editor orar"]
        A2 --> A31["A3.1 · Generarea live"]
        A2 --> A41["A4.1 · Compară versiuni"]
        A2 --> A23["A2.3 · Verificare și raport"]
        A23 --> A24["A2.4 · Publicare reușită"]
        A12["A1.2 · Podul cuplajelor"] --> A6
    end

    subgraph PR["Profesor"]
        R1["R1 · Săptămâna mea"] --> R2["R2 · Disponibilitate"]
        R1 --> R12["R1.2 · Declară o absență"]
    end

    subgraph ST["Student"]
        I1["I1 · Azi"] --> I2["I2 · Săptămâna"]
        I1 --> I3["I3 · Ghid"]
    end

    subgraph IT["Administrator și decanat"]
        B1["B1 · Sala mașinilor"] --> B2["B2 · Utilizatori și roluri"]
        D1["D1 · Clădirea facultății"]
    end

    HOME --> E1
    HOME --> A1
    HOME --> A12
    HOME --> R1
    HOME --> I1
    HOME --> B1
    HOME --> D1

    T3["T3 · Discuția de conflict"]
    T4["T4 · Notificări"]
    T2["T2 · Acțiune din email"]
    E4 --> T3
    E5 --> T3
    A2 --> T3
    A23 --> T3
    R1 --> T3
    D1 --> T3
    T4 --> T3
    T2 -. "Discută în aplicație" .-> T3
```

*Figura 9.3 — Harta ecranelor pe roluri. Săgețile continue sunt legături de navigare; săgeata punctată pornește din pagina publică deschisă dintr-un email.*

Harta are un nod de convergență: **discuția de conflict (T3)**, la care se ajunge din editor, din raportul de prepublicare, din coada de forță majoră, din escaladări, din orarul profesorului, din notificări și din email. De aceea discuția are o **adresă canonică unică**, independentă de rol: același link funcționează pentru un secretariat, pentru un profesor și pentru SG, iar fiecare vede vederea rolului său.

### 3.4 Adresele și stările comune

- **Limba nu apare în adresă**, deci un link rămâne valid în ambele limbi.
- **Starea editorului** (versiunea, vederea, ținta, săptămâna) stă în adresă, ca un link trimis unui coleg să deschidă aceeași vedere.
- **Situațiile neobișnuite** au un comportament uniform pe toate ecranele: eroarea de rețea, lipsa permisiunilor, conflictul de concurență, sesiunea expirată și pierderea conexiunii în timp real apar în regiunea afectată, iar datele deja încărcate rămân vizibile, marcate ca neactualizate.
- **Stările goale** spun ce urmează, nu doar că nu există date („Azi nu ai ore. Următoarea: luni, 18:00, …”).

## 4. Ecranele cheie

### 4.1 Ecranele „acasă” ale secretariatelor

**Centrul de comandă al secretariatului general (E1)** combină scena palatului universității cu o grilă de plăci. Fiecare facultate are o fereastră: aprinsă dacă a publicat, stinsă dacă lucrează, blocată dacă nu are orar în semestru. Ferestrele sunt butoane cu nume accesibil („publicat pe 3 noiembrie”), iar aceleași informații apar și în lista „Facultăți · stadiu” din panou („Publicat v7”, „Generare · 68 %”, „Verificare date”), deci scena nu este niciodată singura sursă a informației. Sub scenă:

- singura placă întunecată a ecranului este **decizia care o așteaptă pe Elena**: cererea curentă de forță majoră, cu solicitantul, activitățile, săptămânile afectate, motivarea și butoanele „Respinge” și „Aprobă”;
- placa „Escaladări” numără discuțiile peste termen și le arată pe cele mai vechi;
- placa „Săli acum” arată ocuparea sălilor la ora curentă;
- contorul „Orare publicate” arată câte facultăți au publicat.

**Semestrul (E2)** arată peisajul celor 14 săptămâni didactice, cu paritatea, vacanța și zilele libere, fazele planificării cu indicatorul fiecăreia („3 neancorate” la cuplaje, „6 / 10” la generare) și perioadele de predare ca măști de săptămâni. **Sălile și rezervările (E3)** reunesc ocuparea curentă, harta „unde e înghesuială” pe zile și intervale, rezervările care cer o decizie, căutarea unei săli libere după capacitate și dotări și registrul complet al sălilor.

**Atelierul secretariatului de facultate (A1)** are aceeași structură: scena facultății în construcție, al cărei grad de construcție reflectă completarea datelor, apoi conflictele de rezolvat (primul lucru care are nevoie de utilizator), generarea în curs, versiunea în lucru cu scorul ei, cuplajele trimise și primite, verificarea datelor și faza semestrului. **Podul cuplajelor (A1.2)**, ecranul „acasă” al primitorului, pune în față ancorările de confirmat și cererile noi de cuplaj.

### 4.2 Editorul de orar

Editorul (A2) este singurul ecran în care se modifică direct un orar. El lucrează pe un **șablon săptămânal**, zi × oră, cu recurența exprimată prin măști de săptămâni, și este construit ca grilă proprie, nu pe o componentă de calendar: o componentă de calendar ar fi impus o săptămână fictivă, cu date false, și nu ar fi avut vederi pe resurse potrivite pentru paritate și module. Componenta de calendar se folosește doar pentru vederile cu date reale (orarul profesorului, ocuparea unei săli într-o săptămână anume).

```mermaid
flowchart TB
    subgraph CTX["Bara de context"]
        direction LR
        V["Versiunea 4 · în lucru<br/>bazată pe versiunea 3"]
        PR["Prezența colegilor"]
        AC["Generează orarul · Compară versiuni<br/>Publică orarul"]
    end
    subgraph TOOL["Bara de instrumente"]
        direction LR
        VW["Vedere: Grupă, Profesor,<br/>Sală, Clădire"]
        TG["Ținta: anul, seria, programul"]
        UD["Anulează · Refă<br/>Blochează selecția"]
    end
    subgraph WORK["Zona de lucru"]
        direction LR
        GRID["Grila orarului<br/>zilele × orele programului<br/>cardurile de activitate<br/>harta de fezabilitate"]
        SIDE["Panou contextual<br/>conflicte, raport înainte de publicare,<br/>încearcă fără să salvezi, legenda"]
    end
    CTX --> TOOL --> WORK
```

*Figura 9.4 — Structura editorului de orar.*

**Grila.** Coloanele sunt zilele programului. Vertical, grila are un rând pentru fiecare diviziune de 5 minute, rezoluția modelului de timp al motorului, iar liniile vizibile sunt doar orele de început ale grilei programului (de exemplu 08:30, 10:00, 11:30). Astfel, ocuparea externă venită de la o facultate cu altă grilă orară apare exact la ora ei.

**Vederile:**

- *Grupă* — activitățile țintei și ale formațiilor înrudite: cursul pe serie, seminarul pe grupă, laboratoarele pe semigrupe;
- *Profesor* — inclusiv ocuparea lui la alte facultăți, afișată ca nemutabilă;
- *Sală* — activitățile tuturor facultăților și rezervările SG;
- *Clădire* — o cronologie pe săli, cu rânduri virtualizate.

Două activități în același interval, cu măști disjuncte (săptămâni impare și pare), nu sunt în conflict și se afișează alăturat, pe jumătăți de lățime: este forma vizuală a testului de suprapunere pe măști (vezi [Algoritmul](06-algoritmul.md)).

**Cardul de activitate** conține disciplina, tipul și formația, profesorul, sala și insignele. Stările lui (selectat, ridicat, ținut de un coleg, blocat, în conflict, cu atenție, extern, cuplat, cu forță majoră) se transmit prin iconiță și text, nu doar prin culoare.

**Insigna de recurență** rezumă masca în câteva caractere, iar banda de săptămâni o arată complet, cu separator între module și cu săptămâna curentă marcată.

*Tabelul 9.4 — Exemple de insigne de recurență.*

| Săptămânile active | Perioada | Insigna RO | Insigna EN | Banda |
|--------------------|----------|------------|------------|-------|
| 1–14 | semestrul întreg | `S` | `W` | `■■■■■■■■■■■■■■` |
| 1, 3, 5, …, 13 | semestrul întreg | `I` | `O` | `■□■□■□■□■□■□■□` |
| 2, 4, 6, …, 14 | semestrul întreg | `P` | `E` | `□■□■□■□■□■□■□■` |
| 1–7 | modulul 1 | `M1` | `M1` | `■■■■■■■│□□□□□□□` |
| 9, 11, 13 | modulul 2 | `M2-I` | `M2-O` | `□□□□□□□│□■□■□■□` |
| doar 7 | semestrul întreg | iconița de reprogramare și `7` | iconița și `7` | `□□□□□□■□□□□□□□` |
| 1–10 | semestrul întreg | `C·10` | `C·10` | `■■■■■■■■■■□□□□` |

Derivarea insignei din mască are o implementare în motor și una în client, verificate pe același fișier de exemple de test. Funcția comună întoarce un cod semantic (tip, paritate, perioadă, număr de săptămâni), nu text; textul se obține prin traducere, deci exemplele de test nu depind de limbă. Numele accesibil al insignei este forma lungă: „la două săptămâni, săptămânile impare, modulul 2”.

**Blocarea, anularea și colaborarea.**

- O plasare blocată nu mai este mutată de algoritm la generările următoare. Blocarea se face pe card, pe o selecție sau în bloc („Deblochează anul 1”), ceea ce permite regenerarea unei părți a orarului cu restul fixat.
- „Anulează” și „Refă” sunt **per utilizator și per sesiune**, nu comune: o stivă comună ar anula mutările altcuiva. Dacă un coleg a modificat între timp aceeași activitate, anularea nu mai este posibilă, iar utilizatorul află de ce.
- Mai mulți membri ai secretariatului pot edita aceeași versiune: cardul ținut de un coleg apare marcat, nu blocat, iar mutările colegilor sosesc în timp real, evidențiate scurt.
- Panoul „Încearcă fără să salvezi” combină mai multe mutări fără a le salva, cu efectul cumulat calculat de server, și le aplică apoi pe toate odată sau pe niciuna.

Editarea orarului, a măștilor și a disponibilității este disponibilă de la 1024 px lățime. Sub această lățime, ecranele respective afișează orarul în citire și explică de ce.

### 4.3 Mutarea prin drag & drop cu harta de fezabilitate

Harta de fezabilitate este legătura cea mai directă dintre interfață și motor. Când utilizatorul ridică un card, interfața cere **o singură dată** verdictul pentru toate pozițiile posibile (zi, oră de început) ale activității și îl desenează peste grilă:

- **verde** — fezabil;
- **galben** — fezabil doar cu altă sală sau cu un cost soft mai mare (de exemplu, o fereastră de 2 ore pentru o grupă);
- **roșu** — conflict hard.

Verdictul este calculat de micro-solver pe evaluatorul incremental al algoritmului, deci principiul „același verdict peste tot” este garantat prin construcție. Pentru fiecare celulă, răspunsul conține verdictul, cea mai bună sală și cel mult trei motive structurate, pe care eticheta explicativă (*tooltip*) le formulează în limbajul domeniului.

```mermaid
sequenceDiagram
    autonumber
    actor U as Andrei
    participant G as Grila orarului
    participant API as API · what-if și plasări
    participant H as Canal în timp real
    actor C as Colegă conectată
    U->>G: ridică cardul, cu pointerul sau cu tastatura
    G-)H: prezență, cardul e ținut
    H-)C: cardul apare ținut de Andrei
    G->>API: harta de fezabilitate pentru serie
    API-->>G: verdict pe celule, cea mai bună sală, motive
    G->>G: desenează harta, cu culoare și model de umplere
    U->>G: trece peste o celulă roșie
    G-->>U: motivul, cu profesorul, facultatea, ziua, săptămânile
    U->>G: lasă cardul pe o celulă
    alt celulă verde
        G->>G: actualizare optimistă
        G->>API: salvează plasarea, cu eticheta versiunii
        alt versiunea e actuală
            API-->>G: 200 și eticheta nouă
            API-)H: plasare modificată
            H-)C: grila colegei se actualizează
        else un coleg a mutat între timp
            API-->>G: 412 și starea curentă
            G-->>U: mutarea e anulată, cu explicația
        end
    else celulă galbenă
        G-->>U: dialog cu sala alternativă și costul
    else celulă roșie
        G-->>U: Vezi propuneri sau Deschide discuție
    end
    G-)H: prezență, cardul e eliberat
```

*Figura 9.5 — Secvența unei mutări prin drag & drop, cu harta de fezabilitate, concurența optimistă și propagarea la colegi.*

Patru decizii fac harta utilizabilă:

1. **Cererea unică**, la ridicarea cardului, nu la fiecare deplasare a pointerului; rezultatul se păstrează până la următoarea mutare pe versiune. Ținta percepută, de la ridicare la desenarea hărții, este de cel mult 400 ms (300 ms pe server și desenarea).
2. **Degradarea controlată.** Până la răspuns, celulele rămân neutre, iar plasarea este permisă, pentru că serverul validează oricum fiecare scriere. Dacă harta nu sosește, interfața spune: „Poți muta; verificarea se face la plasare.”
3. **Codificarea redundantă.** Culorile sunt dublate de un model de umplere (plin, puncte, hașură diagonală), ca harta să fie lizibilă fără percepția culorilor.
4. **Plasarea pe roșu nu salvează.** Ea deschide propunerile micro-solverului (cel mult 2 s) sau, dacă este implicată altă facultate, o discuție. Serverul păstrează aceeași regulă: o salvare care ar introduce un conflict hard este refuzată, iar harta face ca acest caz să apară doar la o schimbare concurentă.

Pentru o activitate la două săptămâni, tasta `Alt` cere harta pentru paritatea opusă, deci trecerea din săptămânile impare în cele pare devine o mutare obișnuită.

**Fără mouse.** Editorul este utilizabil complet de la tastatură: săgețile mută focusul între carduri, `Enter` ridică un card și afișează harta, săgețile aleg ținta, cu anunțul verdictului („joi 11:30, fezabil, amfiteatrul A1”), `Enter` plasează, `Esc` anulează. Pentru cine nu poate trage cardul, meniul lui conține „Mută…”, care pune grila în modul de alegere a țintei: un singur clic plasează cardul. Cele trei moduri folosesc aceeași hartă și același endpoint, deci nu există o cale secundară cu verificări mai slabe.

### 4.4 Generarea urmărită live

Ecranul de generare (A3.1) face vizibilă evoluția algoritmului memetic. Îi spune secretariatului dacă merită să aștepte și explică, în demonstrații, cum progresează căutarea. Datele vin doar din evenimentul de progres al rulării, transmis în timp real de cel mult patru ori pe secundă (N-01).

```mermaid
flowchart TB
    subgraph SC["Starea generării"]
        direction LR
        BIG["Cifra mare<br/>97,84 % · generația 412 · 01:01<br/>sau infezabil · 3 conflicte hard"]
        TEL["Indicatori<br/>conflicte hard, penalizare soft,<br/>timp rămas"]
        STOP["Oprește generarea"]
    end
    subgraph AT["Evoluția și detalierea"]
        direction LR
        CH["Graficul live, pe două panouri<br/>sus: conflicte hard pe tip<br/>jos: scorul cel mai bun și mediu"]
        HM["Harta de căldură<br/>a conflictelor, zile × ore"]
        IS["Insulele<br/>cea mai bună marcată"]
        PA["Detalii tehnice, restrânse<br/>profil, populație, căutare locală,<br/>migrare, buget, seed"]
    end
    SC --> AT
```

*Figura 9.6 — Structura ecranului de generare live.*

**Graficul respectă ordinea lexicografică a motorului.** Motorul compară soluțiile întâi după violările hard, apoi după costul soft, iar scorul afișat (0–100 %) are sens numai pentru soluțiile fezabile (vezi [Algoritmul](06-algoritmul.md)). De aceea graficul are **două panouri suprapuse, pe aceeași axă a timpului**: sus, violările hard ale celui mai bun individ, ca linie în trepte, cu defalcarea pe tipuri; jos, scorul celui mai bun individ și scorul mediu, desenate doar de când există o soluție fezabilă. Un grafic unic, cu un scor scalar, ar ascunde trecerea de la infezabil la fezabil, cel mai important eveniment al unei rulări. Cifra mare urmează aceeași regulă: „97,84 %” sau „infezabil · 3 conflicte hard”. Graficul desenează cel mult 600 de puncte, cu o eșantionare care păstrează forma curbei.

**Harta de căldură** arată, pe zile × ore, numărul de conflicte ale celui mai bun individ, cu valoarea scrisă în fiecare celulă. O revizuire sistematică a metodelor de vizualizare pentru orare nu găsește hărți termice în lucrările academice [Alencar et al., 2019]; harta leagă însă scorul de locurile din orar care îl produc.

**Insulele.** Opt plăci reprezintă insulele modelului paralel, fiecare cu scorul ei și un mini-grafic al evoluției; insula care deține cel mai bun individ este marcată, deci schimbarea ei după o migrare devine vizibilă.

**Generarea nu ține utilizatorul pe loc.** Andrei poate închide ecranul; rezultatul îl găsește prin notificare. Oprirea spune ce se păstrează: „Păstrăm cel mai bun orar găsit până acum (97,12 %, 0 conflicte hard) ca versiune nouă, în lucru.” La reconectare, ecranul cere istoricul eșantionat al progresului și completează graficul. Sămânța generării se poate copia; împreună cu *snapshotul*, ea permite repetarea identică a rulării (N-08).

**Compararea versiunilor (A4.1).** După o generare, secretariatul alege versiunea potrivită pe un ecran care pune față în față metricile a două versiuni (scorul sau „infezabil”, violările hard și penalizările soft pe tip, ferestrele, încărcarea maximă pe zi), lista activităților diferite (înainte → după) și grila suprapusă.

### 4.5 Verificarea datelor, raportul de prepublicare și publicarea

Același ecran (A2.3) găzduiește două verificări:

- **verificarea datelor**, înainte de generare: problemele, grupate în „Blocante” și „Avertismente”, fiecare cu explicația și cu legătura spre corectură. Un cuplaj încă neacceptat este doar avertisment: cursul cuplat se planifică provizoriu cu grupele ambelor facultăți;
- **raportul înainte de publicare**, cu trei secțiuni: conflictele interne, cu reparările găsite automat („Aplică reparația”); conflictele cu resursele altor părți, întâi cu variantele care mută doar versiunea proprie, apoi cu „Deschide discuție”; avertismentele (ferestre mari, săli supradimensionate). Deasupra lor stau blocantele publicării, între care cuplajele nedecise, fiecare cu legătura spre cuplaj; primitorul poate decide direct din blocant („Acceptă”, „Propune altă plasare”, „Respinge”). La republicare, raportul cere și săptămâna de la care se aplică modificările (implicit săptămâna următoare).

Interfața împarte publicarea în trei momente distincte: raportul, confirmarea cu rezumatul efectelor și ecranul de publicare reușită.

```mermaid
flowchart TD
    S(["Apasă «Publică orarul»"]) --> R1["Raport înainte de publicare"]
    R1 --> R2{"Conflicte interne?"}
    R2 -- "da" --> P4["Aplică reparațiile<br/>sau ajustează în editor"] --> R1
    R2 -- "nu" --> R3{"Conflicte cu<br/>alte părți?"}
    R3 -- "da" --> R5{"Există mutări doar<br/>în versiunea proprie?"}
    R5 -- "da" --> P6["Aplică mutările proprii"] --> R1
    R5 -- "nu" --> R13["Se deschid discuțiile<br/>după rezolvare, raportul se reia"] --> R1
    R3 -- "nu" --> R8["Rezumat: activități,<br/>profesori și studenți anunțați"]
    R8 --> P9["Confirmă publicarea"]
    P9 --> R10{"Rezultat"}
    R10 -- "publicat" --> R11["Publicare reușită"]
    R10 -- "altă facultate a publicat între timp" --> R12["Raport actualizat"] --> R1
    R10 -- "versiune modificată" --> R14["Versiune reîncărcată"] --> R1
```

*Figura 9.7 — Publicarea din perspectiva secretariatului.*

Rezumatul dinaintea confirmării spune efectul în cifre: „Publici versiunea 4 a orarului? 212 activități; 40 de profesori și 970 de studenți vor fi anunțați.” Cât rulează publicarea, acțiunea devine un indicator de progres („Publicăm… materializăm 2 049 de ocurențe”). Dacă altă facultate publică exact atunci, ecranul revine la raportul actualizat: „Între timp, altă facultate a publicat. Am găsit 1 conflict nou; vezi raportul actualizat.” Aceasta este traducerea în interfață a publicării serializate.

Două reguli încadrează fluxul. Activitățile deja publicate ale altor părți nu se mută direct, nici din raport, nici din editor: când un conflict nu se rezolvă prin mutări în versiunea proprie, singura cale este discuția. Iar publicarea **nu pornește niciodată automat**, nici după încheierea discuțiilor: raportul se reia, iar publicarea cere din nou confirmarea explicită.

**Publicarea reușită (A2.4)** închide o etapă lungă: în scena palatului se aprinde fereastra facultății, iar rezumatul arată câte activități s-au publicat, câți studenți și profesori au fost anunțați și faptul că fluxurile de calendar s-au actualizat.

### 4.6 Discuția de conflict

Discuția de conflict (T3) este ecranul prin care facultățile ajung la un acord fără emailuri și fără arbitraj manual (R-13, R-16). Mecanismul (participanți, vot, aplicare, escaladare) este descris în [Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md#6-threadurile-de-conflict).

```mermaid
flowchart TB
    subgraph H["Antet"]
        H1["Tipul, resursa, ziua și ora, săptămânile"]
        H2["Starea, termenul, facultățile implicate"]
    end
    subgraph B["Conținut"]
        subgraph L["În conflict"]
            L1["Activitatea 1<br/>card și banda de săptămâni"]
            L2["Activitatea 2<br/>card și banda de săptămâni"]
        end
        subgraph C["Propuneri"]
            C1["A · mutarea, efectul<br/>aprobări, comutatorul Aprob"]
            C2["B · aprobată de toți<br/>«Se aplică B…»"]
            C3["C · invalidă, cu motivul"]
            C4["+ Propunere proprie"]
        end
        subgraph R["Oameni și discuție"]
            R1["Participanții<br/>rol, obligatoriu, a votat"]
            R2["Mesaje<br/>și mesaje de sistem"]
        end
    end
    F["Acțiune secundară<br/>Cere forță majoră<br/>doar pentru tipurile aprobabile"]
    H --> B --> F
```

*Figura 9.8 — Structura discuției de conflict.*

- **Antetul** spune numărul discuției, tipul și resursa („Sală rezervată · amfiteatrul A2 · joi 11:30 · săpt. 8–14”), starea, termenul și facultățile implicate.
- **În stânga** stau activitățile în conflict, fiecare cu facultatea ei și cu banda de săptămâni.
- **În centru** stau propunerile A, B, C găsite automat și cele scrise de participanți, fiecare cu efectul calculat („0 conflicte noi · grupa 633: fereastră de 2 h joi”), cu aprobările primite și cu comutatorul „Aprob”. Votul este prin aprobare [Brams și Fishburn, 1978]: un participant poate aproba mai multe propuneri. Interfața face convergența explicită: propunerii căreia îi lipsește o singură aprobare i se spune, în text, ce mai lipsește („Mai lipsește aprobarea Mihaelei”).
- **În dreapta** stau participanții (rol, obligatoriu sau nu, a votat sau nu) și mesajele, cu mesajele de sistem.
- **Acțiunea secundară** „Cere forță majoră” apare doar pentru tipurile aprobabile (suprapunere de grupă, capacitate) și doar pentru secretariatele facultăților implicate; pentru un profesor în două locuri nu se oferă.

Propunerea care întrunește toate aprobările **nu are buton de aplicare**: se aplică automat la ultimul vot, din aplicație sau din email, după reverificare. Toți participanții văd „Se aplică B…”, apoi „Rezolvat: B a fost aplicată pe 12 nov, 14:05”, iar discuția devine doar citire. O propunere proprie se validează la fiecare modificare, în cel mult 300 ms; una devenită invalidă între timp este estompată, cu motivul, și nu mai poate fi aprobată. Dacă reverificarea eșuează la aplicare, mesajul spune de ce: „B nu mai e validă: sala 316 a fost rezervată între timp. Alegeți altă variantă.”

Discuția are patru vederi, după rol:

*Tabelul 9.5 — Vederile discuției de conflict.*

| Vedere | Cine | Ce poate face |
|--------|------|---------------|
| Secretariat de facultate | `owner`, `affected` | aprobă, propune, scrie mesaje, cere forță majoră |
| Profesor | `affected` | aprobă, scrie mesaje; nu propune mutări ale seriilor altor profesori și nu cere forță majoră |
| Secretariat general | `approver`, la escaladare | alege o propunere, cu motivare („Decide”), sau cere variante noi |
| Decanat | cititor | citește în timp real și scrie mesaje, fără vot și fără propuneri; „Urmărește discuția” aduce notificări la orice activitate |

Studentul nu are o vedere a discuției: află rezultatul din notificările de modificare a orarului.

### 4.7 Cuplajele, forța majoră și escaladările

**Cuplajele (A6)** au două file, „Trimise” și „Primite”. Pentru fiecare cuplaj se văd disciplina, componentele, cine planifică fiecare formație, numărul de studenți și, separat, starea acordului și starea ancorării, ca text și iconiță; cele două pot coexista (acord nedecis, plasare trimisă). Panoul de confirmare a ancorării arată plasarea propusă („joi 11:30, săpt. 1–14, amfiteatrul A2”), faptul că locul este ținut provizoriu până la decizia primitorului și efectul asupra grupelor proprii (ferestre, încărcare pe zi). Inițiatorul are „Trimite plasarea”; primitorul are „Acceptă”, „Propune altă plasare” și „Respinge” (cu motiv obligatoriu).

**Forța majoră (E4)** este coada de decizie a secretariatului general. Fiecare cerere arată solicitantul și facultatea, vechimea, perechea de activități, grupa, săptămânile și termenul; cererea deschisă arată conflictul pe axa zilei („Marți, grupa 322 · suprapunere 80 min”), banda săptămânilor afectate, motivarea, cine este afectat și istoricul discuției de origine. Confirmarea spune explicit efectul înainte de decizie, pentru că o decizie de forță majoră se aplică pe loc. Când instituția cere și aprobarea decanatului, filtrul „Așteaptă decizia mea” separă cererile care îl privesc pe fiecare aprobator.

**Escaladările (E5)** pun în față escaladarea cea mai veche: depășirea termenului, tipul și resursa, propunerile valide cu aprobările lor („A · 2 din 3”) și butonul „Decide”. Lângă ea stau celelalte escaladări, ordonate după termen, statistica pe săptămâni și ultimele decizii ale SG.

### 4.8 Orarul profesorului

**Săptămâna mea (R1)** reunește orarul profesorului de la toate facultățile, într-o vedere de calendar cu date reale. Activitățile sunt colorate pe facultate, iar culoarea este dublată de codul scurt al facultății. Comutatorul Săptămână / Semestru arată tiparul: ce este săptămânal și ce este pe module. Ecranul mai conține:

- **„Ce așteaptă de la tine”** — voturile deschise;
- **„Declară o absență”** (R1.2) — intervalul de date și motivul opțional; înainte de confirmare, aplicația afișează ocurențele afectate („3 ocurențe la 3 facultăți”) și, opțional, un înlocuitor. Recuperările se caută în aceeași săptămână, apoi în următoarea, dar niciodată după sfârșitul perioadei de predare a disciplinei; dacă nu există loc, rămân înlocuitorul sau ședința online;
- **„Cere o modificare”** pe o activitate, cu motiv: orele publicate nu se mută direct, ci prin discuție;
- **„Abonează-te în calendar”** (R1.3) — un link secret, generat din cont, pentru calendarele personale obișnuite; regenerarea linkului îl revocă pe cel vechi.

La prima autentificare, ecranul arată afilierile profesorului și îl invită să-și verifice disponibilitatea. Disponibilitatea (R2) se „pictează” pe o grilă a săptămânii, cu trei pensule: indisponibil (hard), de evitat și preferat (soft), opțional doar în anumite săptămâni.

**Votul din email (T2).** Profesorul poate vota fără parolă, dintr-o pagină deschisă prin linkul din email. Pagina arată identitatea votantului („Votezi ca …”), propunerea, efectul ei pentru destinatar și un singur buton principal, care repetă eticheta propunerii („Aprob B”). Simpla deschidere a paginii nu produce niciun efect, deci scanerele de linkuri din clienții de email nu pot vota. Dacă linkul a expirat sau discuția s-a schimbat între timp, pagina arată starea actuală („Discuția a fost rezolvată între timp cu propunerea A.”).

### 4.9 Orarul studentului

**Azi (I1)** este proiectat întâi pentru telefon și răspunde la întrebarea „unde și când am ore azi”.

```mermaid
flowchart LR
    I1["Azi"]
    CTX["Contextul zilei<br/>grupa · joi, 12 nov<br/>săpt. 7 · impară · M1"]
    DS["Alegerea zilei<br/>L M M J V"]
    BN["Anunțuri de modificare<br/>oră mutată, profesor înlocuitor,<br/>online, anulată"]
    TL["Activitățile zilei, în ordine<br/>ora, disciplina, tipul, sala,<br/>profesorul, insigna"]
    NAV["Navigare<br/>Azi · Săptămâna ·<br/>Notificări · Mai multe"]
    I1 --> CTX
    I1 --> DS
    I1 --> BN
    I1 --> TL
    I1 --> NAV
```

*Figura 9.9 — Structura ecranului „Azi” pe telefon.*

Blocul de dată pune în față ce face necesar un orar cu recurență neuniformă: **săptămâna didactică, paritatea și modulul**. Fiecare schimbare (oră mutată, profesor înlocuitor, oră mutată online, oră anulată, cu recuperarea, dacă există) este anunțată de un banner și de o notificare: „Cursul de joi, 13:30, s-a mutat vineri 20 nov, 13:30, sala 321.” Activitatea mutată apare marcată în săptămâna respectivă, cu poziția veche tăiată.

- **Săptămâna (I2)** arată orarul grupei pe o săptămână anume; pe desktop, aceeași vedere este disponibilă pentru orarul grupei.
- **Ghidul (I3)** explică vizual paritatea și modulele, pentru cine vede pentru prima dată un orar modular: pista celor 14 săptămâni, cu granița dintre module, paritatea fiecărei săptămâni și săptămâna curentă marcată. Atingerea unei insigne deschide banda de săptămâni a activității: „Are loc în săptămânile 1–7; nu are loc în 8–14.”
- **Fără rețea**, aplicația afișează ultima săptămână vizualizată, salvată local, cu ora ultimei actualizări (§5.1).
- **După sfârșitul semestrului**, ecranele arată „Semestrul I s-a încheiat. Orarul semestrului II apare aici după publicare.”, iar la publicarea semestrului următor ecranele și abonarea la calendar trec singure pe el.

### 4.10 Decanatul, administratorul și ecranele comune

**Clădirea facultății (D1)**, ecranul decanatului, arată faza, conflictele deschise, data publicării și, dacă instituția o cere, cererile de forță majoră de aprobat. Decanatul vede orarul publicat în citire, cu comparația față de versiunile publicate anterior, și discuțiile facultății, pe care le poate citi, comenta și urmări. Decanatul nu aprobă publicarea: aceasta aparține secretariatului facultății.

**Sala mașinilor (B1)**, ecranul administratorului, arată starea serviciilor (baza de date, cache-ul, furnizorul de identitate, serviciul de email), lungimea cozilor de lucru, generările în curs și cele fără progres, generările eșuate recent, rata de erori la email și ultimul backup reușit (vezi [Instalare și operare](12-instalare-si-operare.md)).

**Ecranele comune** tuturor rolurilor:

- **Autentificarea și invitația (T1)** — un singur buton, „Intră în GENESIS”, deschide fereastra de autentificare cu emailul instituțional: parolă sau cod de 6 cifre primit pe email, doar de pe domeniile permise ale instituției. Personalul își creează contul la primul login, pe baza unei invitații; studenții și-l creează singuri, cu adresa de student, și văd doar mesajul „Contul tău nu e încă legat de o grupă. Secretariatul facultății te adaugă la grupa ta.” până îi leagă secretariatul de grupă (ADR-0017). Butonul pentru SSO apare doar la instituțiile care îl activează.
- **Notificările (T4)** — lista notificărilor grupate pe zi, cele care cer o decizie primele, cu legătura canonică și, unde e cazul, acțiunea; o acțiune de decizie din notificare deschide confirmarea ei, nu decide direct. Preferințele permit, pe fiecare tip, notificarea în aplicație, emailul imediat, rezumatul zilnic și notificarea push; tipurile obligatorii stabilite de instituție sunt blocate, cu explicația. Secțiunea „Dispozitive” a preferințelor activează notificările push pe dispozitivul curent și listează dispozitivele abonate, fiecare cu eticheta lui și „Elimină” (§5.2).
- **Căutarea și exportul (T5, T6)** — căutarea globală și exportul orarului în PDF sau Excel, în limba aleasă, cu recurența vizibilă.
- **Stările goale, erorile și pagina inexistentă (T8, T9).**

## 5. Aplicația pe telefon

Telefonul este dispozitivul principal pentru studenți și un dispozitiv frecvent pentru profesori. Consultarea, votul, declararea absențelor și abonarea la calendar sunt disponibile pe orice dispozitiv; editarea orarului rămâne pe ecrane de cel puțin 1024 px, pentru că o grilă zile × ore cu zeci de carduri nu are o formă utilizabilă pe telefon. Ecranele de editare afișează pe telefon un mesaj care trimite spre desktop.

Figura 9.10 arată cele două drumuri tipice pe telefon.

```mermaid
flowchart TD
    subgraph ST["Ioana · studentă"]
        S1(("start")) --> I1["Deschide aplicația pe fila Azi"]
        I1 --> I2["Vede activitățile zilei și data"]
        I2 --> I3{"Anunț de modificare?"}
        I3 -- "da" --> I4["Deschide anunțul,<br/>vede activitatea mutată"] --> I7
        I3 -- "nu" --> I7{"Atinge insigna M1?"}
        I7 -- "da" --> I5["Banda de săptămâni"] --> I8
        I7 -- "nu" --> I8{"Se abonează<br/>la calendar?"}
        I8 -- "da" --> I6["Abonare ICS"] --> F1(("final"))
        I8 -- "nu" --> F1
    end
    subgraph PR["Radu · profesor"]
        S2(("start")) --> R1["Notificare: propunere de mutare<br/>pentru seminarul de joi"]
        R1 --> R2{"Votează din email<br/>sau din aplicație?"}
        R2 -- "email" --> R3["Pagina de confirmare<br/>«Aprob B»"] --> R7
        R2 -- "aplicație" --> R4["Discuția, pe telefon"] --> R7
        R7{"Are o absență<br/>de declarat?"}
        R7 -- "da" --> R5["Declară indisponibil 12–14 nov"] --> R6["Vede cele 3 activități afectate<br/>și confirmă"] --> F2(("final"))
        R7 -- "nu" --> F2
    end
```

*Figura 9.10 — Utilizarea pe telefon: studenta (orarul zilei, modificări, săptămâni) și profesorul (vot, absență).*

Pe telefon, bara de file are patru intrări: pentru student, Azi · Săptămâna · Notificări · Mai multe; pentru profesor, Acasă · Disponibilitate · Notificări · Mai multe; pentru secretariate, Acasă · a doua zonă a rolului · Notificări · Mai multe. Fila activă este lime și își afișează eticheta; filele inactive arată doar iconița, cu eticheta în numele accesibil. Pe telefon, discuția de conflict se împarte în secțiuni (conflict, propuneri, discuție), iar butoanele de decizie stau într-o bară fixă jos. Ținta de performanță este prima afișare utilă a ecranului „Azi” în cel mult 2,5 s pe un telefon mediu, în rețea 4G.

### 5.1 Aplicația instalabilă și orarul fără rețea

Aplicația web este și o aplicație web progresivă (*progressive web app*, PWA): se poate instala pe ecranul principal al telefonului sau pe desktop, se deschide într-o fereastră proprie, fără bara browserului, și pornește din cache, chiar pe o rețea slabă (T-12). Nu există o aplicație separată în magazinele de aplicații: instalarea se face din browser, iar actualizările vin odată cu aplicația web.

Orarul propriu al profesorului (Săptămâna mea) și al studentului (Azi, Săptămâna) rămâne citibil fără rețea (N-11). Aplicația păstrează local ultima versiune primită a orarului, iar când nu are conexiune o afișează marcată vizibil, cu ora ultimei actualizări: „Ești offline. Vezi orarul salvat la 08:12.” Regulile sunt simple:

- **fără rețea nu se scrie nimic**: votul, declararea unei absențe, cererea unei modificări și orice editare cer conexiune; butoanele lor sunt dezactivate, cu explicația;
- ecranele de editare ale secretariatelor trec în mod citire, cu mesaj;
- la revenirea conexiunii, aplicația reîmprospătează singură orarul și scoate marcajul offline.

### 5.2 Notificările push

Pe lângă notificarea din aplicație și email, utilizatorul poate primi **notificări push** pe telefon sau pe desktop, și când aplicația e închisă.

- **Activarea** este explicită: din Notificări → Preferințe → Dispozitive, „Activează notificările pe acest dispozitiv”, sau dintr-o invitație discretă după prima autentificare. Browserul cere apoi permisiunea. Fiecare dispozitiv are propriul abonament și se poate elimina separat din aceeași listă.
- **Ce primește**: implicit, evenimentele care cer atenție imediată (o oră mutată sau anulată, un vot cerut, o discuție escaladată); pe fiecare tip, utilizatorul alege din preferințe dacă vrea și push. O notificare „imediată” pleacă în cel mult un minut de la eveniment (N-11).
- **Ce conține**: doar titlul evenimentului și legătura spre ecranul lui, de exemplu „Ora de luni 10:00 s-a mutat · Deschide orarul”, fără datele personale ale altor persoane. Detaliile se văd în aplicație, după autentificare.
- **Particularitatea iOS**: pe iPhone și iPad, notificările push funcționează doar pentru aplicația instalată pe ecranul principal. Dacă aplicația e deschisă în Safari, secțiunea Dispozitive afișează explicația „Adaugă aplicația pe ecranul principal ca să primești notificări” și pașii de instalare.

## 6. Bilingvismul: română și engleză

Codul, baza de date, API-ul și evenimentele sunt în engleză; interfața este în **română implicit**, cu **engleza ca a doua limbă de la început** (N-07). Engleza nu este o traducere de curtoazie: programele în limba engleză au studenți și profesori care nu vorbesc română. Corespondența dintre termenii de domeniu și denumirile din cod este fixată într-un glosar, iar unii termeni tehnici au în interfață denumiri proprii, mai apropiate de utilizatori.

*Tabelul 9.6 — Termeni tehnici și eticheta lor în interfață.*

| Termen tehnic | În interfață (RO) | În interfață (EN) |
|---------------|-------------------|-------------------|
| versiune de orar și starea ei | Versiunea 4 · în lucru / publicată / înlocuită / renunțată | Version 4 · draft / published / superseded / discarded |
| rulare GA | generare | generation |
| *fitness* | scor | score |
| constrângere hard încălcată / cost soft mare | conflict / atenție | conflict / warning |
| propunerile micro-solverului | variante găsite automat | options found automatically |
| *override* | forță majoră | force majeure |
| *preflight* | verificarea datelor | data check |
| raport de prepublicare | raport înainte de publicare | pre-publication report |
| *what-if* | încearcă fără să salvezi | try without saving |
| *thread* de conflict | discuție | discussion |
| escaladare | trimis la secretariatul general | escalated to the general secretariat |
| ocupare externă | ocupat de altă facultate | taken by another faculty |
| indisponibilitate punctuală | absență | absence |
| serie de întâlniri | activitate | session |
| formație de studiu | formație | section |
| cuplaj | cuplaj | joint course |

Ultima corespondență evită o ambiguitate: în interfață, „serie” înseamnă doar seria de studenți.

Cinci decizii depășesc traducerea textelor:

1. **Limba nu apare în adresă.** Ea se alege, în ordine, din preferința salvată a utilizatorului, din cookie, din limba browserului și din limba implicită a instituției. Schimbarea limbii reîncarcă doar mesajele, nu datele.
2. **Numele urmează limba.** Cu interfața în engleză, disciplinele, programele și facultățile se afișează cu numele englezesc, dacă există, altfel cu cel din plan; sălile și codurile grupelor nu se traduc. Ioana, care are contul în engleză, vede „Thursday / 12 Nov”, „Wk 7 · odd · M1” și numele englezești ale disciplinelor.
3. **Pluralele urmează limba.** Româna are trei forme de plural, cu prepoziția „de” de la 20 în sus („19 conflicte”, „20 de conflicte”); engleza are două. Mesajele folosesc argumente de formatare internațională (ICU), nu concatenări de șiruri.
4. **Timpul este al instituției.** Orele se afișează în fusul orar al universității, nu în cel al dispozitivului: un profesor aflat la o conferință în străinătate vede orele cursurilor de acasă, cu eticheta fusului. Engleza folosește formatul britanic, cu ziua înaintea lunii și ceasul de 24 de ore.
5. **Conținutul generat este structurat.** Mesajele de sistem din discuții, efectele propunerilor, motivele celulelor roșii și notificările se stochează ca tip și parametri și se randează în limba cititorului. Aceeași discuție poate fi citită în română de Andrei și în engleză de un profesor al unui program în engleză.

*Tabelul 9.7 — Formate de dată, oră și număr.*

| Ce | Română | Engleză |
|----|--------|---------|
| Data lungă | joi, 12 noiembrie 2026 | Thursday, 12 November 2026 |
| Data scurtă | 12 nov | 12 Nov |
| Săptămâna didactică | săpt. 7 · impară · M1 | wk 7 · odd · M1 |
| Interval de săptămâni | săpt. 1–7 | wks 1–7 |
| Procent | 97,84 % | 97.84% |
| Relativ | acum 2 ore | 2 hours ago |

Emailurile sunt bilingve la nivel de șablon și se trimit în limba destinatarului. Exporturile PDF și Excel se generează în limba aleasă, cu diacriticele corecte. Cheile de traducere sunt tipizate, deci o cheie lipsă este o eroare de compilare, iar integrarea continuă verifică faptul că fiecare cheie există în ambele limbi. Componentele se testează cu o pseudo-limbă care lungește textele cu 40 %, ca etichetele mai lungi să nu fie trunchiate.

## 7. Accesibilitatea

### 7.1 Ținta

Ținta este conformitatea cu **WCAG 2.2, nivelul AA** [W3C, 2023], pentru toate ecranele, inclusiv pagina de confirmare deschisă din email și emailurile. Accesibilitatea este o cerință de proiectare: componentele proprii au specificația de tastatură și de roluri ARIA înainte de implementare.

*Tabelul 9.8 — Criteriile WCAG 2.2 cu cel mai mare efect asupra proiectării.*

| Criteriu | Nivel | Soluția |
|----------|-------|---------|
| 1.4.1 Utilizarea culorii | A | stările au inel, iconiță și text; celulele hărții de fezabilitate au model de umplere; paritatea și modulul sunt scrise |
| 1.4.3 Contrast minim | AA | textul principal și cel secundar ating cel puțin 4,5:1; textul colorat folosește variantele închise ale culorilor de stare |
| 1.4.11 Contrastul elementelor non-text | AA | inelele și focusul ating cel puțin 3:1; lime nu este niciodată singurul indicator |
| 1.4.13 Conținut la hover sau focus | AA | etichetele explicative se închid cu `Esc`, se pot parcurge cu pointerul și rămân până la închidere |
| 2.1.1 Tastatură | A | mutarea cardurilor și pictarea disponibilității au comenzi de tastatură |
| 2.2.2 Pauză, oprire, ascundere | A | graficul live și animațiile ecranului de generare pot fi puse pe pauză |
| 2.5.7 Mișcări de tragere | AA | fiecare tragere are alternativa „Mută…”, cu un singur pointer |
| 2.5.8 Mărimea țintei | AA | ținte de cel puțin 24 × 24 px; pe telefon, 44 × 44 px |
| 4.1.3 Mesaje de stare | AA | progresul, reverificările și confirmările se anunță în regiuni live, fără mutarea focusului |

### 7.2 Două probleme specifice produsului

**Mutarea prin tragere** se rezolvă prin cele trei moduri echivalente din secțiunea 4.3 (pointer sau deget, tastatură, „Mută…”), cu anunțuri traduse la fiecare etapă:

- la ridicare: „Ai ridicat laboratorul de Pachete software, grupa 632, marți 16:30. Folosește săgețile pentru a alege ținta.”;
- la fiecare celulă: „Joi 13:30. Conflict: profesorul predă la altă facultate în săptămânile 1–14.”;
- la plasare: „Laboratorul a fost mutat marți 15:00, laboratorul 515.”;
- pentru hartă, un rezumat: „14 intervale fezabile, 6 cu atenție, 15 cu conflict. Cel mai bun: luni 11:30.”

**Progresul generării** sosește de până la patru ori pe secundă; anunțarea fiecărui eveniment ar face ecranul inutilizabil cu un cititor de ecran. O regiune live politicoasă anunță doar **schimbările de prag**: prima soluție fără conflicte hard („Prima soluție fără conflicte hard, la generația 120.”), fiecare creștere a scorului cu cel puțin un punct procentual, dar nu mai des de o dată la 15 s, și sfârșitul rulării. Eșecul se anunță imediat. Aceeași regulă de rărire se aplică notificărilor în timp real și mutărilor colegilor din editor.

### 7.3 Alte reguli

- **Contrastul.** Rapoartele de contrast ale perechilor principale de culori sunt calculate cu formula WCAG a luminanței relative, pentru ambele teme. Textul principal trece pragul AAA pe toate suprafețele. Culorile de stare nu se folosesc ca text pe suprafețele deschise, ci ca puncte lângă un text închis; pentru textul colorat există variante mai închise, cu contrast de peste 5:1. Textul terțiar, folosit doar pentru informație redundantă (metadate care repetă o informație disponibilă și altundeva), este o excepție declarată de la criteriul 1.4.3: nu poartă niciodată termene, erori, avertismente sau valori necesare unei decizii, iar modul „contrast ridicat” din preferințe îl aduce peste 4,5:1.
- **Mișcarea redusă.** Preferința sistemului pentru mișcare redusă se respectă global și poate fi forțată din preferințele aplicației; de exemplu, la publicarea reușită fereastra facultății apare direct aprinsă.
- **Structura.** Fiecare propunere dintr-o discuție este un articol cu titlu („Propunerea B”); comutatorul „Aprob” își anunță starea; mesajele noi se anunță într-un jurnal live. Stările acordului și ale ancorării unui cuplaj au text explicit, nu doar culoare.

### 7.4 Verificarea

Verificarea accesibilității are trei niveluri: automat, cu teste de componente și teste de capăt la capăt pe fiecare ecran prioritar (pragul de integrare: zero încălcări grave sau critice); manual, cu o listă de control pe criteriile WCAG la fiecare ecran nou; și cu tehnologii asistive (cititoare de ecran pe desktop și pe telefon) pentru fluxurile cheie. Detaliile sunt în [Testare și evaluare](13-testare-si-evaluare.md).

## 8. Criteriile de acceptanță

### 8.1 Utilizabilitatea

Utilizabilitatea, în sensul de eficacitate, eficiență și satisfacție într-un context de utilizare [ISO, 2018], se măsoară în două feluri. Utilizabilitatea percepută se măsoară cu chestionarul SUS (*System Usability Scale*) [Brooke, 1996], la finalul pilotului. Țintele de proiectare sunt un scor SUS mediu de cel puțin 72 pentru secretariatele de facultate, utilizatorii principali, și de cel puțin 68 pentru profesori. Utilizabilitatea efectivă se măsoară prin sarcini standardizate, cu timpul pe sarcină, rata de succes fără ajutor și numărul de erori.

*Tabelul 9.9 — Sarcinile de evaluare, cu ținta de timp și criteriul de succes.*

| ID | Sarcină | Ținta de timp | Criteriul de succes |
|----|---------|--------------:|---------------------|
| ST-1 | Găsește o sală de cel puțin 120 de locuri, cu proiector și tablă inteligentă, liberă joi 15:00 în săptămâna 9 | ≤ 60 s | sala corectă identificată |
| ST-2 | Mută laboratorul grupei 633 într-un interval fezabil și blochează-l | ≤ 30 s | mutare salvată pe verde, plasare blocată |
| ST-3 | Explică de ce o celulă e roșie | ≤ 15 s | motivul corect (resursă, facultate, săptămâni) |
| ST-4 | Pornește o generare și spune, la final, dacă orarul nou e mai bun decât cel vechi | ≤ 2 min, fără timpul rulării | concluzie corectă din compararea versiunilor |
| ST-5 | Rezolvă un conflict intern din raportul de prepublicare | ≤ 2 min | conflict eliminat, fără conflicte noi |
| ST-6 | Votează o propunere din email | ≤ 45 s | votul înregistrat pentru propunerea cerută |
| ST-7 | Declară o absență de trei zile și verifică activitățile afectate | ≤ 90 s | absență salvată, activitățile numite corect |
| ST-8 | Pe telefon, găsește sala și ora primei activități de mâine | ≤ 20 s | răspuns corect |
| ST-9 | Spune în ce săptămâni are loc o activitate cu insigna `M2-I` | ≤ 20 s | săptămânile 9, 11, 13 |
| ST-10 | Aprobă o cerere de forță majoră, cu notă | ≤ 2 min | forța majoră aprobată pe obiectul corect |

Ținta agregată este o rată de succes fără ajutor de cel puțin 90 % pe sarcinile prioritare (ST-1…ST-8).

### 8.2 Performanța percepută

*Tabelul 9.10 — Țintele de performanță percepută, măsurate în client.*

| Măsură | Țintă |
|--------|-------|
| De la ridicarea cardului la afișarea hărții de fezabilitate | ≤ 400 ms p95 (300 ms pe server și desenarea) |
| De la plasarea cardului la confirmarea salvării | ≤ 500 ms p95; actualizarea optimistă e imediată |
| De la „Vezi propuneri” la afișarea variantelor A, B, C | ≤ 2,5 s p95 |
| Întârzierea unei mutări văzute de un coleg | ≤ 1 s p95 |
| Prima afișare utilă a ecranului „Azi” pe un telefon mediu, în rețea 4G | ≤ 2,5 s |
| Răspunsul la interacțiune (INP) pe ecranele de lucru, p75 | ≤ 200 ms |
| Deplasarea neașteptată a conținutului (CLS), p75 | ≤ 0,1 |
| Încărcarea conținutului principal (LCP) pe ecranele „acasă” și pe editor, p75, 4G simulat | ≤ 2,5 s |
| JavaScript la prima încărcare, pe rută | ≤ 200 KB comprimat (editorul ≤ 350 KB) |
| Cereri de date la prima încărcare a unui ecran-tablou („acasă” la SG, la facultate, la profesor și la student) | 1 |
| Orarul propriu, fără rețea (profesor, student) | ultima versiune primită, cu data actualizării |
| De la o modificare punctuală la notificarea push pe dispozitiv | ≤ 1 min |

Bugetele LCP, INP, CLS și dimensiunea pachetelor JavaScript (N-10) se verifică automat la fiecare cerere de integrare, cu Lighthouse CI pe ecranele „acasă” ale fiecărui rol și pe editor; o depășire oprește integrarea. În producție, valorile reale se colectează în browser și se trimit împreună cu restul telemetriei.

### 8.3 Când este acceptat un ecran

Un ecran prioritar este acceptat când:

1. toate stările comune și stările lui specifice sunt implementate și au teste de componente;
2. fluxul lui trece un test de capăt la capăt pe mediul de preproducție, în română și în engleză;
3. verificarea automată nu raportează încălcări grave sau critice de accesibilitate, iar lista de control manuală WCAG este bifată;
4. toate funcțiile se pot folosi doar de la tastatură, iar mutarea cardurilor are alternativa cu un singur pointer;
5. toate textele au chei în română și în engleză, fără concatenări;
6. comportamentul responsiv este cel specificat, la 390, 768, 1024 și 1440 px;
7. datele vin doar din endpoint-urile documentate, prin clientul generat din specificația API;
8. țintele de performanță care privesc ecranul sunt atinse pe mediul de preproducție, iar bugetele lui de încărcare trec în Lighthouse CI.

Rezultatele măsurate (timpii pe sarcină, ratele de succes, scorul SUS, valorile de performanță) se adaugă în acest capitol după pilot, împreună cu capturile de ecran.
