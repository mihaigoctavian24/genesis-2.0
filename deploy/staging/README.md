# Mediul de staging

Acest ghid descrie cum se pregătește mașina virtuală pe care rulează API-ul, worker-ul, Redis și Caddy în staging. Interfața web rulează separat, pe Vercel (planul Hobby, integrare Git pe acest depozit, directorul rădăcină `web`).

Stagingul are domeniu propriu: interfața web e la `https://genesis-schedule.app`, iar API-ul la `https://api.genesis-schedule.app` (înregistrare DNS de tip A spre adresa VM-ului; `API_HOST` = `api.genesis-schedule.app`), iar Caddy obține singur certificatul Let's Encrypt.

## 1. Mașina virtuală

- Orice gazdă VPS cu Ubuntu 24.04, KVM, x86-64, minimum 2 vCPU și 4 GB RAM (în prezent un VPS din România, 4 vCPU, 8 GB RAM).
- Firewall: porturile 80 și 443 (TCP) și 443 (UDP) deschise public; 22 doar cu autentificare pe cheie. Adresele GitHub Actions nu pot fi restricționate pe IP, așa că SSH rămâne protejat prin: doar chei (autentificarea cu parolă oprită: `PasswordAuthentication no`), `PermitRootLogin prohibit-password` (root doar cu cheie, pentru administrare) și `fail2ban`.
- Instalează Docker Engine și pluginul `docker compose` din depozitul oficial Docker.
- Creează utilizatorul `deploy`, adaugă-l în grupul `docker` și pune cheia publică de deploy în `~deploy/.ssh/authorized_keys`.

```bash
sudo adduser --disabled-password --gecos "" deploy
sudo usermod -aG docker deploy
sudo install -d -o deploy -g deploy /opt/genesis/deploy
```

## 2. Cheia de deploy

Generează pe calculatorul tău o pereche dedicată, fără frază secretă pentru CI:

```bash
ssh-keygen -t ed25519 -f ~/.ssh/genesis-staging-deploy -C genesis-staging-deploy
ssh-copy-id -i ~/.ssh/genesis-staging-deploy.pub deploy@<IP>
```

Cheia privată nu se lipește în conversații și nu se pune în depozit: se dă doar calea ei, iar la planul 13 este încărcată ca secret GitHub.

## 3. Configurarea de pe VM

Dosarul `deploy/` din depozit ajunge la `/opt/genesis/deploy` prin job-ul de deploy (rsync). Fișierele `.env.staging` și `.env.db` există doar pe VM:

```bash
cd /opt/genesis/deploy/compose
cp .env.staging.example .env.staging
cp .env.db.example .env.db
chmod 600 .env.staging .env.db
openssl rand -hex 32   # valoarea pentru REDIS_PASSWORD
```

Completează în `.env.staging`:

- `API_HOST` și `ACME_EMAIL` (adresa de e-mail a contului Let's Encrypt);
- `Auth__Issuer` și `Auth__JwksUrl`, din adresele de Auth ale proiectului Supabase (adresa URL de Auth și adresa JWKS din consola proiectului); `Auth__Audience` rămâne `authenticated`;
- `Cors__AllowedOrigins__0`: `https://genesis-schedule.app` (originea de producție), fără caractere de înlocuire; `Cors__AllowedOrigins__1`: vechiul alias Vercel, origine secundară;
- `REDIS_PASSWORD`.

Completează în `.env.db`, după pregătirea bazei de date (§4.2), `API_DB_CONNECTION` (rolul `genesis_api`) și `WORKER_DB_CONNECTION` (rolul `genesis_worker`), după șabloanele din fișier. Cât timp sunt goale, serviciile rulează fără bază de date.

Cele două fișiere sunt separate intenționat. Fiecare cheie din `.env.staging` ajunge în ambele containere, `api` și `worker`. `.env.db` e folosit doar la interpolarea fișierului Compose (`deploy.sh` îl dă cu `--env-file`), deci API-ul primește doar conexiunea `genesis_api`, iar worker-ul doar pe cea `genesis_worker`. Conexiunile nu se pun niciodată în `.env.staging`; dacă le găsește acolo (un VM pregătit înainte de această separare), `deploy.sh` le folosește în continuare, dar afișează un avertisment până când sunt mutate în `.env.db`.

Cheia secretă Supabase nu se pune niciodată pe VM.

Un al treilea fișier, `.env.auth` (șablon: `.env.auth.example`), conține secretul hook-ului `before-user-created` al Supabase Auth. Nu se completează de mână: jobul `deploy-staging` îl scrie din secretul GitHub `STAGING_AUTH_HOOK_SECRET` (mediul `staging`), prin stdin SSH, cu mod 600, și rsync nu îl atinge. `deploy.sh` îl dă lui Compose doar pentru interpolare, deci secretul ajunge numai în containerul `api`, ca `Auth__HookSecret`. Fără fișier, API-ul pornește, iar hook-ul răspunde 503.

## 4. Imaginile din GHCR

Pachetele `genesis-api`, `genesis-worker` și `genesis-web` rămân private. VM-ul nu păstrează nicio credențială permanentă pentru registru. La fiecare deploy, job-ul `deploy-staging` (cu permisiunea `packages: read`) trimite prin SSH `GITHUB_TOKEN`-ul său de scurtă durată către `docker login ghcr.io --password-stdin`, rulează `deploy.sh` și apoi rulează întotdeauna `docker logout ghcr.io` (inclusiv la eșec). Un `docker pull` manual pe VM cere deci propriul tău `docker login ghcr.io` cu un PAT cu scopul `read:packages`, urmat de `docker logout`.

Imaginile sunt referite după digest, deci ce rulează este exact ce a fost semnat și scanat în CI. Înainte de deploy, job-ul verifică semnătura (`cosign verify`, identitatea fluxului `main.yml` de pe `main`).

## 4.1 Ce face `deploy.sh`

- scrie digesturile noi în `.env.images.new`;
- refuză deployul, fără să atingă serviciile care rulează, dacă `api` sau `worker` ar primi o conexiune la bază (din `.env.db` sau, pe un VM vechi, din `.env.staging`) fără ca `STAGING_DB_ENABLED` să fie `true`: codul nou nu pornește pe o schemă nemigrată. Job-ul `deploy-staging` îi transmite valoarea variabilei de depozit; la o rulare manuală pe VM se dă explicit (`STAGING_DB_ENABLED=true bash deploy.sh <API_DIGEST> <WORKER_DIGEST>`);
- pornește serviciile cu digesturile noi;
- reîncarcă întotdeauna Caddy (dosarul `deploy/caddy` e montat întreg, deci o modificare a `Caddyfile` ajunge în container);
- așteaptă ca toate serviciile, inclusiv cele oprite, să fie `running` (și `healthy` unde au verificare: Redis) fără nicio repornire timp de 45 s;
- verifică `/health/ready` prin Caddy și că worker-ul a scris un heartbeat după pornire;
- abia apoi mută `.env.images.new` peste `.env.images`. La eșec revine la digesturile din `.env.images` (ultimul deploy reușit) și iese cu eroare.

## 4.2 Baza de date

Schema aplicației (`genesis`) stă în baza de date PostgreSQL a proiectului Supabase și se administrează doar cu `genesis-migrator`, niciodată cu `supabase db push`. Schema `genesis` nu se adaugă la schemele expuse ale Supabase.

- Pregătirea o face o singură dată fluxul `db-bootstrap`, cu parola rolului `postgres` din secretele mediului GitHub `staging-admin` (§4.3). El creează rolurile `genesis_migrator`, `genesis_api` și `genesis_worker`, schemele și extensiile; parolele rolurilor se generează și ajung doar în secretele mediilor GitHub (§5.1), iar cele ale `genesis_api` și `genesis_worker`, în conexiunile din `.env.db` de pe VM (mod 600, §3). După pregătire, `STAGING_DB_ADMIN_CONNECTION` se șterge din `staging-admin` și se adaugă din nou doar pentru o nouă rulare a `bootstrap` (de exemplu, la rotația parolelor).
- `migrate` rulează din GitHub Actions înainte de deploy și este condiționat de variabila de depozit `STAGING_DB_ENABLED`. Parola `genesis_migrator` nu ajunge niciodată pe VM. Cât timp variabila nu este `true`, `deploy.sh` refuză un deploy în care serviciile ar avea conexiuni la bază (§4.1).
- Conexiunea se face prin Supavisor în modul sesiune, pe portul 5432, cu utilizatorul `<rol>.<project-ref>` (IPv4, gratuit). Valorile `API_DB_CONNECTION` și `WORKER_DB_CONNECTION` din `.env.db` (§3) sunt opționale: cât timp sunt goale, serviciile rulează fără bază de date.
- `init` se rulează doar cu un fișier al operatorului, păstrat în afara depozitului; `deploy/init/example.json` conține doar date fictive.
- Varianta B, dacă migrarea trebuie rulată de pe VM: comenzile de mai jos rulează `migrate` și apoi `verify`, ca fluxul din GitHub Actions. Compose interpolează toate serviciile, nu doar pe cel rulat, deci primește și `.env.images` (digesturile `api` și `worker` ale ultimului deploy). Profilul `migrate` nu pornește la `up`. Credențialul se citește de la tastatură, fără ecou, deci nu ajunge în istoricul shell-ului, nici într-un fișier, și se șterge din sesiune la final.

```bash
cd /opt/genesis/deploy/compose
export MIGRATOR_DIGEST=sha256:<digest>
read -rs MIGRATOR_DB_CONNECTION && export MIGRATOR_DB_CONNECTION   # șirul de conexiune genesis_migrator
docker compose -f compose.staging.yml --env-file .env.staging --env-file .env.images --profile migrate run --rm migrator
docker compose -f compose.staging.yml --env-file .env.staging --env-file .env.images --profile migrate run --rm migrator verify
unset MIGRATOR_DB_CONNECTION
```

## 4.3 Mediile GitHub

Secretele de staging (lista completă în §5.1) stau în două medii GitHub, ambele restrânse la ramura `main` (*Deployment branches*: „Selected branches” = `main`), deci o rulare de pe altă ramură nu le primește. Job-urile care le folosesc au în plus garda `if: github.ref == 'refs/heads/main'`.

- `staging`: folosit de job-ul `deploy-staging` din `main.yml`, care rulează automat după fiecare integrare în `main`, fără aprobare. Conține doar ce are nevoie deployul: cheia SSH și amprenta VM-ului și conexiunea `genesis_migrator` pentru `migrate` și `verify`. Valorile Supabase ale testelor de fum sunt secrete de depozit, pentru că le folosește și fluxul `keep-warm`, care nu are mediu.
- `staging-admin`: folosit doar de fluxul manual `db-bootstrap`, cu un recenzent obligatoriu (fiecare rulare așteaptă aprobarea). Conține conexiunea de administrare (`postgres`), cele trei parole de rol, conexiunea `genesis_migrator` pentru `init` și fișierul `init`. Job-ul `deploy-staging` nu poate citi niciodată credențialul de administrare.

Ambele job-uri care ating baza de date folosesc același grup de concurență, `staging-db`, deci un `bootstrap` (de exemplu, o rotație de parole) nu se suprapune cu `migrate`, `verify` sau verificările unui deploy.

## 5. Valorile de predat pentru planul 13

| Valoare | Ce este |
| --- | --- |
| `STAGING_HOST` | adresa IPv4 a VM-ului |
| `STAGING_SSH_USER` | `deploy` |
| calea cheii private de deploy | pe calculatorul tău (de exemplu `~/.ssh/genesis-staging-deploy`); o încarcă agentul ca secret |
| `STAGING_SSH_KNOWN_HOSTS` | ieșirea `ssh-keyscan -t ed25519 <IP>` |
| `API_HOST` | `api.genesis-schedule.app` |
| `ACME_EMAIL` | adresa de e-mail pentru Let's Encrypt |

Deployul se activează setând variabila de depozit `STAGING_ENABLED` la `true`; până atunci job-ul este sărit și rularea rămâne verde.

## 5.1 Secretele și variabilele GitHub

| Nume | Tip | Unde | Folosit de |
| --- | --- | --- | --- |
| `STAGING_ENABLED` | variabilă | depozit | activează job-ul `deploy-staging` |
| `STAGING_DB_ENABLED` | variabilă | depozit | activează `migrate` și `verify` înainte de deploy; transmisă și lui `deploy.sh` (§4.1) |
| `STAGING_HOST`, `STAGING_SSH_USER`, `API_HOST` | variabile | depozit | `deploy-staging` |
| `STAGING_SSH_KEY`, `STAGING_SSH_KNOWN_HOSTS` | secrete | mediul `staging` | `deploy-staging` (SSH spre VM) |
| `STAGING_DB_MIGRATOR_CONNECTION` | secret | mediile `staging` și `staging-admin` | `migrate` și `verify` (`deploy-staging`); `init` (`db-bootstrap`) |
| `SUPABASE_URL`, `SUPABASE_PUBLISHABLE_KEY` | secrete | depozit | testele de fum ale `deploy-staging` (fără `SUPABASE_URL` eșuează orice deploy, chiar cu `STAGING_DB_ENABLED` oprit) și `keep-warm` |
| `STAGING_DB_ADMIN_CONNECTION` | secret | mediul `staging-admin` | `bootstrap`; se șterge după pregătire (§4.2) |
| `STAGING_DB_MIGRATOR_PASSWORD`, `STAGING_DB_API_PASSWORD`, `STAGING_DB_WORKER_PASSWORD` | secrete | mediul `staging-admin` | `bootstrap` (setează parolele rolurilor) |
| `STAGING_INIT_JSON` | secret | mediul `staging-admin` | `init`; lipsa lui sare pasul, cu rularea verde |

Ambele medii sunt restrânse la ramura `main`; `staging-admin` are în plus un recenzent obligatoriu (§4.3).

**Rotația parolelor.** Parola `genesis_migrator` apare de două ori: în `STAGING_DB_MIGRATOR_PASSWORD` și în șirul `STAGING_DB_MIGRATOR_CONNECTION`, care există în ambele medii. La rotație se actualizează toate trei valorile, apoi se rulează `bootstrap`; altfel, `migrate` și `init` eșuează cu credențialul vechi. Parolele `genesis_api` și `genesis_worker` apar și în `.env.db` de pe VM, care se actualizează în aceeași fereastră, urmată de un deploy.

## 6. Riscuri și evoluție

Cheia de deploy dă drepturi Docker pe un VM de staging fără date de producție; dacă se pierde, se rotește. Planurile plătite (Vercel Pro, Supabase Pro) se iau înainte de Faza 17, nu în Faza 1.
