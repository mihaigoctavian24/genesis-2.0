# 14 · Ghid de utilizare

Capitolul descrie, pentru fiecare rol, cum se folosește GENESIS 2.0 în lucrul de zi cu zi: ce ecrane se deschid, în ce ordine se parcurg pașii unei proceduri, ce mesaje apar și cum se rezolvă. Este organizat pe roluri — secretariatul general, secretariatul de facultate, profesorul, studentul, decanatul și administratorul IT —, după o introducere comună cu noțiunile de bază, interfața și primii pași. Pașii principali ai ciclului unui orar sunt acoperiți în ordinea lor firească: pregătirea datelor, generarea, ajustarea prin drag & drop, conflictele și discuțiile, publicarea, consultarea orarului și exporturile.

Ghidul se adresează utilizatorilor finali. Principiile de interfață și inventarul ecranelor sunt în [09 · Interfața](09-interfata.md); instalarea și operarea tehnică, în [12 · Instalare și operare](12-instalare-si-operare.md); regulile de coordonare dintre facultăți, în [08 · Corelare, conflicte și publicare](08-corelare-conflicte-publicare.md).

> **Stadiu:** interfața este proiectată complet; textele, etichetele butoanelor și mesajele din acest ghid sunt cele specificate. Capturile de ecran se adaugă la implementare, iar valorile care depind de implementare (de exemplu, duratele afișate în mesaje) sunt exemple ilustrative.

## 1. Introducere

### 1.1 Cui se adresează

*Tabelul 1.1 — Rolurile și capitolele ghidului.*

| Rol | Ce face în aplicație | Capitol |
|-----|----------------------|---------|
| Secretariatul general (SG) | administrează calendarul academic, clădirile, sălile și rezervările din afara orarului; decide cererile de forță majoră și discuțiile escaladate; urmărește stadiul tuturor facultăților | §3 |
| Secretariatul facultății (SF) | construiește, ajustează și publică orarul facultății; inițiază sau acceptă cuplaje; participă la discuțiile de conflict | §4 |
| Profesorul | își declară disponibilitatea și absențele, își consultă orarul de la toate facultățile, votează propuneri, cere modificări | §5 |
| Studentul | consultă orarul grupei pe telefon sau în calendarul personal și află de modificări | §6 |
| Decanatul | urmărește orarul și discuțiile facultății, vede jurnalul ei de audit și, dacă instituția o cere, aprobă forța majoră | §7 |
| Administratorul IT | instalează și configurează platforma, gestionează utilizatorii și rolurile, monitorizează sistemul | §8 |

Un utilizator poate avea mai multe roluri (de exemplu, un profesor care lucrează și în secretariatul facultății); în acest caz, capitolele tuturor rolurilor lui sunt relevante.

### 1.2 Convenții

- Textele afișate de aplicație — butoane, titluri, mesaje — se dau între ghilimele românești: „Publică orarul ›”. Semnul „›” face parte din eticheta acțiunii principale a ecranului.
- Tastele se scriu în `cod`: `Ctrl+K`, `Esc`. Pe macOS, `Ctrl` se înlocuiește cu `⌘`.
- Exemplele folosesc personajele fictive din [01 · Prezentare](01-prezentare.md#42-personajele) și facultățile Universității Româno-Americane, notate cu codurile lor (IM — Informatică Managerială, MM — Management-Marketing, AI — Afaceri Internaționale, FC — Finanțe și Contabilitate); grupele au coduri numerice (621, 632, 322).
- Interfața se adresează utilizatorului la persoana a II-a („Ai completat…”); ghidul descrie pașii impersonal.
- Fiecare capitol de rol se încheie cu un tabel „Ce se face dacă…”, cu situațiile și mesajele cele mai frecvente.

### 1.3 Noțiunile de bază

Interfața folosește câțiva termeni mai simpli decât cei din documentația tehnică. Tabelul 1.2 îi explică; corespondența cu termenii tehnici e în [glosarul din 01](01-prezentare.md#7-glosarul-termenilor-cheie).

*Tabelul 1.2 — Noțiunile de bază, așa cum apar în interfață.*

| Termen | Ce înseamnă |
|--------|-------------|
| Activitate | O întâlnire care se repetă: aceeași zi, aceeași oră, aceeași sală, într-o mulțime de săptămâni (de exemplu, seminarul grupei 322, marțea la 11:30, în săptămânile impare). Activitatea este unitatea pe care o mută generarea și pe care o mută secretariatul în editor. |
| Ocurență | O întâlnire concretă a unei activități, la o dată anume. Reprogramările punctuale mută o ocurență, nu toată activitatea. |
| Formație | Grupul de studenți care participă împreună la o componentă (seria la curs, grupa la seminar), cu profesorul ei. |
| Serie | Un nivel din ierarhia studenților: an → serie → grupă → semigrupă. În interfață, „serie” înseamnă doar atât. |
| Săptămână didactică | Săptămână de cursuri numerotată în semestru (1–14); vacanțele nu se numără. |
| Paritate | Săptămână impară sau pară, după numărul săptămânii didactice. Săptămâna 8, prima din modulul 2, este pară. |
| Modul | Perioadă de predare de 7 săptămâni: `M1` (săptămânile 1–7) și `M2` (8–14), la programele organizate pe module. |
| Banda de săptămâni | Reprezentarea vizuală a săptămânilor în care are loc o activitate: ■ are loc, □ nu are loc. |
| Insignă de recurență | Rezumatul benzii, în câteva caractere, afișat pe fiecare activitate (Tabelul 1.3). |
| Cuplaj | Disciplină inițiată de o facultate și urmată și de grupe de la alte facultăți; facultatea inițiatoare planifică formațiile comune. |
| Forță majoră | Excepție aprobată formal de la o regulă obligatorie (de exemplu, o grupă cu două activități suprapuse), când nu există altă variantă. Activitățile vizate primesc insigna „FM”. |
| Discuție | Spațiul dedicat unui conflict, cu participanții, propunerile A/B/C, voturile și rezultatul (în documentația tehnică: *thread* de conflict). |
| Propunere | O variantă de rezolvare a unui conflict, verificată de aplicație înainte de vot. |
| Versiune în lucru | Varianta orarului la care se lucrează („Versiunea 4 · în lucru”). Orarul publicat nu se modifică direct: din el se creează o versiune nouă, în lucru. |
| Generare | Calculul automat al unui orar complet, numerotat („Generarea #18”). Rezultatul este o versiune nouă, în lucru. |
| Scor | Calitatea unui orar fără conflicte, în procente („Scor 96,2 %”); conflictele se afișează separat („0 conflicte”). |
| Variante găsite automat | Mutările pe care aplicația le caută singură pentru o activitate sau un conflict. |
| Încearcă fără să salvezi | Panoul editorului în care se încearcă mai multe mutări și se vede efectul lor înainte de salvare. |
| Plasare blocată | Activitate fixată manual (iconița lacăt), pe care generarea nu o mai mută. |
| Verificarea datelor | Diagnosticul de fezabilitate rulat înainte de generare. |
| Intervale posibile | Harta afișată când se ridică o activitate în editor: verde, galben, roșu. |
| Ocupat de altă facultate | Sală, profesor sau grupă ocupate deja de orarul publicat al altei facultăți, de un cuplaj ancorat sau cu plasarea trimisă, ori de o rezervare a secretariatului general. |

### 1.4 Insignele de recurență

Insigna de pe fiecare activitate spune în ce săptămâni are loc. Când cursorul stă pe insignă (sau insigna e atinsă, pe telefon), aplicația deschide banda completă.

*Tabelul 1.3 — Insignele de recurență (semestru standard de 14 săptămâni).*

| Insignă (RO / EN) | Când are loc activitatea | Banda de săptămâni |
|-------------------|--------------------------|--------------------|
| `S` / `W` | săptămânal, în săptămânile 1–14 | `■■■■■■■■■■■■■■` |
| `I` / `O` | la două săptămâni, în săptămânile impare | `■□■□■□■□■□■□■□` |
| `P` / `E` | la două săptămâni, în săptămânile pare | `□■□■□■□■□■□■□■` |
| `M1` | săptămânal, doar în modulul 1 (săptămânile 1–7) | `■■■■■■■│□□□□□□□` |
| `M2` | săptămânal, doar în modulul 2 (săptămânile 8–14) | `□□□□□□□│■■■■■■■` |
| `M2-I` / `M2-O` | în modulul 2, doar în săptămânile impare (9, 11, 13) | `□□□□□□□│□■□■□■□` |
| `M1 ×2` | a doua întâlnire din aceeași săptămână a aceleiași formații, în modulul 1 | `■■■■■■■│□□□□□□□` |
| iconița de reprogramare + `7` | o singură dată, în săptămâna 7 (reprogramare punctuală) | `□□□□□□■□□□□□□□` |
| `C·10` | tipar personalizat, în 10 săptămâni (aici 1–10) | `■■■■■■■■■■□□□□` |

Linia verticală „│” desparte modulele. În bandă, săptămâna curentă e subliniată, iar zilele libere sunt marcate. Două activități în același interval, una cu `I` și cealaltă cu `P`, nu sunt în conflict: nu se întâlnesc niciodată.

### 1.5 Interfața pe scurt

Pe calculator, aplicația are trei zone fixe:

- **bara laterală îngustă** din stânga: sigla, zonele rolului, notificările și avatarul;
- **panoul de proiect**: semestrul și faza curentă, facultatea, filtrele și lista de lucru a ecranului;
- **zona principală**, cu bara de context sus (titlul, versiunea, colegii conectați, acțiunea principală).

Fiecare ecran „acasă” începe cu cardul „ce are nevoie de tine”, apoi cu stadiul general. Câteva elemente sunt comune tuturor ecranelor:

- **căutarea globală** (`Ctrl+K`) găsește săli, profesori, discipline, grupe și discuții, doar dintre cele la care utilizatorul are acces;
- **notificările** se deschid din bara laterală, cu numărul celor necitite;
- **comutatorul de rol**, din meniul avatarului, apare la utilizatorii cu mai multe roluri; rolul activ stabilește bara laterală și ecranul „acasă”;
- **limba** (română sau engleză) se alege din preferințe și rămâne a contului; cu interfața în engleză, disciplinele, programele și facultățile apar cu numele englezesc, dacă au unul.

Pe telefon, bara de jos are patru file: **Acasă**, a doua zonă a rolului, **Notificări** și **Mai multe** (un sertar cu celelalte zone, profilul, preferințele, limba și abonarea la calendar). Editarea orarului, a măștilor și a disponibilității în modul secretariat cere un ecran de cel puțin 1024 px lățime; pe ecrane mai înguste, aceste ecrane sunt doar pentru citire: „Editarea orarului e disponibilă pe un ecran mai lat (cel puțin 1024 px).”

Toate orele se afișează în fusul orar al instituției. Dacă dispozitivul are alt fus orar, ora poartă eticheta „ora României”.

> **Captură de adăugat la implementare:** shell-ul aplicației, pe calculator și pe telefon.

### 1.6 Fazele semestrului

Planificarea unui semestru urmează șase faze, configurate de secretariatul general. Faza curentă apare în panoul de proiect, lângă semestru.

```mermaid
flowchart LR
    P0["Faza 0 · SG<br/>calendar, săli,<br/>rezervări fixe"]
    P1["Faza 1 · facultățile<br/>date, profesori,<br/>restricții, disponibilități"]
    P2["Faza 2 · cuplaje<br/>acceptare și ancorare"]
    P3["Faza 3 · generare<br/>în paralel, ajustări<br/>în editor"]
    P4["Faza 4 · publicare<br/>verificare între facultăți,<br/>discuții"]
    P5["Faza 5 · exploatare<br/>absențe, reprogramări,<br/>republicări"]
    P0 --> P1 --> P2 --> P3 --> P4 --> P5
```

*Figura 1.1 — Fazele de planificare ale unui semestru și activitatea principală din fiecare.*

Fazele nu sunt bariere stricte: verificarea datelor sau o generare de probă se pot rula și în faza 1. Ele stabilesc însă ce vede o generare: în faza 3, ocuparea externă cuprinde cuplajele ancorate în faza 2 (și plasările de cuplaj deja trimise, încă de confirmat) și orarele deja publicate ale altor facultăți.

## 2. Primii pași (toate rolurile)

### 2.1 Invitația și prima autentificare

Autentificarea se face cu emailul instituțional: cu parolă sau, ca variantă, cu un cod de 6 cifre primit pe email. Se acceptă doar adresele de pe domeniile universității (la universitatea pilot, `@rau.ro` pentru personal și `@stud.rau.ro` pentru studenți).

Personalul (secretariate, decanate, profesori, administratori) intră doar pe baza unei invitații trimise de secretariatul general sau de administrator; profesorii pot fi invitați și de secretariatul facultății lor.

1. Se deschide emailul „Ai fost invitat în GENESIS” și se apasă legătura din el. Pagina de invitație afișează instituția, rolul și facultatea.
2. Se apasă „Intră în GENESIS”. În fereastra de autentificare se introduce adresa instituțională din invitație, apoi parola aleasă sau codul primit pe email.
3. Aplicația leagă contul de profilul existent. Pentru un profesor, profilul arată afilierile (de exemplu, „IM titular · FC și AI asociat”).
4. Aplicația deschide ecranul „acasă” al rolului.

Studenții nu au nevoie de invitație: își creează singuri contul, cu adresa de student (§6). Dacă universitatea folosește și autentificarea unică (SSO) cu directorul ei, pe ecranul de autentificare apare și butonul acesteia.

### 2.2 Sesiunea

- Sesiunea rămâne deschisă cel mult 7 zile și se închide după 12 ore de inactivitate. Pe un calculator partajat, deconectarea se face din meniul avatarului; „Deconectează-mă peste tot” închide sesiunile de pe toate dispozitivele.
- Dacă sesiunea expiră în timpul lucrului, un dialog cere reautentificarea și păstrează starea ecranului: „Sesiunea a expirat. Autentifică-te din nou; nu pierzi nimic.”
- Conturile de administrator și de secretariat general cer obligatoriu un al doilea factor (o aplicație de autentificare cu coduri temporare), înrolat la prima autentificare prin scanarea unui cod QR.

### 2.3 Notificările și preferințele

Ecranul de notificări grupează notificările pe zile, cu tipul, rezumatul și legătura spre obiectul lor; „Marchează tot ca citit” le golește. În preferințe se alege, pentru fiecare tip de notificare, canalul: în aplicație, email imediat, rezumat zilnic și, pe dispozitivele abonate, notificare push (§2.4). Unele tipuri sunt obligatorii prin decizia instituției — de exemplu, cererile de vot pentru participanții obligatorii — și apar blocate, cu explicația. Tot din preferințe se descarcă datele personale („Descarcă datele mele”, §9).

### 2.4 Aplicația pe telefon, orarul offline și notificările push

**Instalarea aplicației.** GENESIS nu se descarcă din magazinele de aplicații: se instalează direct din browser, după autentificare.

- Pe Android (Chrome): meniul browserului → „Instalează aplicația” (sau „Adaugă pe ecranul de pornire”).
- Pe iPhone și iPad (Safari): butonul Partajează → „Adaugă pe ecranul principal” → „Adaugă”.
- Pe calculator (Chrome, Edge): iconița de instalare din bara de adrese.

Aplicația instalată apare cu iconița ei pe ecranul principal, se deschide fără bara browserului și se actualizează singură odată cu versiunea web.

**Orarul fără rețea.** Profesorii și studenții își pot citi orarul propriu și fără conexiune: aplicația păstrează ultima versiune primită. În acest caz, sus apare marcajul „Ești offline. Vezi orarul salvat la 08:12.”, cu ora ultimei actualizări. Fără rețea nu se poate modifica nimic — votul, declararea unei absențe sau editarea așteaptă revenirea conexiunii —, iar la revenire orarul se reîmprospătează singur.

**Notificările push.** Ca să afle imediat de o oră mutată sau anulată, chiar cu aplicația închisă, utilizatorul activează notificările push pe fiecare dispozitiv:

1. Se deschide Notificări → Preferințe → secțiunea Dispozitive.
2. Se apasă „Activează notificările pe acest dispozitiv” și se acceptă permisiunea cerută de browser.
3. Dispozitivul apare în listă, cu eticheta lui (de exemplu „iPhone · Safari”); „Elimină” îl dezabonează, fără să le afecteze pe celelalte.

Pe iPhone și iPad, notificările push funcționează doar după instalarea aplicației pe ecranul principal: activarea se face din aplicația instalată, nu din Safari. Până atunci, secțiunea Dispozitive afișează „Adaugă aplicația pe ecranul principal ca să primești notificări”. Notificarea conține doar titlul și legătura, de exemplu „Ora de luni 10:00 s-a mutat · Deschide orarul”; detaliile se văd după deschiderea aplicației. Tipurile de notificare primite și pe push se aleg în aceeași matrice de preferințe.

### 2.5 Ce se face dacă…

*Tabelul 2.1 — Mesajele frecvente la autentificare și pe toate ecranele.*

| Mesaj | Cauza | Ce se face |
|-------|-------|------------|
| „Contul tău nu are încă acces la GENESIS. Cere o invitație secretariatului.” | Nu există o invitație validă pentru adresa de personal folosită. | Se verifică autentificarea cu adresa instituțională din invitație; altfel se cere o invitație. |
| „Nu ai acces la orarul acestei facultăți. Accesul îl acordă secretariatul general.” | Pagina aparține unui rol sau unei facultăți pe care utilizatorul nu le are. | Se cere rolul; schimbarea are efect imediat, fără reautentificare. |
| „Pagina nu mai e aici.” | Adresa e greșită sau resursa nu există ori nu e accesibilă. | „Înapoi la orar ›” sau căutarea globală. |
| „Nu am putut încărca sălile. Reîncearcă.” | Eroare temporară de rețea sau de server. | „Reîncearcă”. Datele vechi rămân vizibile, marcate „neactualizate”; dacă eroarea persistă, se transmite administratorului codul afișat sub mesaj. |
| „Prea multe cereri într-un timp scurt. Reîncearcă în 10 secunde.” | Limita de cereri pentru o operație a fost depășită. | Se așteaptă intervalul indicat. |
| „Conexiunea în timp real s-a întrerupt. Reîncercăm…” | Legătura de actualizări instantanee s-a pierdut. | Nimic: lucrul continuă, iar aplicația reîncearcă singură. |
| „Ești offline. Vezi orarul salvat la 08:12.” | Dispozitivul nu are rețea. | Orarul afișat e ultima versiune salvată; editarea e suspendată până la revenirea rețelei. |

## 3. Secretariatul general

Zonele din bara laterală sunt, în ordine: Centru de comandă, Semestru, Săli & rezervări, Forță majoră, Escaladări, Arhivă, Rapoarte (inclusiv jurnalul de audit). Rotița din josul barei laterale deschide Setările, cu preferințele și „Utilizatori și roluri”.

### 3.1 Centrul de comandă

Ecranul „acasă” arată clădirea universității, cu câte o fereastră pentru fiecare facultate: aprinsă înseamnă orar publicat, stinsă înseamnă orar în lucru, blocată înseamnă că facultatea nu are încă orar în semestru. Aceleași informații apar, ca text, în plăcile de dedesubt: escaladările care așteaptă decizia, generările în curs, cererile de forță majoră, cuplajele neancorate după termen, ocuparea sălilor și faza curentă. Exemplu: „4 discuții așteaptă decizia ta; cea mai veche a depășit termenul cu 28 h.” Dacă semestrul nu a fost configurat, ecranul oferă „Configurează semestrul ›”.

> **Captură de adăugat la implementare:** Centrul de comandă și tabloul de bord al semestrului.

### 3.2 Configurarea anului universitar și a semestrului

Configurarea se face de regulă cu 6–8 săptămâni înaintea semestrului, din zona Semestru.

1. Se creează anul universitar (de exemplu, „2026–2027”), cu ambele semestre: datele de început și de sfârșit și vacanțele (de exemplu, Sem. I: 28 septembrie 2026 – 23 ianuarie 2027, cu vacanța de iarnă 21 decembrie – 10 ianuarie). Structura se poate copia din anul precedent.
2. Aplicația propune cele 14 săptămâni didactice, din luni în luni, sărind peste vacanțe. Lista se verifică; la nevoie, se ajustează începutul unei săptămâni. Fiecare săptămână își arată paritatea și modulul („pară”, „M2”).
3. Se verifică perioadele de predare generate implicit: `FULL` (1–14), `M1` (1–7), `M2` (8–14). Pentru un program intensiv se adaugă o perioadă suplimentară (de exemplu, săptămânile 1–10).
4. Zilele libere legale vin automat; cele care nu se aplică se pot ignora, iar zilele proprii ale universității se adaugă de mână, pentru toată universitatea sau doar pentru o facultate.
5. Se stabilesc datele fazelor 0–5; aplicația verifică ordinea lor.
6. Se deschide semestrul pentru planificare. Secretariatele facultăților primesc o notificare cu calendarul fazelor. La data de început, semestrul trece singur din planificare în predare.

Structura semestrului (săptămânile, perioadele de predare) rămâne editabilă până la prima publicare a unui orar în semestru; după aceea, doar zilele libere și datele fazelor se mai pot modifica.

**Zi liberă adăugată după publicare.** Aplicația cere confirmare și arată efectul: „8 ocurențe publicate cad pe 1 decembrie. Vom deschide discuții cu propuneri de recuperare.” După confirmare, pentru fiecare activitate afectată se deschide automat o discuție cu propuneri de recuperare.

### 3.3 Sălile și dotările

Registrul sălilor (Săli & rezervări) este sursa unică pentru toate sălile universității.

**Importul inițial.**

1. Se descarcă șablonul și se completează: clădire, număr, etaj, capacitate, tip, dotări.
2. Se încarcă fișierul. Previzualizarea arată erorile pe rând, cu numărul rândului, coloana și valoarea (de exemplu, „capacitate lipsă la 3107”, „dotare necunoscută: «tablă smart»”).
3. Se corectează fișierul sau se adaugă dotarea nouă în catalog, apoi se confirmă importul. Confirmarea e posibilă doar fără erori blocante; avertismentele se pot accepta.

**Editarea unei săli.** Panoul lateral al sălii permite stabilirea facultății cu prioritate, a politicii de rezervare — `open` (deschisă tuturor), `priority` (facultatea cu prioritate are întâietate), `restricted` (acces restrâns) — și marcarea ca sală divizibilă (un amfiteatru cu perete mobil: întreg și două jumătăți). Capacitatea este un număr întreg pozitiv, iar numărul sălii e unic în clădire. O sală nouă se poate adăuga și din asistentul (*wizard*) de creare: identificare, tip și locuri, dotări, disponibilitate, rezumat.

**Renovarea și dezactivarea.** O sală în renovare se marchează printr-o rezervare de tip mentenanță pe perioada lucrărilor (§3.4); generările ulterioare o văd ocupată. Dezactivarea unei săli cu ocurențe publicate e blocată, cu explicația; activitățile se mută întâi, prin discuțiile deschise de aplicație cu facultățile implicate.

### 3.4 Căutarea unei săli și rezervările

**Căutarea.** Bara de filtre a registrului permite alegerea capacității minime, a clădirii, a etajului, a tipului de sală, a dotărilor și, opțional, a disponibilității („liberă la…”: zi, oră, săptămână didactică). Exemplu: capacitate ≥ 120, proiector și tablă inteligentă, etaj ≤ 2, liberă joi 15:00–16:20 în săptămâna 9. Lista e ordonată după potrivirea capacității. Deschiderea unei săli arată harta de ocupare a săptămânii: blocurile colorate sunt activitățile facultăților, cele hașurate sunt rezervările secretariatului general. Fără rezultate, aplicația sugerează ce criteriu să fie relaxat („Fără «tablă inteligentă» ar fi 3 săli”).

**Rezervarea.**

1. Din harta de ocupare se selectează intervalul: o singură dată sau recurent (de exemplu, „în fiecare vineri 16:00–18:00, săpt. 3–9”, cu banda de săptămâni editabilă).
2. Se alege tipul (eveniment, examen, mentenanță) și starea: confirmată sau provizorie. O rezervare provizorie cere o dată de expirare.
3. Se confirmă. Dacă intervalul e liber, rezervarea devine imediat ocupare pentru toate facultățile; nicio generare și nicio publicare nu o mai pot suprapune.

Dacă intervalul acoperă activități deja publicate, rezervarea nu se face „în forță”. Aplicația afișează „Intervalul acoperă 6 ocurențe publicate la 2 facultăți. Deschidem o discuție cu ele și propunem săli alternative.” și deschide discuția. Proprietarul ei este facultatea care se mută; secretariatul general este aprobator: nu votează mutările, ci decide dacă discuția se escaladează. Cât durează discuția, părțile libere ale intervalului se țin provizoriu pe numele rezervării; rezervarea devine definitivă când discuția se rezolvă și se eliberează dacă e retrasă.

**Cererile facultăților.** Secretariatele facultăților nu scriu direct în registru, ci trimit cereri de rezervare (§4.13). Cererile apar în fila „Cereri” a registrului, ordonate după data cerută, cu facultatea solicitantă și conflictele estimate. Formularul de rezervare vine precompletat: se confirmă sau se respinge cererea, cu motiv obligatoriu, în care se poate sugera alt interval sau altă sală.

### 3.5 Aprobarea forței majore

Cererile de forță majoră vin de la secretariatele facultăților, dintr-o discuție sau din verificarea datelor, și ajung în zona Forță majoră. Se pot cere doar pentru două situații: o grupă cu două activități suprapuse (tipic, un cuplaj față de o disciplină proprie) și o sală sub capacitate pentru o audiență cuplată. Un profesor în două locuri sau două activități în aceeași sală nu se pot aproba și nici nu ajung în coadă.

1. Se deschide notificarea sau coada. Cererea arată perechea de activități (sau, dacă vizează o propunere a discuției, propunerea și conflictul creat de ea), săptămânile afectate pe bandă, grupele, motivarea și variantele încercate de aplicație, fiecare cu motivul eșecului.
2. Se citesc variantele încercate și, la nevoie, discuția de origine.
3. Se decide:
   - **aprobare**, cu o notă opțională, care apare pe insigna din orar. Dialogul repetă obiectul: „Aprobi suprapunerea pentru grupa 322, marți 11:30, săptămânile 9, 11 și 13? Cardurile vor primi insigna «forță majoră».” Dacă cererea vizează o propunere, propunerea se aplică în același pas. Discuția se închide ca rezolvată, iar părțile sunt notificate;
   - **respingere și cerere de variante noi**, cu mesaj obligatoriu. Discuția revine la vot; locul ținut pentru o propunere se eliberează.
4. Focusul trece la cererea următoare.

Dacă instituția cere și aprobarea decanatului, cererea ajunge simultan la secretariatul general și la decanatul fiecărei facultăți ale cărei grupe suportă excepția. Oricine poate decide primul; blocul „Aprobări” arată deciziile primite și pe cele care lipsesc, iar filtrul „Așteaptă decizia mea” le arată doar pe cele care așteaptă decizia utilizatorului. Forța majoră devine activă după ultima aprobare cerută; respingerea oricărui aprobator închide cererea. O forță majoră aprobată se poate **revoca** ulterior, din aceeași coadă; conflictul se redeschide atunci ca discuție.

Rar, o cerere pe o propunere nu se mai poate aplica la aprobare, pentru că între timp s-a schimbat ceva (o sală scoasă din uz, o indisponibilitate nouă a profesorului). Atunci aplicația o respinge automat, cu motivul, eliberează locul ținut și readuce discuția la vot; nu e nevoie de altă acțiune.

### 3.6 Discuțiile escaladate

O discuție se escaladează automat la secretariatul general când depășește termenul fără o propunere aprobată de toți participanții obligatorii. Termenele implicite sunt de 3 zile lucrătoare în perioada de planificare și de 24 de ore pentru reprogramările care afectează săptămâna următoare.

1. Se deschide zona Escaladări. Lista e ordonată după termen și după impact (câți studenți, câte săptămâni).
2. Se citesc mesajele, propunerile și voturile.
3. Se alege propunerea aplicată în numele părților, cu motivare, sau se cer variante noi. Secretariatul general nu depune el cereri de forță majoră: dacă singura variantă e o suprapunere de grupă, o cere facultatea implicată, iar secretariatul general o decide în coadă (§3.5).
4. Aplicația reverifică propunerea și o aplică dintr-odată, inclusiv în orarul altei facultăți, apoi notifică participanții. Operația intră în jurnalul de audit.

Dacă propunerea a devenit între timp invalidă, aplicația o marchează („B nu mai e validă: amfiteatrul A1 a fost rezervat între timp. Alegeți altă variantă.”), iar discuția rămâne escaladată. Dacă conflictul a dispărut în urma altei modificări, discuția se anulează singură.

### 3.7 Urmărirea planificării și publicarea parțială

Tabloul de bord al semestrului arată fazele, cu faza curentă marcată, și un tabel pe facultăți: faza, ultima generare (stare și scor), conflictele interne, discuțiile deschise cu alte facultăți, cuplajele neancorate și data publicării. Harta de ocupare a sălilor (zile × ore) arată sălile supraaglomerate; fiecare celulă are valoarea numerică, iar „Vezi ca tabel” o afișează ca tabel.

- **Memento.** „Trimite memento” trimite facultăților alese un email de reamintire a fazei, cu motivul scris de secretariatul general (de exemplu, cuplajele încă neacceptate după termenul fazei 2).
- **Publicarea parțială.** Când se apropie începutul semestrului și o facultate are conflicte nerezolvate, secretariatul general îi poate permite să publice orarul fără activitățile în conflict. Dialogul listează activitățile excluse și efectul lor („3 activități vor apărea «în rezolvare»; 110 studenți nu le vor vedea în orar până se rezolvă”) și cere o motivare de cel puțin 20 de caractere, care intră în jurnalul de audit. Publicarea o face apoi secretariatul facultății.

### 3.8 Utilizatorii și rolurile

Din Setări → „Utilizatori și roluri”, secretariatul general invită utilizatori (individual sau în bloc, dintr-un fișier CSV cu email, rol și facultate) și acordă sau retrage rolurile de secretariat de facultate, decanat, profesor și student. Rolurile de administrator și de secretariat general le acordă doar administratorul, iar nimeni nu își modifică propriile roluri. Schimbările au efect imediat.

### 3.9 Închiderea și arhivarea semestrului

1. Se exportă rapoartele semestrului, din Rapoarte sau direct din dialogul de arhivare: ocuparea sălilor, forțele majore aprobate (cine, ce, de ce) și „Reprogramări” (orele mutate sau anulate, cu recuperarea lor).
2. Se anunță administratorul IT, care face un backup dedicat al semestrului înainte de arhivare.
3. Se apasă „Arhivează Sem. I”. Dialogul arată ce e încă deschis (discuții, generări, cereri de forță majoră). La confirmare, totul se închide ca „expirat”, cu un mesaj de sistem în fiecare discuție; cererile de forță majoră nedecise se resping automat, iar solicitanții sunt anunțați. Orarele devin doar pentru citire, jurnalul de audit se păstrează, iar mesajele din discuții se anonimizează după politica de retenție.
4. După arhivarea semestrului I se poate crea anul universitar următor, cu structura copiată.

Arhivarea este definitivă și nu se anulează din aplicație. Un semestru arhivat din greșeală se reface doar prin restaurarea backupului dedicat, de către administrator.

### 3.10 Ce se face dacă…

*Tabelul 3.1 — Situații frecvente pentru secretariatul general.*

| Situație sau mesaj | Ce se face |
|--------------------|------------|
| Dezactivarea unei săli e refuzată | Sala are ocurențe publicate. Se mută prin discuțiile deschise de aplicație; pentru o lucrare temporară se folosește o rezervare de mentenanță. |
| Rezervarea deschide o discuție în loc să se confirme | Intervalul acoperă activități publicate. Se urmărește discuția: propunerile mută activitățile în alte săli, de preferință la aceeași oră și în aceeași clădire. |
| Cererea de forță majoră a fost decisă între timp | Alt membru al secretariatului general a decis primul; aplicația afișează decizia și autorul ei. |
| Cererea apare „respinsă automat” după aprobare | Propunerea vizată nu se mai putea aplica. Locul ținut s-a eliberat, iar discuția a revenit la vot. |
| O facultate apare blocată pe tabloul de bord | Facultatea nu are orar în semestru sau nu și-a încărcat datele; se contactează secretariatul ei. |
| Fazele nu se pot salva | Datele fazelor nu sunt în ordine; se corectează data semnalată. |
| „3 rânduri au erori. Corectează-le sau exclude-le din import.” | Se corectează rândurile în fișier sau se exclud, apoi se reia importul. |

## 4. Secretariatul facultății

Zonele din bara laterală sunt, în ordine: Atelier, Editor orar, Generări, Versiuni, Conflicte, Cuplaje, Date, Jurnal de audit (doar pentru facultatea proprie). Figura 4.1 arată drumul complet al unui orar de facultate.

```mermaid
flowchart TD
    S(("Start")) --> D["Încărcarea datelor<br/>(§4.2)"]
    D --> O["Ofertele și recurența<br/>(§4.3)"]
    O --> C["Cuplajele<br/>(§4.4)"]
    C --> R["Restricțiile și disponibilitățile<br/>(§4.5)"]
    R --> V["Verifică datele<br/>(§4.6)"]
    V --> B{"Probleme blocante?"}
    B -- da --> K["Corectarea datelor<br/>sau cererea de forță majoră"]
    K --> V
    B -- nu --> G["Generează orarul<br/>(§4.7)"]
    G --> E["Compararea versiunilor<br/>și ajustarea în editor (§4.8)"]
    E --> P["Publică orarul<br/>(§4.9)"]
    P --> X{"Conflicte cu<br/>alte facultăți?"}
    X -- da --> T["Discuțiile de conflict<br/>(§4.10)"]
    T --> P
    X -- nu --> F(("Orar publicat"))
```

*Figura 4.1 — Procedura de construire a orarului unei facultăți, de la date la publicare.*

### 4.1 Atelierul și podul cuplajelor

Ecranul „acasă” al secretariatului, Atelierul, arată stadiul orarului: generarea în curs (cu procentul și generația), conflictele de rezolvat, versiunea în lucru (scor, conflicte), cuplajele trimise, primite și de confirmat, rezultatul ultimei verificări a datelor și faza semestrului. Acțiunea principală duce în editor. Pentru o facultate nouă, conținutul principal este lista de pași a încărcării datelor.

La o facultate care primește mai multe cuplaje decât inițiază, ecranul „acasă” devine **Podul cuplajelor**, care pune în față cererile de cuplaj și ancorările de confirmat. Ecranul preferat se poate fixa din preferințe.

> **Captură de adăugat la implementare:** Atelierul, Podul cuplajelor, încărcarea datelor, ofertele și măștile.

### 4.2 Pregătirea datelor

Ecranul de încărcare a datelor are șase pași, fiecare cu starea lui (gata, incomplet, lipsă) și cu legătura spre ecranul de lucru:

1. **Programele.** Se verifică programele de studii și se alege grila orară a fiecăruia (de exemplu, licență cu frecvență: 08:30–19:20, ședințe de 80 de minute; master: 16:30–20:50; frecvență redusă: sâmbăta și duminica, 09:00–17:50).
2. **Grupele.** Se definește arborele an → serie → grupă → semigrupă, cu numărul de studenți pe ultimul nivel.
3. **Planurile de învățământ.** Se importă din Excel: disciplină, an, semestru, ore de curs, seminar, laborator și proiect, credite ECTS.
4. **Profesorii.** Se leagă de facultate profesorii existenți în universitate (titular sau asociat) și se invită cei noi. Secretariatul facultății poate invita doar profesori, în propria facultate. Un profesor care există deja la altă facultate e găsit după email și nu se dublează.
5. **Disponibilitățile** și 6. **restricțiile** — §4.5.

**Importul unui fișier** urmează aceiași pași pentru orice șablon:

1. Se descarcă șablonul aplicației și se completează. Datele din fișierele anilor trecuți se copiază în șablon; aplicația le transformă în programe, discipline și profesori, cu un raport de corespondență.
2. Se încarcă fișierul (cel mult 10 MB). Importul rulează în fundal, cu progresul pe ecran.
3. Se citește previzualizarea, cu erorile pe rând: „Rândul 14, coloana «ore S»: «2,5» nu e un număr întreg de ședințe”.
4. Se corectează sau se exclud rândurile greșite. Confirmarea e posibilă doar fără erori blocante.

### 4.3 Ofertele și recurența

Ofertele sunt disciplinele predate efectiv în semestrul curent. Pe ecranul Oferte și măști:

1. Se generează ofertele din plan („toate disciplinele din sem. I”). La programele modulare, aplicația stabilește automat perioada `M1` sau `M2`.
2. Pentru fiecare componentă se citește recurența derivată, în cuvinte și cu insigna ei: „Curs, 7 ședințe pe 14 săptămâni → la două săptămâni”; „Seminar, 14 ședințe pe M1 → de două ori pe săptămână”.
3. Recurența se confirmă sau se schimbă în editorul de măști: pătrățelele benzii se apasă ca să activeze sau să dezactiveze săptămâni, sau se folosesc presetările (`S`, `I`, `P`, `M1`, `M2`, „primele 10 săptămâni”). Sub bandă apare numărul de ședințe rezultat, comparat cu planul. Se poate fixa paritatea unui curs sau transforma o componentă într-un bloc (de exemplu, 4 ore la două săptămâni).
4. Componentele cu recurență ambiguă (de exemplu, 10 ședințe în 14 săptămâni) poartă eticheta „alege tiparul”, cu o mască propusă (săptămânile 1, 2, 4, 5, 7, 8, 10, 11, 13, 14), care se confirmă sau se înlocuiește.
5. Se alocă profesorii pe formații: titularul la curs, asistenții pe grupe la seminar.
6. Pentru două semigrupe care alternează la laborator, se adaugă regula de alternare.

Avertismentul „Masca are 6 săptămâni; planul cere 7 ședințe.” semnalează o nepotrivire între bandă și plan. O mască nu poate ieși din perioada de predare a componentei.

### 4.4 Cuplajele: inițiere, acceptare și ancorare

Un cuplaj trece prin două acorduri: **acceptarea** (facultatea primitoare acceptă să-și trimită grupele) și **ancorarea** (facultatea primitoare confirmă plasarea — ora și sala — trimisă de facultatea care planifică cursul comun). Dacă plasarea a fost trimisă înainte de acceptare, ambele acorduri se dau într-un singur pas. Cât timp cuplajul e nedecis, niciuna dintre cele două facultăți nu își poate publica orarul. Pe ecranul Cuplaje, filele „Trimise” și „Primite” arată starea acordului (propus, acceptat, respins) și a ancorării (fără ancorare, de confirmat, ancorat).

```mermaid
flowchart TD
    A["Inițiatorul adaugă grupele<br/>altei facultăți la audiență"] --> B["Cuplaj «propus»<br/>primitorul e notificat"]
    B --> C["Inițiatorul plasează cursul comun<br/>(generare sau manual)"]
    C --> D["«Trimite plasarea»<br/>locul e ținut provizoriu"]
    B --> E{"Decizia primitorului"}
    D --> E
    E -- "acceptă" --> F["Cuplaj acceptat și curs ancorat<br/>fix pentru ambele facultăți"]
    E -- "propune altă plasare" --> G["Discuție de ancorare<br/>cu vot"]
    G --> F
    E -- "respinge, cu motiv" --> H["Locul ținut se eliberează<br/>inițiatorul vede motivul"]
```

*Figura 4.2 — Parcursul unui cuplaj, de la propunere la ancorare.*

**Inițierea (facultatea inițiatoare).**

1. Se deschide oferta (de exemplu, „Statistică”, anul II, cu grupa 621) și se adaugă la audiență grupele altei facultăți (320, 321 și 322, de la MM).
2. Se aleg formațiile planificate de inițiator (cursul comun) și cele care rămân la facultatea primitoare (seminariile grupelor ei).
3. Se trimite cererea. Cuplajul devine „propus”, iar facultatea primitoare e notificată.
4. Se plasează cursul comun, prin generare sau manual, fără a aștepta acceptarea; generarea vede și ocuparea grupelor primitoare. Cât cuplajul e „propus”, verificarea datelor și generarea afișează un avertisment, iar cursul se planifică provizoriu cu grupele ambelor facultăți.
5. Când plasarea convine, se apasă „Trimite plasarea” pe curs, în editor sau pe ecranul Cuplaje. Se trimite plasarea din versiunea aleasă; generările nu trimit nimic singure. Din acel moment, ora și sala sunt ținute provizoriu pentru grupele ambelor facultăți și pentru profesor, iar ancorarea devine „de confirmat”.
6. După confirmarea tuturor facultăților primitoare, cursul este ancorat: ambele facultăți îl văd ca fix.

Dacă audiența cumulată depășește cea mai mare sală, aplicația sugerează împărțirea în două formații de curs sau o sală online ori hibridă. Dacă nu există niciun interval liber pentru toate grupele, aplicația propune cererea de forță majoră.

**Acceptarea (facultatea primitoare).** Din notificarea „IM propune un cuplaj: Statistică, grupele 320, 321 și 322” sau din fila „Primite” se citesc disciplina, componentele, cine planifică fiecare formație și numărul de studenți, apoi se alege una dintre acțiuni: **acceptare** (seminariile care revin facultății apar în ofertele ei; dacă plasarea a fost deja trimisă, acceptarea o confirmă în același pas), **respingere**, cu motiv obligatoriu, sau **cerere de modificare**, cu un comentariu (cuplajul rămâne „propus”).

**Confirmarea plasării (facultatea primitoare).** Plasarea trimisă apare în editorul primitorului evidențiată „propus de IM · de validat”, iar generarea orarului propriu o tratează ca ocupată. Plasarea deschide o discuție de ancorare, cu plasarea propusă („joi 11:30, săpt. 1–14, amfiteatrul A2”) și efectul ei asupra grupelor proprii (ferestre, încărcare pe zi). Acțiunile sunt **Acceptă** (acceptă cuplajul, dacă era încă propus, și confirmă plasarea), **Propune altă plasare** (o propunere nouă, votată după regulile obișnuite; la aplicare, locul ținut se mută) și **Respinge**, cu motiv obligatoriu (locul ținut se eliberează). Cât timp primitorul nu a decis, raportul înainte de publicare îi arată cuplajul ca blocant, cu legătura spre el.

### 4.5 Restricțiile și disponibilitatea profesorilor

**Restricțiile** se introduc pe ecranul Restricții și disponibilitate, alegând ținta (profesor, disciplină, grupă, program), tipul și caracterul regulii: **obligatorie** (generarea nu o încalcă niciodată) sau **preferință** (generarea încearcă s-o respecte). Exemple: „Lect. Ionescu: max 6 ore/zi (preferință)”, „Statistică: seminarul după curs în aceeași săptămână (preferință)”, „Master: doar după 16:30 (obligatorie)”. Pentru fiecare regulă, aplicația arată impactul estimat („reduce intervalele posibile ale seminarului cu 40 %”).

O regulă pe un profesor care predă și la alte facultăți e vizibilă tuturor facultăților lui; regulile se combină după valoarea cea mai restrictivă, iar aplicația avertizează înainte de salvare. Dacă regula contrazice o regulă obligatorie a altei facultăți, ambele secretariate primesc mesajul „Regula contrazice «liber luni» (AI). Generarea e blocată până la clarificare.”

**Disponibilitatea în numele profesorului.** Fiecare profesor are o singură disponibilitate, valabilă la toate facultățile. De regulă o completează el (§5.2); dacă a transmis-o pe email sau la telefon, o completează secretariatul:

1. Se deschide profilul profesorului și grila săptămânală (luni–duminică, 08:30–20:50).
2. Se alege pensula — **indisponibil** (obligatoriu, hașurat), **de evitat** (preferință, cu puncte), **preferat** (preferință, plin) — și se „pictează” intervalele. Opțiunea „doar în anumite săptămâni” limitează intervalul la săptămânile alese pe bandă.
3. Se salvează. Aplicația confirmă: „Ai completat disponibilitatea în numele Conf. dr. Radu Marin. El va fi anunțat și o poate corecta.” Profesorul și celelalte facultăți la care e afiliat sunt notificați, iar jurnalul de audit reține cine a introdus disponibilitatea. Dacă noua disponibilitate atinge ore deja publicate, salvarea reușește, cu un avertisment și lista ocurențelor afectate; „Declară o absență pentru aceste ore” deschide gestionarea absenței (§4.12), cu intervalul precompletat.

Grila se poate folosi și de la tastatură: săgețile mută cursorul, `Spațiu` aplică pensula, `Shift` + săgeți selectează un interval, iar `1`, `2`, `3` aleg pensula.

### 4.6 Verificarea datelor

Înainte de generare (și oricând din editor), se apasă „Verifică datele”. Raportul grupează problemele în **blocante** și **avertismente**, fiecare cu explicația și legătura spre locul corecturii. Exemple:

- „nicio sală ≥ 212 locuri cu proiector pentru cursul cuplat” — se schimbă cerința de sală, se împarte formația sau se alege o sală online;
- „Lect. Ionescu: 26 de ore în M1, disponibil 20” — se discută cu profesorul, se redistribuie formațiile sau se mută o componentă în `M2`;
- „grupa 621 are două cuplaje fixate de alte facultăți la aceeași oră” — conflictul e deja inevitabil; aplicația sugerează cererea de forță majoră;
- o regulă contradictorie cu altă facultate — rămâne blocantă până la clarificare;
- un cuplaj neacceptat — doar avertisment: cursul se planifică provizoriu, dar orarul nu se poate publica până la decizie.

Se corectează și se reverifică până nu mai rămân blocante. Cu doar avertismente, generarea poate porni. Verificarea nu modifică datele.

### 4.7 Generarea orarului

1. Se apasă „Generează orarul”, în editor sau pe ecranul „acasă”.
2. Se alege profilul de parametri („Echilibrat” pentru prima generare, „Replanificare” după publicare) sau se ajustează (capitolul [07 · Parametri și reglaje](07-parametri-si-reglaje.md)). Aplicația face întâi verificarea datelor; dacă găsește blocante, nu pornește generarea și arată raportul.
3. Generarea pornește sau intră în coadă („În coadă: poziția 2. Pornește când se eliberează serverul de generare.”). Un orar are cel mult o generare activă.
4. Pe ecranul Generarea live se urmăresc cifra mare — scorul, generația și timpul scurs (de exemplu, „97,84 %”, „gen. 412 · 01:01”) —, graficul (sus, numărul de conflicte; jos, scorul, desenat din momentul în care orarul devine fezabil), harta conflictelor pe zile și ore și cele opt plăci ale insulelor („Insula 3 conduce”). Cât orarul are încă conflicte, cifra mare arată „infezabil” și numărul lor.
5. Pagina se poate închide: generarea continuă pe server, iar la final sosește o notificare (și un email, dacă utilizatorul nu e conectat).
6. La final, aplicația creează o **versiune nouă, în lucru**; versiunea pe care se lucra nu e modificată.
7. În Compară versiuni se văd, pentru fiecare versiune, scorul sau „infezabil (k conflicte)”, conflictele și penalizările pe tip, ferestrele totale, încărcarea maximă pe zi și lista activităților diferite. „Lucrează pe această versiune” alege varianta mai bună, iar „Renunță la versiune” o abandonează pe cealaltă.

**Oprirea.** „Oprește” cere confirmare: „Oprești generarea? Păstrăm cel mai bun orar găsit până acum (97,12 %, 0 conflicte hard) ca versiune nouă, în lucru.” Oprirea are loc după generația curentă.

**Regenerarea parțială.** Pentru a regenera doar o parte (de exemplu, anul 1), se blochează tot orarul, se deblochează anul 1 și se pornește o generare: plasările blocate nu se mută.

*Tabelul 4.1 — Mesajele unei generări.*

| Mesaj | Ce înseamnă | Ce se face |
|-------|-------------|------------|
| „În coadă: poziția 2. Pornește când se eliberează serverul de generare.” | Serverul lucrează la generările altor orare. | Se așteaptă sau se anulează. |
| „Generarea s-a încheiat: 97,84 %, 0 conflicte hard, în 4 min 12 s.” | Orar fezabil. | Se deschide versiunea și se compară cu cea anterioară. |
| „Generarea s-a încheiat cu 3 conflicte hard. Le găsești marcate în editor, cu propuneri.” | Versiunea a fost creată, dar are conflicte. | Se rezolvă în editor sau se revizuiesc datele și se regenerează. |
| „Serverul a fost repornit. Generarea a fost repusă în coadă și reia de la început, cu aceleași date.” | Generarea a fost întreruptă (de exemplu, de o actualizare). | Nimic; reluarea e automată, de cel mult trei ori. |
| „Generarea a fost întreruptă de trei ori și s-a oprit. Administratorul a fost anunțat.” | Prea multe întreruperi. | „Generează din nou”; dacă se repetă, se anunță administratorul. |
| „Generarea a eșuat. Datele ei au fost păstrate pentru analiză; administratorul a fost anunțat.” | Eroare neașteptată. | „Generează din nou”; dacă eșuează iar, se anunță administratorul. |

### 4.8 Ajustarea cu drag & drop în editorul de orar

Editorul de orar este ecranul în care se ajustează manual o versiune în lucru. Bara de context arată versiunea („Versiunea 4 · în lucru · bazată pe versiunea 3”), colegii conectați și acțiunile „Generează orarul”, „Compară versiuni” și „Publică orarul ›”. Panoul din dreapta arată conflictele, raportul înainte de publicare și panoul „Încearcă fără să salvezi”.

**Vederile.** Editorul are patru vederi: **Grupă** (activitățile țintei și ale nivelurilor legate de ea — cursul pe serie, seminarul pe grupă, laboratoarele pe semigrupe), **Profesor** (toate activitățile profesorului, inclusiv cele de la alte facultăți, afișate ca externe și nemutabile), **Sală** (ocuparea sălii de către toate facultățile și rezervările secretariatului general) și **Clădire** (sălile pe rânduri, zilele și orele pe coloane). O activitate a altei facultăți cu altă grilă orară apare exact la ora ei.

**Cardurile.** Fiecare card arată disciplina, tipul și formația („Seminar · grupa 632”), profesorul, sala și insignele. Starea se recunoaște după contur și iconiță: inel roșu (conflict), inel galben (o preferință e încălcată serios), lacăt (blocat), codul facultății (activitate externă), iconița de legătură (cuplaj), „FM” (forță majoră aprobată), avatarul unui coleg (colegul ține cardul în acel moment). Două activități în același interval, una `I` și cealaltă `P`, apar alăturat, pe jumătate de lățime.

**Mutarea unei activități.**

1. Se ridică cardul (cu mouse-ul, cu degetul după o apăsare lungă pe tabletă sau cu `Enter`). Grila devine harta intervalelor posibile: **verde** (plin) — fezabil; **galben** (puncte) — fezabil cu altă sală sau cu un cost mai mare; **roșu** (hașurat) — conflict.
2. Trecerea peste o celulă roșie arată motivul: „Prof. Marin predă la AI · joi 13:30 · săpt. 1–14”.
3. Pentru o activitate la două săptămâni, `Alt` arată harta pentru paritatea opusă; trecerea din `I` în `P` e o mutare obișnuită.
4. Se lasă cardul:
   - pe **verde** — aplicația alege cea mai bună sală, salvează imediat și actualizează grila colegilor conectați; un mesaj scurt permite anularea („Seminarul a fost mutat joi 13:30. Anulează”);
   - pe **galben** — aplicația propune sala alternativă și costul („fereastră de 2 h pentru grupa 632”), care se confirmă sau nu;
   - pe **roșu** — mutarea nu se aplică. Se alege „Vezi propuneri” (aplicația caută, în câteva secunde, până la trei variante care rezolvă problema) sau, dacă e implicată altă facultate, „Deschide discuție”.
5. Opțional, plasarea se blochează (lacătul sau tasta `L`), ca generările următoare să n-o mai mute.

Dacă harta nu sosește repede, celulele rămân neutre și apare „Se verifică…”; cardul se poate lăsa oricum, iar verificarea se face la salvare.

**Blocarea în bloc.** Mai multe carduri se selectează cu `Shift` + clic sau `Shift` + săgeți și se blochează dintr-odată; meniul țintei oferă „Blochează tot” și „Deblochează anul 1”.

**Anularea.** `Ctrl+Z` anulează ultima mutare proprie, iar `Ctrl+Shift+Z` o reface. Istoricul e personal, are cel mult 50 de pași și se golește la schimbarea versiunii. Dacă un coleg a mutat între timp aceeași activitate, anularea nu mai e posibilă.

**Lucrul în echipă.** Mai mulți colegi din același secretariat pot edita aceeași versiune; mutările lor sosesc în grilă cu o evidențiere scurtă. La o mutare concurentă pe aceeași activitate, aplicația afișează „Andreea a mutat între timp acest seminar. Vezi poziția actuală și decide din nou.”, cu „Aplică din nou” și „Renunță”.

**Încercarea fără salvare.** În panoul „Încearcă fără să salvezi” se acumulează mai multe mutări; panoul arată efectul cumulat (conflicte noi, variația costului, persoanele afectate — „grupa 632: fereastră de 2 h marți · Prof. Ionescu începe la 08:30 în loc de 10:00”). „Aplică toate” le salvează dintr-odată, „Renunță” le abandonează.

*Tabelul 4.2 — Comenzile de la tastatură ale editorului.*

| Tastă | Acțiune |
|-------|---------|
| `Tab` / `Shift+Tab` | trece între bara de instrumente, grilă și panoul din dreapta |
| săgeți | mută focusul între carduri; cu cardul ridicat, mută ținta, iar aplicația anunță („joi 11:30, fezabil, amfiteatrul A1”) |
| `Enter` sau `Spațiu` | ridică cardul selectat; cu cardul ridicat, `Enter` îl plasează |
| `Alt`, cu cardul ridicat | comută paritatea opusă |
| `Esc` | anulează mutarea în curs; închide explicațiile |
| `L` | blochează sau deblochează cardul |
| `P` | „Vezi propuneri” pentru cardul selectat |
| `Ctrl+Z` / `Ctrl+Shift+Z` | anulează / reface |
| `G`, `R`, `S`, `C` | vederea Grupă, Profesor, Sală, Clădire |
| `?` | lista comenzilor |

> **Captură de adăugat la implementare:** editorul, cu intervalele posibile în timpul unei mutări și panoul de conflicte.

### 4.9 Publicarea

Publicarea face orarul vizibil profesorilor și studenților și rezervă definitiv sălile, profesorii și grupele.

```mermaid
flowchart TD
    S(("Start")) --> P1["«Publică orarul ›»"]
    P1 --> R["Raportul înainte de publicare"]
    R --> Q1{"Conflicte interne?"}
    Q1 -- da --> A1["«Aplică reparația»<br/>sau ajustare în editor"]
    A1 --> R
    Q1 -- nu --> Q2{"Conflicte cu alte<br/>facultăți sau cu SG?"}
    Q2 -- da --> Q3{"Există mutări doar<br/>în orarul propriu?"}
    Q3 -- da --> A2["Se aplică mutările propuse"]
    A2 --> R
    Q3 -- nu --> A3["«Deschide discuție»<br/>publicarea așteaptă"]
    Q2 -- nu --> C["Rezumatul efectelor<br/>și confirmarea"]
    C --> Q4{"Rezultat"}
    Q4 -- "publicat" --> OK["Publicare reușită"]
    Q4 -- "altă facultate a publicat între timp" --> R
```

*Figura 4.3 — Procedura de publicare, cu întoarcerea la raport când apare un conflict nou.*

1. Se apasă „Publică orarul ›”. Aplicația produce raportul înainte de publicare, în trei secțiuni.
2. **Conflicte interne** (în orarul facultății): fiecare are reparații propuse; „Aplică reparația” sau ajustare în editor. Conflictele interne nu produc discuții și nici emailuri.
3. **Conflicte cu resursele altor părți** (alte facultăți, rezervări ale secretariatului general): aplicația arată întâi variantele care mută doar activități din orarul propriu, care se pot aplica direct. Pentru rest, „Deschide discuție”; publicarea așteaptă rezolvarea discuțiilor (§4.10).
4. **Avertismente** (ferestre mari, săli supradimensionate): nu blochează publicarea. Un cuplaj nedecis, în schimb, o blochează, la ambele facultăți: „Nu poți publica: cuplajul cu MM la Statistică nu e încă acceptat. Cere acceptarea sau retrage cuplajul.” Dacă secretariatul general a permis publicarea parțială, orarul se poate publica fără activitățile aflate în discuție, care apar „în rezolvare”.
5. La o republicare, se alege săptămâna de la care se aplică noua versiune (implicit, săptămâna următoare).
6. Se confirmă după rezumat: „Publici versiunea 4 a orarului IM? 212 activități; 40 de profesori și 970 de studenți vor fi anunțați.” Butonul principal e activ doar fără blocante.
7. În timpul publicării, butonul arată progresul („Publicăm… materializăm 2 049 de ocurențe”). La succes, ecranul de publicare reușită afișează rezumatul, „Vezi orarul publicat ›” și exportul.

Publicarea e totul sau nimic: dacă altă facultate publică exact în același moment și apare un conflict nou, nimic nu se publică, iar aplicația afișează „Între timp, AI a publicat. Am găsit 1 conflict nou; vezi raportul actualizat.” La fel, dacă un coleg a modificat versiunea după deschiderea raportului, raportul se reia. Un dublu clic pe buton nu produce două publicări.

### 4.10 Conflictele și discuțiile

O discuție se deschide automat sau la cerere pentru fiecare conflict care implică mai multe părți: la publicare, la o rezervare a secretariatului general, la o zi liberă nouă, la absența unui profesor sau la o cerere de modificare. Fiecare discuție are participanți obligatorii (de regulă, secretariatele implicate și profesorii afectați), un termen și propunerile A, B, C verificate de aplicație.

```mermaid
flowchart TD
    O["Discuția se deschide<br/>cu propunerile A, B, C"] --> N["Participanții obligatorii<br/>primesc notificare și email"]
    N --> V["Fiecare aprobă una sau mai multe propuneri<br/>în aplicație sau din email"]
    V --> Q1{"O propunere aprobată<br/>de toți obligatorii?"}
    Q1 -- da --> AP["Propunerea se reverifică<br/>și se aplică"]
    AP --> Q2{"Încă validă?"}
    Q2 -- da --> RZ["Rezolvat · notificări"]
    Q2 -- nu --> V
    Q1 -- nu --> Q3{"Termen depășit?"}
    Q3 -- nu --> V
    Q3 -- da --> ES["Trimis la secretariatul general"]
    ES --> SG{"Decizia SG"}
    SG -- "alege o propunere" --> AP
    SG -- "cere variante noi" --> V
    ES -. "facultatea cere forță majoră" .-> FM{"SG decide cererea"}
    FM -- "aprobată" --> RZ
    FM -- "respinsă" --> V
```

*Figura 4.4 — Parcursul unei discuții de conflict.*

**Votul.** Votul este prin aprobare: un participant poate aproba **mai multe** propuneri, toate cele care îi convin. Prima propunere aprobată de toți participanții obligatorii se aplică automat. Pe fiecare propunere se văd aprobările celorlalți; propunerea căreia îi lipsește o singură aprobare e evidențiată („Mai lipsește aprobarea Mihaelei”).

1. Discuția se deschide din notificare, din email, din editor sau din raportul înainte de publicare.
2. Se citesc antetul (tipul conflictului, resursa, ziua și ora, săptămânile, termenul) și activitățile în conflict.
3. Se compară propunerile; fiecare arată mutarea și efectul ei („0 conflicte noi · grupa 633: fereastră de 2 h joi”).
4. Se apasă „Aprob” pe propunerile acceptabile. O aprobare se poate retrage până la aplicare.
5. La nevoie, se scrie un mesaj în discuție.

**Propunerea proprie.** Dacă nicio propunere nu convine, „+ Propunere proprie” permite alegerea tipului (mută, interschimbă, schimbă sala, schimbă paritatea). Aplicația o verifică la fiecare modificare; dacă ar crea conflicte noi, o marchează invalidă, cu motivul, și nu poate fi votată.

**Cererea de forță majoră.** Dacă singura variantă e o suprapunere de grupă (sau o sală sub capacitate pentru un cuplaj), se apasă „Cere forță majoră”. Aplicația precompletează obiectul (activitățile, săptămânile, grupele), atașează variantele încercate și cere motivarea. Cererea se poate face și pe o propunere a discuției: locul propunerii e ținut provizoriu până la decizie, iar la aprobare propunerea se aplică în același pas. Pentru un profesor în două locuri sau două activități în aceeași sală, acțiunea nu este disponibilă: „Un profesor nu poate fi în două locuri deodată, deci această suprapunere nu se poate aproba. Încearcă una dintre propuneri.”

**Stările discuției.** „Se aplică B…” — aplicarea e în curs, voturile sunt suspendate. „Rezolvat: B a fost aplicată pe 12 nov, 14:05” — discuția devine doar pentru citire. Trimisă la secretariatul general — termenul a trecut, decizia e a SG. „Conflictul a dispărut în urma altei modificări.” — discuția s-a anulat singură.

> **Captură de adăugat la implementare:** discuția de conflict, cu activitățile în conflict, propunerile și participanții.

### 4.11 Modificările după publicare

Orarul publicat nu se editează direct. Pentru o schimbare în timpul semestrului:

1. Se deschide orarul publicat și se apasă „Creează o versiune nouă din aceasta”. Aplicația propune săptămâna de efect (de exemplu, „aplicat din săptămâna 8”).
2. Se fac modificările în editor. Pentru schimbări mai mari se pornește o generare cu profilul „Replanificare”, care mută cât mai puțin față de orarul publicat.
3. Se publică (§4.9). Aplicația calculează diferențele doar pentru săptămânile de la cea aleasă încolo și păstrează reprogramările punctuale deja făcute.
4. Fiecare profesor și student afectat primește mesajul „ce s-a schimbat pentru tine”.

Dacă, între timp, o discuție a mutat o activitate din orarul publicat, versiunea de lucru se actualizează automat; activitățile modificate în ambele părți apar într-o listă de reconciliere, în care se alege varianta păstrată.

### 4.12 Absențele punctuale ale profesorilor

Când un profesor își declară o absență (de exemplu, o conferință pe 12–14 noiembrie, §5.4), aplicația găsește ocurențele afectate și deschide automat câte o discuție pentru fiecare.

```mermaid
flowchart TD
    D["Profesorul declară absența<br/>și vede ocurențele afectate"] --> T["Câte o discuție<br/>pentru fiecare ocurență"]
    T --> Q1{"Există un înlocuitor?"}
    Q1 -- da --> I["Propunerea «același interval,<br/>alt profesor»"]
    Q1 -- nu --> M{"Interval liber în<br/>aceeași săptămână?"}
    M -- da --> A["Propuneri A, B, C<br/>în aceeași săptămână"]
    M -- nu --> R["Propuneri de recuperare în săptămâna<br/>următoare, doar în perioada de predare"]
    I --> V["Secretariatul și profesorul votează"]
    A --> V
    R --> V
    V --> AP["Ocurența se mută doar în acea săptămână;<br/>studenții sunt anunțați"]
```

*Figura 4.5 — Reprogramarea ocurențelor afectate de absența unui profesor.*

1. Discuțiile create automat se găsesc în Conflicte și în notificări.
2. Varianta potrivită se alege împreună cu profesorul; ocurența se mută doar în săptămâna respectivă, restul activității rămâne neschimbat.
3. Dacă există un înlocuitor, se alege „alt profesor” pentru ocurență; aplicația îi verifică disponibilitatea.
4. Dacă nu există niciun interval în acea săptămână, propunerile se extind la săptămâna următoare (recuperare), dar niciodată după sfârșitul perioadei de predare a disciplinei. Dacă nici așa nu există loc, rămân înlocuitorul sau ședința online.

Termenul acestor discuții e de 24 de ore când ocurența cade în săptămâna următoare. Dacă profesorul își retrage absența, discuțiile încă neaplicate se anulează.

### 4.13 Cererea unei rezervări de sală

Pentru o susținere, o conferință sau o recuperare de grup, se caută sala în registrul sălilor (cu aceleași filtre ca în §3.4), se alege intervalul și se trimite cererea, cu tipul și motivul. Cererea nu ocupă sala până la decizia secretariatului general. Confirmarea sau refuzul vin prin notificare; refuzul are întotdeauna un motiv, în care se poate sugera alt interval sau altă sală.

### 4.14 Exporturile

Din editor sau din ecranul de publicare reușită se deschide dialogul de export:

1. Se alege obiectul: grupe, profesori sau săli.
2. Se alege perioada: o săptămână didactică anume (cu ocurențele reale, inclusiv mutările) sau șablonul semestrului (cu insignele de recurență).
3. Se alege formatul (PDF, pe orizontală, sau Excel) și limba.
4. Se descarcă fișierul. Exporturile mari se pregătesc în fundal, iar o notificare anunță când sunt gata.

Profesorii și studenții văd orarul din contul lor și se pot abona la calendar; pentru avizier, se folosește exportul PDF.

### 4.15 Ce se face dacă…

*Tabelul 4.3 — Situații frecvente pentru secretariatul facultății.*

| Situație sau mesaj | Cauza | Ce se face |
|--------------------|-------|------------|
| „Aici nu se poate: grupa 322 are Comportamentul consumatorului (MM) marți 11:30 în săptămânile 9, 11 și 13.” | Activitatea a fost lăsată pe o celulă roșie. | Se alege o celulă verde, „Vezi propuneri” sau „Deschide discuție”. |
| „Plasarea e blocată. Deblochează-o pentru a o muta.” | Activitatea e blocată. | Se deblochează (`L` sau lacătul), apoi se mută. |
| „Andreea a mutat între timp acest seminar. Vezi poziția actuală și decide din nou.” | Un coleg a salvat primul. | Se verifică poziția actuală; „Aplică din nou” sau „Renunță”. |
| „Nu am putut salva mutarea. Încercăm din nou automat; mutarea ta nu s-a pierdut.” | Serverul nu a răspuns. | Se așteaptă; dacă mesajul persistă, se reîncarcă pagina și se verifică activitatea. |
| „Orarul nu se poate publica încă: 2 conflicte implică AI. Am deschis câte o discuție pentru fiecare.” | Conflicte cu altă facultate, fără mutări posibile doar în orarul propriu. | Se urmăresc discuțiile și se republică după rezolvare; aproape de termen, se cere secretariatului general permisiunea de publicare parțială. |
| „Propunerea B nu mai e validă: amfiteatrul A1 a fost rezervat între timp. Alegeți altă variantă.” | Starea s-a schimbat după vot. | Se aprobă altă propunere sau se scrie una proprie. |
| Generarea nu pornește | Verificarea datelor are blocante. | Se corectează blocantele din raport (§4.6). |
| Generarea stă mult în coadă | Coada universității e plină cu generările altor orare. | Se așteaptă; poziția e afișată. La o așteptare neobișnuit de lungă, se anunță administratorul. |
| „Regula contrazice «liber luni» (AI). Generarea e blocată până la clarificare.” | O regulă obligatorie contrazice regula altei facultăți pentru un profesor comun. | Se clarifică cu cealaltă facultate și se modifică una dintre reguli. |
| Editorul e doar pentru citire | Versiunea e publicată sau înlocuită, ori ecranul e mai îngust de 1024 px. | Se creează o versiune nouă, în lucru, sau se folosește un ecran mai lat. |

## 5. Profesorul

Zonele din bara laterală sunt: Săptămâna mea, Disponibilitate, Conflictele mele. Pe telefon, aceleași funcții sunt în filele Azi, Săptămâna și Eu.

### 5.1 Prima autentificare

1. Se deschide invitația și se face autentificarea cu emailul instituțional (§2.1).
2. Aplicația leagă contul de profilul de profesor și arată afilierile (de exemplu, „IM titular · FC și AI asociat”).
3. Aplicația invită la verificarea disponibilității pentru semestrul curent (§5.2). Dacă secretariatul a completat-o deja, ea apare completată și se poate corecta.

### 5.2 Disponibilitatea

Fiecare profesor are **o singură disponibilitate**, folosită de toate facultățile la care predă. Ea se completează în faza 1 a semestrului.

1. Se deschide Disponibilitate. Grila arată săptămâna, de luni până duminică, între 08:30 și 20:50.
2. Se alege pensula și se „pictează” intervalele, cu mouse-ul sau cu degetul:
   - **indisponibil** — nicio facultate nu poate programa atunci (de exemplu, miercuri toată ziua, pentru cercetare);
   - **de evitat** — se evită dacă se poate (de exemplu, după 18:00);
   - **preferat** — intervalele preferate pentru predare (de exemplu, dimineața).
3. Pentru o restricție valabilă doar în anumite săptămâni, se bifează „doar în anumite săptămâni” și se aleg săptămânile pe bandă.
4. Se salvează. Toate facultățile de afiliere folosesc imediat noua disponibilitate. Dacă ea atinge ore deja publicate, salvarea reușește, cu un avertisment și lista ocurențelor afectate; „Declară o absență pentru aceste ore” deschide declararea unei indisponibilități punctuale (§5.4).

„Indisponibil” se folosește cu măsură: fiecare interval marcat astfel reduce variantele tuturor facultăților și poate face generarea imposibilă. Pentru absențe ocazionale nu se modifică disponibilitatea, ci se declară o indisponibilitate punctuală.

### 5.3 Orarul de la toate facultățile

Ecranul Săptămâna mea reunește toate activitățile profesorului, de la toate facultățile.

- Blocul de dată de sus arată ziua, săptămâna didactică și paritatea („Joi / 12 nov · săpt. 7 · impară”).
- Calendarul săptămânii arată activitățile colorate pe facultate, cu codul facultății, sala și grupa. Activitățile la două săptămâni apar doar în săptămânile lor, iar mutările punctuale apar la data nouă.
- Comutatorul Săptămână / Semestru arată tiparul semestrului: ce e săptămânal, ce e la două săptămâni, ce e pe module.
- Panoul „Ce așteaptă de la tine” listează voturile deschise în care profesorul este participant obligatoriu.

Pe telefon, săptămâna devine lista zilelor.

### 5.4 Indisponibilitățile punctuale

Pentru o absență ocazională (de exemplu, o conferință pe 12–14 noiembrie):

1. Se apasă „Declară indisponibilitate” și se alege intervalul de date. Motivul e opțional și îl văd doar secretariatele.
2. Înainte de confirmare, aplicația afișează activitățile afectate: „Indisponibilitatea ta afectează 3 ocurențe, la 3 facultăți. Vom deschide câte o discuție, cu propuneri în aceeași săptămână sau în următoarea.”
3. Dacă un coleg poate înlocui, se indică; propunerile vor include varianta „același interval, alt profesor”.
4. Se confirmă. Pentru fiecare activitate afectată se deschide o discuție cu secretariatul facultății respective.
5. Se aprobă variantele convenabile, din aplicație sau din email (§5.5). Când o variantă e aprobată de toți participanții obligatorii, ocurența se mută doar în săptămâna respectivă, iar studenții sunt anunțați.

Dacă absența se anulează, indisponibilitatea se retrage; discuțiile încă neaplicate se închid automat.

### 5.5 Votul din email

Un participant obligatoriu primește un email (de exemplu, „Propunere de mutare pentru cursul de joi”) cu propunerile A, B, C și ce se schimbă pentru el în fiecare.

1. Se apasă butonul propunerii dorite (de exemplu, „Aprob B”). Se deschide o pagină de confirmare, fără parolă, care afișează identitatea („Votezi ca Conf. dr. Radu Marin”), propunerea („B · Cursul de Statistică se mută vineri 20 nov, 13:30, sala 321, săptămâna 8”) și efectul ei.
2. Se verifică eticheta și se apasă „Aprob B ›”. Simpla deschidere a linkului nu înregistrează niciun vot.
3. Pagina confirmă: „Votul tău a fost înregistrat. Te anunțăm când toți participanții au decis.” O confirmare finală sosește când discuția se rezolvă.

Pentru a discuta sau pentru a aproba mai multe propuneri, se alege „Discută în aplicație”. Un link din email permite un singur vot, doar pentru propunerea din email; cererile de forță majoră și propunerile noi se fac numai din aplicație. Emailurile de vot nu se redirecționează: votul apare în aplicație cu mențiunea canalului („Ai aprobat B din email, pe 12 nov, 10:14”).

### 5.6 Abonarea la calendar

1. Pe ecranul Săptămâna mea se apasă „Abonează-te în calendar” și se copiază linkul („Link copiat”).
2. Linkul se adaugă ca abonament în aplicația de calendar (Google Calendar, Outlook sau Apple Calendar); pagina de abonare dă instrucțiunile pentru fiecare.
3. Orele apar cu datele reale, inclusiv mutările punctuale, și se actualizează singure, la intervalul de reîmprospătare al aplicației de calendar.

Linkul e personal și nu se partajează. Dacă a fost partajat din greșeală, se regenerează; linkul vechi încetează imediat să funcționeze.

### 5.7 Cererile de schimbare

Dacă o sală e prea mică sau o oră nu convine, în Săptămâna mea se deschide activitatea și se alege „Cere o modificare”, cu motivul. Aplicația deschide o discuție cu secretariatul facultății respective, cu propunerile găsite automat. Secretariatul decide în discuție, iar profesorul e notificat.

### 5.8 Ce se face dacă…

*Tabelul 5.1 — Situații frecvente pentru profesori.*

| Situație sau mesaj | Ce se face |
|--------------------|------------|
| „Linkul din email a expirat. Discuția e încă deschisă: votează în aplicație.” | Linkul a expirat la termenul discuției, a fost deja folosit sau discuția s-a schimbat. Se votează în aplicație. |
| „Discuția a fost rezolvată între timp cu propunerea A.” | Votul nu mai e necesar; noua poziție apare în orar și în calendar. |
| O facultate a programat ore într-un interval „de evitat” | „De evitat” e o preferință, nu o interdicție. Pentru un interval imposibil se folosește „indisponibil” sau se cere o modificare. |
| Disponibilitatea a fost modificată de un secretariat | A sosit o notificare; se verifică grila și se corectează, dacă e cazul. Jurnalul reține cine a făcut modificarea. |
| Calendarul personal nu arată o mutare recentă | Aplicația de calendar reîmprospătează abonamentul la intervalul ei; Săptămâna mea e mereu actualizată. |
| „Nu ai ore săptămâna aceasta.” | Săptămâna nu are activități (de exemplu, toate sunt în celălalt modul). |
| Notificările push nu sosesc pe iPhone | Aplicația trebuie instalată pe ecranul principal, iar notificările activate din aplicația instalată (§2.4); se verifică și permisiunea de notificări din setările telefonului. |

## 6. Studentul

Studenții folosesc aplicația cu emailul instituțional de student; orarul grupei se vede doar din cont. Notificările și abonarea la calendar țin tot de cont.

**Crearea contului.** Studentul nu are nevoie de invitație:

1. Se deschide aplicația și se apasă „Intră în GENESIS”.
2. Se introduce adresa de student (la universitatea pilot, `@stud.rau.ro`) și se alege o parolă sau se cere un cod pe email; adresa se confirmă cu codul ori cu linkul primit.
3. La prima autentificare, contul există, dar nu e încă legat de o grupă. Până atunci, aplicația arată doar mesajul „Contul tău nu e încă legat de o grupă. Secretariatul facultății te adaugă la grupa ta.” și niciun orar.
4. Secretariatul facultății leagă contul de grupă, manual sau din importul grupelor; dacă studentul era deja importat cu aceeași adresă, legarea se face automat. De atunci, orarul grupei apare pe ecranul Azi.

### 6.1 Orarul pe telefon

1. După autentificare se alege fila Azi. Aplicația se poate instala pe ecranul principal al telefonului (§2.4), ca să pornească direct pe orar și să primească notificări push.
2. Blocul de dată de sus arată ziua, săptămâna didactică, paritatea și modulul: „Joi / 12 nov” și „Săpt. 7 · impară · M1”.
3. Lista zilei arată, în ordine, fiecare activitate: ora, disciplina, tipul (curs, seminar, laborator), sala, profesorul și insigna de recurență.
4. Selectorul L M M J V (și S, D, dacă programul are ore în weekend) schimbă ziua; fila Săptămâna arată toată săptămâna.

Dacă azi nu sunt ore, aplicația arată următoarea activitate: „Azi nu ai ore. Următoarea: luni, 18:00, Metodologia și etica cercetării.” Fără rețea se vede ultima săptămână consultată, cu ora actualizării (§2.4). Pe laptop, fila Săptămâna arată orarul săptămânal al grupei, cu selectorul de săptămână și exportul PDF. După sfârșitul semestrului, ecranele arată „Semestrul I s-a încheiat. Orarul semestrului II apare aici după publicare.”; la publicarea semestrului următor, ecranele și abonarea la calendar trec singure pe el.

### 6.2 Săptămânile și modulele

Nu toate activitățile au loc în fiecare săptămână; insigna de pe fiecare activitate spune când are loc (Tabelul 1.3): `S` în fiecare săptămână, `I` doar în săptămânile impare, `P` doar în cele pare, `M1` doar în primele 7 săptămâni, `M2` doar în ultimele 7, `M2-I` în modulul 2, doar în săptămânile impare, `×2` a doua întâlnire a aceleiași activități în aceeași săptămână.

Atingerea insignei arată banda săptămânilor: „Are loc în săptămânile 1–7; nu are loc în 8–14.” Ecranul Ghid arată pista celor 14 săptămâni, cu granița dintre module, paritatea fiecărei săptămâni și săptămâna curentă („Săptămâna 7 din 14, impară, ultima a modulului 1.”), precum și disciplinele care încep în modulul 2. Paritatea se numără după săptămâna didactică, nu după calendar: vacanțele nu se numără, iar săptămâna 8 e pară.

### 6.3 Modificările

La fiecare schimbare, pe ecranul Azi apare un banner și sosește o notificare (și un email sau o notificare push pe telefon, după preferințe), în limba contului:

- oră mutată: „Cursul de joi, 13:30, s-a mutat vineri 20 nov, 13:30, sala 321.”;
- profesor înlocuitor: „Cursul de joi seara are alt profesor”, cu ora, sala și numele înlocuitorului;
- oră mutată online: „Cursul de joi s-a mutat online”, cu data, ora și platforma;
- oră anulată, cu recuperarea, dacă există: „Cursul de joi, 18:00, s-a anulat. Recuperare: vineri 13 nov, 16:30, sala 512.”

Activitatea schimbată e marcată în săptămâna respectivă („mutată”, „alt profesor”, „online”, „anulată”), iar la mutare poziția veche apare tăiată. Studentul nu vede discuția de conflict din spatele modificării, ci doar rezultatul ei.

### 6.4 Abonarea la calendar

Din sertarul „Mai multe” se apasă „Abonează-te în calendar”, iar adresa se adaugă în calendarul telefonului. Orele și mutările apar automat, la datele reale. Adresa este personală, generată din cont, și nu se partajează; dacă a fost partajată din greșeală, se regenerează, iar adresa veche încetează imediat să funcționeze.

### 6.5 Ce se face dacă…

*Tabelul 6.1 — Situații frecvente pentru studenți.*

| Situație | Ce se face |
|----------|------------|
| Contul nu se poate crea | Se folosește adresa de pe domeniul studenților (la universitatea pilot, `@stud.rau.ro`); alte adrese nu sunt acceptate. |
| Apare „Contul tău nu e încă legat de o grupă.” | Secretariatul facultății nu a legat încă contul de grupă; dacă situația durează, i se scrie secretariatului. |
| Calendarul telefonului nu mai primește orele | Adresa de abonare a fost regenerată; se adaugă din nou, din „Mai multe” → „Abonează-te în calendar”. |
| Nu e clar dacă o activitate are loc săptămâna aceasta | Se citește blocul de dată (săptămâna și paritatea) și se atinge insigna activității. |
| O activitate apare „în rezolvare” | Ora ei e încă în discuție între facultăți; se urmăresc bannerul și orarul în zilele următoare. |
| Orele par decalate | Aplicația afișează ora instituției; în altă țară, ora poartă eticheta „ora României”. |
| Orarul e dorit în engleză | Se alege engleza în preferințe; disciplinele apar cu numele englezesc, dacă au unul. |

## 7. Decanatul

Decanatul are acces de citire la orarul facultății și la stadiul planificării, citește și comentează discuțiile care ating facultatea, vede jurnalul ei de audit și, dacă instituția a configurat astfel, aprobă forța majoră pentru grupele facultății. Decanatul nu modifică activități, nu pornește generări și nu publică. Zonele din bara laterală sunt: Clădirea facultății, Orarul publicat, Conflicte, Forță majoră (dacă e configurată) și Jurnal de audit.

- **Urmărirea orarului.** Ecranul „acasă” arată faza semestrului, conflictele deschise, data publicării și, dacă e cazul, cererile de forță majoră de aprobat. Înainte de publicare se vede doar stadiul agregat, nu versiunile în lucru în detaliu; după publicare, Orarul publicat permite și compararea versiunilor publicate.
- **Comentariile în discuții.** În Conflicte se deschide discuția și se scrie comentariul. „Urmărește discuția” aduce notificări pentru orice activitate a ei, până la „Nu mai urmări”. Decanatul nu e participant: nu votează și nu propune.
- **Notificările automate.** Fără urmărire explicită, decanatul primește, fiecare dezactivabilă din preferințe: discuțiile noi, escaladate sau rezolvate care implică facultatea; cererile de forță majoră pe grupele facultății, depuse sau decise; publicarea sau republicarea orarului facultății; absențele profesorilor care ating orele facultății.
- **Aprobarea forței majore.** Dacă regulile instituției o cer, cererile care afectează grupele facultății sosesc simultan la decanat și la secretariatul general; filtrul „Așteaptă decizia mea” le arată pe cele în așteptare. Se aprobă, cu o notă, sau se respinge, cu un mesaj. Forța majoră devine activă doar după aprobarea tuturor aprobatorilor ceruți, în orice ordine; respingerea oricăruia închide cererea.

## 8. Administratorul IT

Administratorul instalează, configurează și supraveghează platforma. Instalarea propriu-zisă, variantele de găzduire, backupul și actualizările sunt descrise în [12 · Instalare și operare](12-instalare-si-operare.md); această secțiune descrie lucrul administratorului în aplicație. Zonele din bara laterală sunt: Sala mașinilor, Utilizatori, Setări, Jurnal de audit.

### 8.1 Inițializarea instanței

1. Înainte de inițializare, se configurează și se verifică domeniul de trimitere a emailurilor (§8.2), pentru că inițializarea trimite invitațiile primelor conturi, iar autentificarea trimite coduri și confirmări pe email.
2. Se alege varianta de găzduire (cloud în UE sau infrastructura universității) și se instalează platforma din șablonul de instalare ([12](12-instalare-si-operare.md)).
3. Se inițializează instituția (nume, siglă, fus orar), facultățile, primul administrator și primul cont de secretariat general.
4. Se verifică starea serviciilor (bază de date, Redis, autentificare, email) în Sala mașinilor.
5. La prima autentificare, administratorul își înrolează al doilea factor, obligatoriu pentru rolul lui (cod QR scanat cu o aplicație de autentificare). De atunci, codul se cere la fiecare autentificare, iar acțiunile de administrare fără al doilea factor deschid dialogul de verificare.

### 8.2 Autentificarea și emailul

1. În Setări se stabilesc domeniile de email permise: cele ale personalului, pe care se trimit invitații, și cel al studenților, pe care studenții își creează singuri contul (la universitatea pilot, `rau.ro` și `stud.rau.ro`). Adresele din alte domenii nu pot crea conturi. Autentificarea unică (SSO) cu directorul universității (Microsoft Entra ID sau Google Workspace) se conectează doar dacă instituția are un astfel de director ([12](12-instalare-si-operare.md)).
2. Se configurează domeniul de trimitere a emailurilor (de exemplu, o adresă `orar@` a universității) cu mecanismele de autentificare a expeditorului (SPF, DKIM, DMARC).
3. Din Setări se trimite un email de test, la adresa proprie sau la una indicată; starea livrării apare în Sala mașinilor.

În Setări se stabilesc și numele, sigla, fusul orar și limba implicită ale instituției, domeniile de email permise (§8.2) și regulile configurabile (de exemplu, dubla aprobare a forței majore).

### 8.3 Utilizatorii și rolurile

*Tabelul 8.1 — Rolurile aplicației și cine le poate atribui.*

| Rol | Domeniu | Cine îl atribuie |
|-----|---------|------------------|
| Administrator | instalarea: utilizatori, setări, monitorizare | administratorul |
| Secretariat general | universitatea | administratorul |
| Secretariat de facultate | o facultate | administratorul sau secretariatul general |
| Decanat | o facultate | administratorul sau secretariatul general |
| Profesor | propriul profil, la toate facultățile de afiliere | administratorul, secretariatul general sau secretariatul facultății (doar în propria facultate) |
| Student | o grupă | automat, la crearea contului cu adresa de student; grupa o leagă secretariatul facultății |

Pe ecranul Utilizatori:

1. **Invitarea.** Invitațiile sunt pentru personal; studenții își creează singuri contul. Pentru invitarea în bloc se pregătește un fișier CSV cu coloanele email, rol și facultate; se încarcă, se verifică previzualizarea (rândurile cu erori se corectează sau se exclud) și se confirmă. Dacă un email există deja, aplicația propune adăugarea rolului la contul existent. Invitațiile au o dată de expirare și cer un email de pe un domeniu de personal configurat.
2. **Rolurile.** Rolurile se atribuie și se retrag individual, cu efect imediat, inclusiv asupra conexiunilor în timp real deschise: „Rolul a fost retras. Conexiunile deschise ale utilizatorului au fost închise.” Nimeni nu își modifică propriile roluri, iar ultimul administrator activ nu poate fi suspendat sau dezactivat.
3. **Plecarea unui utilizator.** Contul se dezactivează, nu se șterge: sesiunile se închid, iar istoricul acțiunilor rămâne în jurnalul de audit.
4. **Cererile privind datele personale.** Pentru un cont dezactivat, la cererea responsabilului cu protecția datelor, administratorul are acțiunile „Exportă datele” (export pregătit în fundal) și „Anonimizează”, ambele cu referința cererii ca motiv obligatoriu și înregistrate în jurnalul de audit. Anonimizarea este definitivă.

### 8.4 Monitorizarea

Sala mașinilor arată starea serviciilor, lungimea cozilor de lucru, generările în curs și cele fără progres, generările eșuate recent (facultatea, codul erorii, momentul), rata de erori la email și ultimul backup reușit, pe tipuri. Din ea se pot descărca, cu înregistrare în audit, datele unei generări eșuate, pentru depanare.

Administratorul primește alerte, între altele, la: o generare fără progres mai mult de 15 minute, o generare eșuată, o coadă de generare plină, erori de email sau adrese respinse, un backup eșuat. Lista completă a alertelor și procedurile asociate sunt în [12](12-instalare-si-operare.md).

Administratorul nu anulează generările: anularea e decizia secretariatului. Dacă o generare se blochează, se repornește procesul de generare; generarea e reluată automat sau, după repetate întreruperi, închisă ca eșuată, cu anunț către secretariatul facultății. Corecturile de securitate critice se aplică în cel mult 72 de ore.

### 8.5 Jurnalul de audit

Jurnalul de audit reține fiecare modificare de plasare, aprobare de forță majoră, publicare și decizie la escaladare, cu identitatea reală a utilizatorului (inclusiv când un secretariat lucrează în numele unui profesor). Fiecare rând arată cine, ce, când, în numele cui și pe ce canal (aplicație sau email). Administratorul și secretariatul general văd toate facultățile; secretariatele de facultate și decanatele, doar facultatea proprie. Jurnalul se filtrează după perioadă, utilizator, tipul acțiunii sau obiect și se poate exporta.

### 8.6 Ce se face dacă…

*Tabelul 8.2 — Situații frecvente pentru administrator.*

| Situație | Ce se face |
|----------|------------|
| Un utilizator nu poate intra după invitație | Se verifică dacă s-a autentificat cu adresa invitată și dacă furnizorul de identitate marchează adresa ca verificată; la nevoie, se retrimite invitația. |
| Un student nu își poate crea contul sau nu primește codul | Se verifică dacă folosește adresa de pe domeniul studenților, lista domeniilor din Setări și, în Sala mașinilor, erorile de email. |
| Emailurile nu ajung | Se verifică în Sala mașinilor rata de erori și adresele respinse, apoi configurația domeniului de trimitere; notificările din aplicație funcționează independent de email. |
| O generare stă blocată | Se repornește procesul de generare; generarea se reia automat, cu aceleași date. |
| Coada de generare e plină în perioada de planificare | Se suplimentează temporar capacitatea de generare ([12](12-instalare-si-operare.md)) și se anunță secretariatul general. |
| Un semestru a fost arhivat din greșeală | Se restaurează backupul dedicat făcut înainte de arhivare ([12](12-instalare-si-operare.md)). |

## 9. Exporturile pe scurt

*Tabelul 9.1 — Exporturile disponibile, pe roluri.*

| Export | Cine | Format | Conținut |
|--------|------|--------|----------|
| Orarul pe grupe, profesori sau săli | secretariatul facultății, secretariatul general | PDF (orizontal) sau Excel, în română sau engleză | o săptămână anume, cu ocurențele reale, sau șablonul semestrului, cu insignele de recurență |
| Orarul grupei | studentul | PDF | săptămâna aleasă |
| Abonarea la calendar | profesorul, studentul | ICS (adresă personală) | toate ocurențele, cu mutările punctuale, actualizate automat |
| Rapoartele semestrului | secretariatul general | fișiere descărcabile | ocuparea sălilor, forțele majore aprobate, reprogramările |
| Jurnalul de audit | administratorul, secretariatul general (toate facultățile); secretariatul și decanatul facultății (facultatea proprie) | CSV | acțiunile filtrate |
| Datele personale | orice utilizator, pentru contul propriu | JSON, prin link valabil 24 de ore | profilul, rolurile, afilierile, disponibilitatea, preferințele, voturile și mesajele proprii |

Pe lângă exporturile pentru utilizatori, platforma poate exporta o problemă de orar într-un format XML compatibil ITC-2019, pentru experimente și comparații cu alte metode; acest export este descris în [10 · API și timp real](10-api-si-timp-real.md) și în [13 · Testare și evaluare](13-testare-si-evaluare.md).

## 10. Întrebări frecvente

**De ce pot sta două activități în aceeași sală, la aceeași oră?** Dacă una are loc în săptămânile impare și cealaltă în cele pare, ele nu se întâlnesc niciodată; aplicația verifică suprapunerea săptămână cu săptămână, nu doar pe zi și oră.

**Generarea strică versiunea la care se lucrează?** Nu. Fiecare generare produce o versiune nouă, care se compară cu cea veche. Plasările blocate nu se mută.

**Se poate închide pagina în timpul generării?** Da. Generarea continuă pe server, iar la final sosește o notificare.

**Ce înseamnă scorul?** Scorul măsoară cât de bine respectă un orar fără conflicte preferințele: ferestre, încărcarea zilelor, preferințele profesorilor. Un orar cu conflicte nu are scor, ci afișează „infezabil” și numărul de conflicte. Două orare se compară întâi după conflicte, apoi după scor.

**Generarea dă rezultate diferite de fiecare dată?** O generare se poate repeta identic, cu aceleași date și aceeași valoare de pornire (*seed*), afișată în „Detalii tehnice”. Două generări pornite separat folosesc valori diferite și pot da orare diferite, la fel de bune.

**Ce văd celelalte facultăți din orarul unei facultăți?** Orarul publicat (ca să înțeleagă de ce o sală sau un profesor e ocupat), nu versiunile în lucru în detaliu. Ocuparea din versiunile în lucru ale altora influențează generarea doar ca preferință.

**De ce nu se poate cere forță majoră pentru un profesor în două locuri?** Pentru că situația nu poate avea loc fizic. Forța majoră se poate cere doar pentru suprapunerea unei grupe sau pentru o sală sub capacitate la un cuplaj.

**Ce se întâmplă dacă două facultăți publică în același timp?** Publicările sunt serializate: una trece, cealaltă își reverifică datele. Dacă apare un conflict nou, nimic nu se publică și secretariatul revine la raport. Nicio sală, niciun profesor și nicio grupă nu pot fi rezervate de două ori.

**Săptămâna 8 e pară sau impară?** Pară. Paritatea urmează numărul săptămânii didactice; vacanțele nu se numără.

**Studenții au nevoie de cont?** Da. Orarul grupei se vede doar din cont; tot din cont vin notificările și abonarea la calendar.

**Cât timp se păstrează mesajele din discuții?** Până la arhivarea semestrului rămân neschimbate; după arhivare se anonimizează automat, la termenul stabilit de universitate (se presupune un termen de 2 ani). Jurnalul de audit se păstrează.

**Cum se obțin datele personale?** Din preferințe, „Descarcă datele mele”. Exportul se pregătește în fundal și e anunțat printr-o notificare, cu un link valabil 24 de ore. Fișierul conține profilul, rolurile și domeniile lor, afilierile, disponibilitatea, indisponibilitățile, preferințele de notificare, abonamentele la calendar (fără adresele secrete), voturile și mesajele proprii din discuții. Pentru un cont dezactivat, cererea se face prin responsabilul cu protecția datelor, iar administratorul o execută (§8.3).

**Se poate folosi aplicația în engleză?** Da. Interfața, emailurile și exporturile sunt disponibile în română și în engleză; mesajele de sistem din discuții se afișează în limba fiecărui cititor. Sălile și grupele își păstrează codurile.
