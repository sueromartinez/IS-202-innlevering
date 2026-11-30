# Drift: slik starter du løsningen

Denne siden viser hvordan sensor (eller andre) får nettsiden til å kjøre, hvilke brukere som
finnes, og hva man gjør hvis noe går galt.

## Du trenger

- **Docker Desktop** (må være startet)
- **Git** for å hente koden
- **.NET SDK 10**, bare hvis du vil kjøre testene uten Docker

## 1. Lag .env-filen

Passordene ligger i en fil som heter `.env`. Den er ikke i Git, så den må lages på hver PC.
Kjør dette i mappen der `docker-compose.yml` ligger:

```powershell
Copy-Item .env.example .env
```

Åpne `.env` og fyll inn to passord du finner på selv:

```
MARIADB_PASSWORD=EtPassord123
MARIADB_ROOT_PASSWORD=EtAnnetPassord456
```

Resten har ferdige verdier:

- `ADMIN_EMAIL` og `ADMIN_PASSWORD`: admin-brukeren (`admin@beredskap.no` / `Admin123!`)
- `PUBLIC_ACTOR_PASSWORD`: passord til `offentlig@beredskap.no` (`Test123!`)
- `SAMI_PROVIDER`: AI-modellen Sami bruker (`Ollama` eller `Claude`)
- `ANTHROPIC_API_KEY`: trengs bare hvis `SAMI_PROVIDER=Claude`

Passordene brukes bare første gang brukerne lages. Endrer du dem senere, må databasen
nullstilles (se steg 4).

## 2. Start

```powershell
docker compose up --build
```

Nettsiden er klar når loggen viser `Now listening on`. Første gang tar det et par minutter.

- **Nettsiden:** http://localhost:8080
- **Mailpit** (all e-post og alle innloggingskoder): http://localhost:8025

Databasen og tabellene lages automatisk. Du trenger ikke gjøre noe med databasen selv.
Sami (AI-assistenten) virker først når AI-modellen er lastet ned (ca. 4–5 GB). Resten av
nettsiden virker med en gang.

## 3. Brukere

Disse brukerne lages automatisk første gang:

- **Admin:** `admin@beredskap.no` / `Admin123!`
- **Offentlig aktør:** `offentlig@beredskap.no` / `Test123!`
- **Frivillig (demo):** `frivillig@beredskap.no` / `Test123!`
- **Bedrift (demo):** `entreprenor@beredskap.no` / `Test123!`

**Admin og nye brukere må skrive inn en kode ved innlogging.** Koden finner du i Mailpit:
http://localhost:8025

**Nye brukere** kan registrere seg på forsiden. De får en bekreftelseslenke i Mailpit og blir
alltid frivillige. Offentlige aktører kan bare lages av admin, under «Brukere».

## 4. Stoppe og nullstille

- `docker compose down` stopper alt. Dataene beholdes.
- `docker compose down -v` stopper alt og sletter databasen. Neste start begynner helt på nytt.
- `docker compose logs -f app` viser loggen til nettsiden (nyttig ved feil).

## 5. Kjøre testene

```powershell
dotnet test FirstWebAppInDocker.Tests
```

Uten .NET installert, eller hvis Windows blokkerer testene, kan du kjøre dem i Docker:

```powershell
docker run --rm -v "${PWD}:/src" -w /src mcr.microsoft.com/dotnet/sdk:10.0 dotnet test FirstWebAppInDocker.Tests
```

To integrasjonstester trenger en ekte MariaDB og hoppes over vanligvis. Slik kjører du dem:

```powershell
docker compose -f docker-compose.integration.yml up -d
$env:BEREDSKAP_RUN_MARIADB_TESTS = "1"
$env:BEREDSKAP_TEST_DB_PASSWORD = "<samme som MARIADB_PASSWORD i .env>"
dotnet test FirstWebAppInDocker.Tests --filter Category=Integration
```

Resultatene står i [testing.md](testing.md).

## 6. Hvis noe går galt

- **«Sett MARIADB_PASSWORD i .env»:** `.env` mangler eller er ikke fylt ut. Se steg 1.
- **«Access denied» i loggen:** databasen ble laget med andre passord før. Kjør
  `docker compose down -v`.
- **Port 8080, 3307 eller 8025 er opptatt:** lukk programmet som bruker porten.
- **Kommer ikke inn som admin:** husk koden fra Mailpit. Er passordet endret i `.env`, kjør
  `docker compose down -v`.
- **Sami svarer «ikke tilgjengelig»:** AI-modellen lastes fortsatt ned. Vent litt.
- **«En programkontrollpolicy har blokkert denne filen» ved `dotnet test`:** Windows (Smart App
  Control) blokkerer testfilen. Koden er i orden. Kjør testene i Docker (steg 5), og kjør
  `dotnet restore` etterpå.
- **Rare data etter mye testing:** `docker compose down -v` og start på nytt.
