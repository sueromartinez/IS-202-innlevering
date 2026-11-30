# Sikkerhet

## Innlogging og kontoer

- **Passord lagres hashet, aldri som tekst.** Beskytter mot lekkasje av passord. (`Program.cs`)
- **Kontoen låses i 10 minutter etter 5 feil passord.** Beskytter mot gjetting. (`Program.cs`)
- **Kode på e-post ved innlogging (tofaktor).** Beskytter mot stjålne passord.
  (`TwoFactorController.cs`)
- **E-posten må bekreftes før kontoen virker.** Beskytter mot falske kontoer.
  (`EmailVerificationController.cs`)
- **Samme feilmelding om e-posten finnes eller ikke.** Ingen kan finne ut hvem som har konto.
  (`AccountController.cs`)
- **Nye brukere blir alltid frivillige.** Ingen kan gi seg selv mer tilgang.
  (`AccountController.cs`)

## Tilgang til data

- **Hver side sjekker rollen med `[Authorize]`.** Frivillige kommer ikke inn på adminsider.
  (alle controllere)
- **Man ser og endrer bare egne ressurser og behov.** Andres data gir 404.
  (`ResourceController.cs`, `NeedController.cs`)
- **Kontaktinfo vises først etter bekreftelse.** Beskytter personopplysninger.
  (`RequestController.cs`)
- **To personer kan ikke booke samme ressurs samtidig.** Hindrer dobbeltbooking.
  (`AssignmentService.cs`)

## Angrep mot nettsiden

- **CSRF-token på alle skjemaer.** En annen nettside kan ikke sende skjema på dine vegne.
- **EF Core sender verdier som parametere.** Beskytter mot SQL-injection.
- **Razor viser all tekst som tekst.** Beskytter mot XSS (kode skrevet inn i tekstfelt).
- **Skjemaer bruker ViewModels.** Man kan ikke sende inn felt man ikke skal kunne endre.
- **Sikkerhetsheadere i alle svar.** Blant annet kan siden ikke legges inni en annen side.
  (`Program.cs`)
- **CSV-eksporten er beskyttet.** Formler kjøres ikke når filen åpnes i Excel.
  (`ReportService.cs`)

## Drift og AI

- **Passord og nøkler ligger i `.env`,** som ikke er i Git.
- **Databasen er bare tilgjengelig fra egen maskin.** (`docker-compose.yml`)
- **Aktivitetslogg** over innlogginger og endringer. (`Services/AuditLog.cs`)
- **Sami får bare verktøyene rollen har lov til,** og en ukjent rolle får ingen.
  Sami lagrer og sender aldri noe selv, og får aldri kontaktinfo. (`Services/Ai/SamiTools.cs`)

## Det som ikke er gjort ennå

- Content-Security-Policy er ikke slått på.
- Lokalt kjører nettsiden uten HTTPS. I ekte drift må den kjøre med HTTPS.
- SMS er bare simulert.
