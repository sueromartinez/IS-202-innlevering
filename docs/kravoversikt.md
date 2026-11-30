# Kravoversikt

Her står hvor hvert krav i oppgaven er løst. Kravnummeret står også øverst i kodefilene
(«Oppgavekrav: …»).

| # | Krav | Hvor |
|---|---|---|
| 1 | .NET MVC + MariaDB i Docker | `docker-compose.yml`, `Dockerfile`, `Program.cs` |
| 2 | Dokumentasjon i koden og readme | Forklaring øverst i hver fil, `readme.md`, `docs/` |
| 3 | Oppsett for sensor | [drift.md](drift.md) |
| 4 | Ferdige brukere og registrering | [drift.md – Brukere](drift.md#3-brukere), `Data/IdentitySeeder.cs` |
| 5 | Arkitektur, funksjoner, navigasjon og sikkerhet | [arkitektur.md](arkitektur.md), [brukerveiledning.md](brukerveiledning.md), [sikkerhet.md](sikkerhet.md) |
| 6 | Tester og resultater | [testing.md](testing.md) |
| 7 | App og database i Docker, koblet sammen | `docker-compose.yml`, `ApplicationDbContext.cs` |
| 8 | Registrere ny bruker | `AccountController.Register`, tabellen `AspNetUsers` |
| 9 | Logge inn og legge til, endre og slette ressurs | `AccountController.Login`, `TwoFactorController`, `ResourceController` |
| 10 | Funksjonene oppdragsgiver ønsket | Behov, matching, forespørsler, varsler, rapport, admin og Sami |
| 11 | Kart i skjema | `Views/Resource/RegisterResource.cshtml`, `Views/Need/RegisterNeed.cshtml`, `wwwroot/js/kartverket.js` |
| 12 | Tilpasset mobil | CSS i `wwwroot/css/`, mobilmeny i `_PortalHeader.cshtml` |
| 13 | Oversikt over ressurser | `Views/Resource/ResourceOverview.cshtml`, `Views/Home/Dashboard.cshtml` |
| 14 | Sikkerhet | [sikkerhet.md](sikkerhet.md) |
| 15 | Enhets-, system-, sikkerhets- og brukervennlighetstesting | `FirstWebAppInDocker.Tests/`, [testing.md](testing.md) |
| 16 | Dokumentasjon i GitHub | [drift.md](drift.md), [arkitektur.md](arkitektur.md), [testing.md](testing.md) |
| 17 | Dokumentasjon i koden | Alle kodefiler, felles stil i [kodestil.md](kodestil.md) |
| 18 | Controller, ViewModel og View | `controllers/`, `ViewModels/`, `Views/` |
| 19 | Innhold som hentes fra serveren uten ny side | Sami-chatten, varselklokka, «Sjekk e-posten din» |
| 20 | GET og POST | Alle controllere: GET viser sider, POST tar imot skjemaer |
| 21 | Skjema → data vises på en annen side | «Registrer ressurs» → «Mine ressurser». «Registrer behov» → «Behov». |
| 22 | Kart i skjema → vises på en annen side | Punktet fra «Registrer ressurs» vises på kartet i «Ressurser» og på dashbordet |
| 23 | Dokumentasjon i GitHub | Se 16 |
| 24 | Dokumentasjon i koden | Se 17 |
