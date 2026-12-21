# Fișiere de inițializare

Comanda `genesis-migrator init --file <fișier>` instalează o universitate nouă: completează rândul unic `institution`, creează facultățile și emite invitațiile pentru primul administrator și pentru primul cont al secretariatului general. Rulează după `migrate`, cu rolul `genesis_migrator`, într-o singură tranzacție, și nu apelează niciun serviciu extern.

## Fișierele din acest director

- `example.json`: o universitate fictivă (`universitate.example`), pentru a vedea formatul.
- `development.json`: domeniile de demonstrație `ura.example` și `stud.ura.example` și facultățile setului demo, pentru mediul local.

Toate adresele sunt fictive. Fișierele reale pentru staging și producție **nu** se pun în repo: adresele primelor conturi sunt date personale. Ele stau într-un secret sau într-un fișier al operatorului, în afara depozitului.

## Format

```json
{
  "institution": {
    "name": "…", "shortName": "…", "logoUrl": null,
    "timeZone": "Europe/Bucharest", "defaultLanguage": "ro",
    "allowedEmailDomains": ["universitate.example", "stud.universitate.example"],
    "studentEmailDomains": ["stud.universitate.example"]
  },
  "faculties": [{ "shortCode": "FI", "name": "…", "nameEn": "…", "color": "#283593" }],
  "firstAdmin": { "email": "…", "displayName": "…" },
  "firstGeneralSecretariat": { "email": "…", "displayName": "…" },
  "invitationValidDays": 30
}
```

Reguli verificate înainte de orice scriere (la o eroare comanda se oprește cu codul 2 și nu modifică nimic):

- câmpurile necunoscute sunt refuzate;
- domeniile sunt scrise cu litere mici, fără `@` și fără spații; `studentEmailDomains` este inclus în `allowedEmailDomains` și rămâne cel puțin un domeniu de personal (un domeniu comun pentru personal și studenți nu este suportat);
- adresele celor două invitații sunt scrise cu litere mici, pe un domeniu permis care nu este de student;
- codurile facultăților sunt unice.

## Rulare

```bash
export GENESIS_DB_CONNECTION="<șirul de conexiune genesis_migrator>"   # din secretul mediului, nu scris de mână
genesis-migrator init --file deploy/init/development.json
```

Șirul de conexiune vine din variabila `GENESIS_DB_CONNECTION`. Argumentul `--connection` există doar pentru dezvoltarea locală: un șir cu parolă dat ca argument se vede în lista proceselor și în istoricul shell-ului, iar comanda afișează un avertisment când îl primește. A doua rulare cu același fișier nu schimbă nimic. Un fișier cu altă identitate a instituției (alt nume sau alte domenii) este refuzat cu codul 1, iar baza de date rămâne neschimbată. Evenimentele de audit ale instalării sunt scrise cu actorul `system`.
