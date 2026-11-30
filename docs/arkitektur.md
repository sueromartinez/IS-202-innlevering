# Arkitektur

## Oversikt

Nettsiden er laget med ASP.NET Core MVC (.NET 10) og bruker MariaDB som database. Alt kjører i
Docker og startes med én kommando (`docker compose up --build`).

```
           Nettleser (sidene, kartet og Sami-chatten)
                              │
                              ▼
        ASP.NET Core-appen (containeren "app")
        Controllers → Services → Database (EF Core)
            │                │                │
            ▼                ▼                ▼
        MariaDB          Mailpit         Ollama / Claude
       (databasen)       (e-post)        (AI-en til Sami)
```

## Mappene i prosjektet

- `controllers/`: tar imot klikk og skjemaer, sjekker tilgang og velger hvilken side som vises
- `ViewModels/`: det et skjema eller en side trenger, og reglene for utfylling
- `Views/`: sidene brukeren ser (`.cshtml`)
- `Models/`: det som lagres i databasen (ressurser, behov, forespørsler, varsler, brukere)
- `Data/`: koblingen til databasen og eksempeldata
- `Services/`: reglene for matching, forespørsler, varsler, rapporter og Sami
- `Migrations/`: endringer i databasen, kjøres automatisk ved oppstart
- `wwwroot/`: CSS, JavaScript og bilder
- `FirstWebAppInDocker.Tests/`: de automatiske testene

## Datamodell

```
Bruker  1───*  Ressurs
Bruker  1───*  Behov
Behov   1───*  Forespørsel  *───1  Ressurs
Bruker  1───*  Varsel
```

En forespørsel kobler et behov til en ressurs. Den har egen status: Sendt → Bekreftet,
Avslått eller Avbrutt.

## Hvorfor vi valgte som vi gjorde

- **MVC med sider laget på serveren:** enkelt, og validering og CSRF-beskyttelse er innebygd.
- **EF Core og migrasjoner:** databasen bygges automatisk og er med i Git.
- **ASP.NET Core Identity:** ferdig og testet løsning for passord, roller og innlogging.
- **Services:** samme regler brukes av nettsiden, Sami og testene.
- **Avstand regnes ut i C#:** raskt nok for vår mengde data.
- **Leaflet og Kartverket:** gratis og har norske kart.
- **Sami bruker verktøy:** svarene bygger på ekte data, og mennesket bekrefter alt.

## Eksempel: fra skjema til visning

1. Frivillig åpner **Registrer ressurs** og setter et punkt i kartet.
2. Trykker **Registrer ressurs**. Controlleren sjekker skjemaet og lagrer ressursen i MariaDB.
3. Brukeren sendes videre til **Oversikt** (dashbordet).
4. Ressursen vises nå i **Mine ressurser**, på dashbordet og på **Finn ressurser** for offentlige
   aktører, sortert etter avstand.

Mer om matching og Sami: [sami-og-matching.md](sami-og-matching.md).
