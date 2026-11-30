/*
    TwoFactorController.cs – tofaktor-innlogging

    Hva filen gjør: Andre steg av innloggingen: riktig passord → en 6-sifret kode sendes på
    e-post → brukeren skriver den inn → først da er man logget inn. Tofaktor slås på automatisk
    når e-posten bekreftes.
    Hvorfor e-post: enklest for brukerne og krever ingen ekstra app. En autentiseringsapp hadde
    vært enda sikrere.

    På nettsiden: Siden «Skriv inn kode» med knappen «Send ny kode».

    Oppgavekrav: 8, 9, 14
*/

using System.Globalization;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using FirstWebAppInDocker.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FirstWebAppInDocker.Controllers;

/*
    Håndterer e-postbasert tofaktorautentisering etter at
    brukerens passord er godkjent av ASP.NET Core Identity.
*/
public class TwoFactorController : Controller
{
    #region Felt og konstruktør

    /*
        Hvor lenge man må vente før «Send ny kode» virker igjen. Begrep: const betyr at verdien er
        fast og aldri endres mens appen kjører.
    */
    private const long ResendCooldownSeconds = 60;

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly SignInManager<ApplicationUser> _signInManager;

    // Sender koden på e-post. Lokalt havner e-posten i Mailpit (http://localhost:8025).
    private readonly IEmailCodeSender _emailSender;

    private readonly ILogger<TwoFactorController> _logger;

    /*
        Oppretter kontrolleren med Identity, e-posttjenesten
        og logging.

        userManager:
        Administrerer Identity-brukere og tofaktortokener.

        signInManager:
        Håndterer autentisering og tofaktorinnlogging.

        emailSender:
        Sender sikkerhetskoder til brukerens e-postadresse.

        logger:
        Logger feil og relevante sikkerhetshendelser.
    */
    public TwoFactorController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        IEmailCodeSender emailSender,
        ILogger<TwoFactorController> logger)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _emailSender = emailSender;
        _logger = logger;
    }

    #endregion

    #region Tofaktorinnlogging

    /*
        GET /TwoFactor/Login
        Viser tofaktorskjemaet og sender en sikkerhetskode
        ved første besøk i den pågående innloggingsflyten.

        Returnerer:
        Tofaktorskjemaet eller en omdirigering til forsiden.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Login()
    {
        /*
            Identity oppretter en midlertidig tofaktorkontekst
            etter at brukeren har oppgitt riktig passord.
        */
        ApplicationUser? user =
            /*
                Henter brukeren som skrev riktig passord på forsiden. Identity har husket hen i en
                midlertidig cookie. Er den borte, er det ingen innlogging på gang.
            */
            await _signInManager
                .GetTwoFactorAuthenticationUserAsync();

        if (user is null)
        {
            // Ingen innlogging på gang: tilbake til forsiden.
            return RedirectToAction("Index", "Home");
        }

        // Ikke send nye koder mens kontoen er låst.
        if (await _userManager.IsLockedOutAsync(user))
        {
            ModelState.AddModelError(
                string.Empty,
                "Kontoen er midlertidig låst " +
                "etter for mange feilaktige forsøk.");

            // Viser siden med kodefeltet og feilmeldingen, men sender ingen ny kode.
            return View(new TwoFactorLoginViewModel());
        }

        /*
            Forhindre ny utsending ved oppdatering av siden.

            Session husker om vi allerede har sendt kode til denne brukeren. Trykker man F5, skal
            det ikke komme en ny e-post hver gang.
        */
        string? previouslySentTo =
            HttpContext.Session.GetString(SessionKeys.TwoFactorEmailSentToUser);

        if (!string.Equals(previouslySentTo, user.Id, StringComparison.Ordinal))
        {
            // Første besøk: lag og send en 6-sifret kode (se hjelpemetoden lenger ned).
            await SendEmailCodeAsync(user);
        }

        // På nettsiden: «Skriv inn koden vi sendte til e-posten din».
        return View(new TwoFactorLoginViewModel());
    }

    /*
        POST /TwoFactor/Login
        Validerer brukerens tofaktorkode gjennom Identity
        og oppretter innloggingssesjonen ved godkjent kode.

        model:
        Skjemadata som inneholder sikkerhetskoden.

        Returnerer:
        Dashboard ved godkjent innlogging, ellers
        tofaktorskjemaet med en feilmelding.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Login(TwoFactorLoginViewModel model)
    {
        ApplicationUser? user =
            // Samme sjekk som over: er det en innlogging på gang?
            await _signInManager
                .GetTwoFactorAuthenticationUserAsync();

        if (user is null)
        {
            return RedirectToAction("Index", "Home");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Tomt kodefelt.
        if (string.IsNullOrWhiteSpace(model.Code))
        {
            ModelState.AddModelError(nameof(model.Code), "Skriv inn sikkerhetskoden.");

            return View(model);
        }

        // Bare bekreftede e-postadresser kan brukes.
        if (!await _userManager.IsEmailConfirmedAsync(user))
        {
            ModelState.AddModelError(string.Empty, "E-postadressen er ikke bekreftet.");

            return View(model);
        }

        /*
            AccountController lagrer Husk meg-valget etter
            godkjent passord. Manglende verdi gir false.

            Leser «Husk meg»-valget som AccountController lagret i Session. Er det borte, blir det
            false.
        */
        bool rememberMe =
            string.Equals(
                HttpContext.Session.GetString(SessionKeys.PendingTwoFactorRememberMe),
                "true",
                StringComparison.Ordinal);

        /*
            Identity validerer koden og håndterer
            mislykkede forsøk og kontolåsing.

            rememberClient er false fordi en ny
            innlogging fortsatt skal kreve tofaktor.
        */
        Microsoft.AspNetCore.Identity.SignInResult result =
            // Identity sjekker koden. Feil kode teller som et feilforsøk, akkurat som feil passord.
            await _signInManager.TwoFactorSignInAsync(
                /*
                    Hvilken kodetype som brukes: e-postkoder, som lages av
                    Services/UniqueEmailTokenProvider.cs.
                */
                TokenOptions.DefaultEmailProvider,
                // Fjerner mellomrom, i tilfelle koden ble limt inn med et mellomrom.
                model.Code.Trim(),
                // true betyr at man forblir innlogget etter at nettleseren lukkes («Husk meg»).
                isPersistent: rememberMe,
                rememberClient: false);

        // For mange feil koder: kontoen er låst i 10 minutter.
        if (result.IsLockedOut)
        {
            await this.AuditAsync(
                AuditActions.LoginFailed,
                "Kontoen ble låst under tofaktorinnlogging",
                user.Id,
                user.Email);

            ModelState.AddModelError(
                string.Empty,
                "Kontoen er midlertidig låst " +
                "etter for mange feilaktige forsøk.");

            return View(model);
        }

        // Feil eller utløpt kode (koden virker i 5 minutter og bare én gang).
        if (!result.Succeeded)
        {
            await this.AuditAsync(
                AuditActions.LoginFailed,
                "Feil eller utløpt tofaktorkode",
                user.Id,
                user.Email);

            ModelState.AddModelError(
                nameof(model.Code),
                "Ugyldig eller utløpt sikkerhetskode. " +
                "Prøv igjen.");

            return View(model);
        }

        /*
            Identity har nå opprettet autentiseringscookien.
            Portalens eksisterende sesjonsdata opprettes
            først etter vellykket tofaktorinnlogging.

            Riktig kode: nå er brukeren logget inn. Navn og rolle legges i Session.
        */
        await CreateLegacySessionAsync(user);

        await this.AuditAsync(
            AuditActions.Login,
            "Innlogging med tofaktorkode",
            user.Id,
            user.Email);

        // På nettsiden: brukeren havner på dashbordet.
        return RedirectToAction("Dashboard", "Home");
    }

    #endregion

    #region Send kode

    /*
        POST /TwoFactor/ResendCode
        «Send ny kode». Begrenset, så ingen kan bruke knappen til å fylle noens innboks.

        Sender en ny tofaktorkode når ventetiden mellom
        utsendingene er utløpt.

        Returnerer:
        Omdirigering til tofaktorskjemaet eller skjemaet
        med en feilmelding.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> ResendCode()
    {
        ApplicationUser? user =
            // Knappen «Send ny kode» virker bare midt i en innlogging.
            await _signInManager
                .GetTwoFactorAuthenticationUserAsync();

        if (user is null)
        {
            return RedirectToAction("Index", "Home");
        }

        // Låste kontoer får ingen ny kode.
        if (await _userManager.IsLockedOutAsync(user))
        {
            ModelState.AddModelError(
                string.Empty,
                "Kontoen er midlertidig låst. " +
                "Du kan ikke be om en ny kode ennå.");

            /*
                Viser kodesiden igjen med feilmeldingen. "Login" betyr at vi bruker
                Views/TwoFactor/Login.
            */
            return View("Login", new TwoFactorLoginViewModel());
        }

        /*
            Begrens gjentatte e-postutsendinger innenfor
            den samme innloggingssesjonen.
        */
        if (IsWithinCooldown(user))
        {
            ModelState.AddModelError(
                string.Empty,
                "Du må vente minst 60 sekunder " +
                "før du kan be om en ny kode.");

            return View("Login", new TwoFactorLoginViewModel());
        }

        // Lager og sender en ny kode. Den gamle slutter å virke.
        bool sent = await SendEmailCodeAsync(user);

        if (!sent)
        {
            return View("Login", new TwoFactorLoginViewModel());
        }

        /*
            TempData brukes fordi meldingen skal overleve
            omdirigeringen tilbake til tofaktorskjemaet.
        */
        TempData["TwoFactorSuccess"] = "En sikkerhetskode er sendt til e-posten din.";

        // Tilbake til kodesiden, med den grønne meldingen «En sikkerhetskode er sendt».
        return RedirectToAction(nameof(Login));
    }

    /*
        Genererer en tofaktorkode gjennom Identity og
        sender den til brukerens bekreftede e-postadresse.

        user:
        Brukeren som venter på tofaktorautentisering.

        Returnerer:
        True dersom e-posttjenesten godtok utsendingen,
        ellers false.
    */
    private async Task<bool> SendEmailCodeAsync(ApplicationUser user)
    {
        // Koden sendes bare til en bekreftet e-postadresse.
        string? email = await _userManager.GetEmailAsync(user);

        if (string.IsNullOrWhiteSpace(email) || !await _userManager.IsEmailConfirmedAsync(user))
        {
            ModelState.AddModelError(
                string.Empty,
                "Kontoen har ikke en bekreftet " +
                "e-postadresse.");

            return false;
        }

        /*
            Kontroller også kontolåsing her, slik at
            hjelpemetoden ikke kan sende koder til låste kontoer.
        */
        if (await _userManager.IsLockedOutAsync(user))
        {
            ModelState.AddModelError(
                string.Empty,
                "Kontoen er midlertidig låst. " +
                "Sikkerhetskoden kunne ikke sendes.");

            return false;
        }

        /*
            Bruk den registrerte Identity-tokenleverandøren.
            Koden lagres ikke i sesjonen eller applikasjonsloggen.
        */
        string code =
            /*
                Lager en ny 6-sifret kode. Selve kodelagingen skjer i
                Services/UniqueEmailTokenProvider.cs.
            */
            await _userManager.GenerateTwoFactorTokenAsync(user, TokenOptions.DefaultEmailProvider);

        if (string.IsNullOrWhiteSpace(code))
        {
            _logger.LogWarning("Kunne ikke generere tofaktorkode for bruker {UserId}.", user.Id);

            ModelState.AddModelError(string.Empty, "Kunne ikke generere sikkerhetskode.");

            return false;
        }

        try
        {
            // Sender koden. Lokalt havner den i Mailpit.
            await _emailSender.SendCodeAsync(email, code);
        }
        catch (Exception exception)
        {
            // Logg feilen, men aldri sikkerhetskoden.
            _logger.LogError(
                exception,
                "Kunne ikke sende tofaktorkode for bruker {UserId}.",
                user.Id);

            ModelState.AddModelError(
                string.Empty,
                "Kunne ikke sende sikkerhetskoden. " +
                "Prøv igjen senere.");

            return false;
        }

        /*
            Registrer utsending først etter at e-posttjenesten
            har godtatt meldingen.

            Husker hvem koden ble sendt til...
        */
        HttpContext.Session.SetString(SessionKeys.TwoFactorEmailSentToUser, user.Id);

        HttpContext.Session.SetString(
            /*
                ...og når (som sekunder siden 1970, et vanlig tidsformat kalt Unix-tid). Brukes til
                60-sekunders ventetiden.
            */
            SessionKeys.TwoFactorEmailLastSentUtc,
            DateTimeOffset.UtcNow
                .ToUnixTimeSeconds()
                .ToString(CultureInfo.InvariantCulture));

        return true;
    }

    /*
        Kontrollerer om en kode ble sendt til samme bruker
        i løpet av de siste 60 sekundene.

        user:
        Brukeren som ber om en ny sikkerhetskode.

        Returnerer:
        True dersom ventetiden ikke er utløpt,
        ellers false.
    */
    private bool IsWithinCooldown(ApplicationUser user)
    {
        /*
            Ble det sendt kode til denne brukeren i denne nettleseren? Hvis ikke, er det ingen
            ventetid.
        */
        string? sentToUser =
            HttpContext.Session.GetString(SessionKeys.TwoFactorEmailSentToUser);

        if (!string.Equals(sentToUser, user.Id, StringComparison.Ordinal))
        {
            return false;
        }

        string? storedTime = HttpContext.Session.GetString(SessionKeys.TwoFactorEmailLastSentUtc);

        /*
            Gjør teksten i Session om til et tall. TryParse gir false i stedet for å krasje hvis
            teksten er ødelagt.
        */
        if (!long.TryParse(
            storedTime,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out long lastSentUnixTime))
        {
            return false;
        }

        long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        // Hvor mange sekunder siden forrige kode.
        long secondsSinceLastSend = now - lastSentUnixTime;

        // true betyr «vent litt til». Sjekken >= 0 beskytter mot rare klokkeslett i fremtiden.
        return secondsSinceLastSend >= 0
            && secondsSinceLastSend < ResendCooldownSeconds;
    }

    #endregion

    #region Hjelpemetoder

    /*
        Oppretter sesjonsverdiene som eksisterende dashboard-
        og profilfunksjoner bruker etter vellykket innlogging.

        user:
        Den ferdig autentiserte Identity-brukeren.

        Returnerer:
        En oppgave som fullføres når sesjonen er oppdatert.
    */
    private async Task CreateLegacySessionAsync(ApplicationUser user)
    {
        // Henter rollene til brukeren fra databasen.
        IList<string> roles = await _userManager.GetRolesAsync(user);

        /*
            Samme utfylling av Session som ved vanlig innlogging (Services/UserSession.cs), så
            menyen viser riktig navn og rolle.
        */
        UserSession.Fill(HttpContext.Session, user, UserRoles.PrimaryRole(roles));
    }

    #endregion
}
