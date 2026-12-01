# Testing

Vi har testet løsningen på fire måter:

1. **Automatiske tester:** kode som tester koden (xUnit)
2. **Systemtester:** vi klikker gjennom hele nettsiden
3. **Sikkerhetstester:** vi prøver å gjøre ting man ikke skal få lov til
4. **Brukervennlighetstest:** andre personer prøver nettsiden

## 1. Automatiske tester

Testene ligger i `FirstWebAppInDocker.Tests/`. Slik kjører du dem: se
[drift.md](drift.md#5-kjøre-testene).

**Resultat 30.11.2026:** 326 bestått, 0 feilet, 2 hoppet over.

De 2 som hoppes over, er integrasjonstester som trenger en ekte MariaDB-database. De kjøres
bare når `BEREDSKAP_RUN_MARIADB_TESTS=1` er satt.

**Hva testene sjekker:**

- **Innlogging og konto:** feil passord, låst konto, tofaktorkode virker bare én gang,
  ødelagte e-postlenker avvises.
- **Ressurser:** utfylling av skjema, frivillige ser bare egne ressurser.
- **Behov:** bare eieren kan endre eller slette et behov.
- **Matching og forespørsler:** nærmeste ressurs kommer først, kontaktinfo vises først etter
  bekreftelse.
- **Dashbord og rapport:** riktige tall per rolle, trygg CSV-eksport.
- **Administrator:** bare admin har tilgang, admin kan ikke deaktivere seg selv.
- **Sami (AI):** hver rolle får bare sine verktøy, AI-en får aldri kontaktinfo.
- **Samtidighet (MariaDB):** to personer kan ikke booke samme ressurs samtidig.

## 2. Systemtester

Nettsiden kjøres med `docker compose up --build` og testes på http://localhost:8080.

- **S1 Starte med tom database.** Forventet: admin og eksempeldata lages automatisk.
  Resultat:
- **S2 Registrere ny bruker.** Forventet: bekreftelses-e-post kommer i Mailpit.
  Resultat:
- **S3 Logge inn med tofaktor.** Forventet: kode kommer i Mailpit, man kommer inn.
  Resultat:
- **S4 Registrere ressurs med punkt i kartet.** Forventet: vises i «Mine ressurser» og på kartet.
  Resultat:
- **S5 Endre og slette egen ressurs.** Forventet: endringen lagres, ressursen slettes.
  Resultat:
- **S6 Registrere to behov i ett skjema.** Forventet: begge vises under «Behov».
  Resultat:
- **S7 Finne ressurser og sende forespørsel.** Forventet: nærmeste først, frivillig får varsel.
  Resultat:
- **S8 Frivillig bekrefter forespørsel.** Forventet: ressurs blir Opptatt, kontaktinfo vises.
  Resultat:
- **S9 Markere behov som løst.** Forventet: behov Løst, ressurs Tilgjengelig igjen.
  Resultat:
- **S10 Rapport og CSV-eksport.** Forventet: filen åpnes i Excel.
  Resultat:
- **S11 Be Sami registrere et aggregat.** Forventet: utkast vises, lagres først etter klikk.
  Resultat:
- **S12 Mobilvisning.** Forventet: siden tilpasser seg smal skjerm.
  Resultat:

## 3. Sikkerhetstester

- **T1 Frivillig åpner adminsiden (`/Admin/Users`).** Forventet: «Ingen tilgang».
  Resultat:
- **T2 Frivillig åpner en annens ressurs via adressen.** Forventet: ikke funnet, ingen data.
  Resultat:
- **T3 Sende skjema uten CSRF-token.** Forventet: 400 Bad Request.
  Resultat:
- **T4 Skrive feil passord 5 ganger.** Forventet: kontoen låses i 10 minutter.
  Resultat:
- **T5 Skrive `<script>` i et tekstfelt.** Forventet: vises som tekst, kjøres ikke.
  Resultat:
- **T6 Celle som starter med `=` i CSV-eksport.** Forventet: vises som tekst i Excel.
  Resultat: bestått (automatisk test).
- **T7 Be Sami om noe rollen ikke har lov til.** Forventet: avvist.
  Resultat: bestått (automatisk test).
- **T8 Demo-innlogging i produksjon.** Forventet: 404.
  Resultat: bestått (automatisk test).
- **T9 Sjekke sikkerhetsheadere i HTTP-svaret.** Forventet: de tre headerne finnes.
  Resultat:

## 4. Brukervennlighetstest

**Slik gjorde vi det:** Personer som ikke har vært med på prosjektet, prøvde nettsiden. De fikk
noen oppgaver og sa høyt hva de tenkte mens de løste dem. Én av oss så på og noterte.

**Oppgavene de fikk:**

1. Registrere seg og logge inn
2. Registrere en ressurs og sette punkt i kartet
3. Finne og endre ressursen sin
4. Registrere et behov og sende forespørsel (som offentlig aktør)
5. Svare på en forespørsel
6. Spørre Sami om hjelp

### Person 1: (hvem, f.eks. medstudent), testet som frivillig

- Klarte: å logge inn og registrere som frivillig. Fikk til å lage en ressurs. 
- Trengte hjelp med: trengte ikke hjelp med noe, annet en at adressen til vedkommende var ugyldig.
- La merke til: Bruker forsto nettsiden ganske lett, mest sansynlig fordi bruker også hadde samme oppgave. 

### Person 2: (kvinne i 30-årene), testet som offentlig aktør

- Klarte: Å registrere et behov, finne tilgjengelige ressurser på kartet og sende en forespørsel.
- Trengte hjelp med: Var usikker på hvor hun kunne se statusen på forespørselen etter at den var sendt.
- La merke til: Vedkommende syntes kartfunksjonen var enkel å bruke, men ønsket en tydeligere oversikt over sendte forespørsler.

### Person 3: (en på 60 år), testet som firvillig. 

- Klarte: Å navigere selv på nettsiden, registrere en ressurs ved bruk av sami. 
- Trengte hjelp med: Sleit med å se ikoner på kart, på grunn av fargeblindhet. 
- La merke til: Vedkommende brukte mer tid på navigering av nettsiden, brukere brukte kun telefon i hverdagen og testen ble utført på pc. 

### Person 4: (tidlig 40 år), testet som firvillig. 
- Klarte: Å lage bruker, samt registrer en ressurs uten probelmer. 
- Trengte hjelp med: Forsto ikke xp for poengsystemt.
- La merke til: Vedkommende brukte mindre tid, men sleit litt med språket på nettsiden.
### Hva vi lærte og endret

- Endret for tilpassing av fargeblindhetsmodus.
- Endret Xp til vanlig poeng i poengsystemet. 
### Person 5: (mann på 24 år), testet som frivillig

- Klarte: Å registrere en bruker, opprette en ressurs og svare på en forespørsel uten hjelp.
- Trengte hjelp med: Var usikker på forskjellen mellom tilgjengelige og opptatte ressurser.
- La merke til: Vedkommende navigerte raskt gjennom nettsiden og syntes designet var oversiktlig. Han ønsket derimot en tydeligere forklaring på ressursenes status.