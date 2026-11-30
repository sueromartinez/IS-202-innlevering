/*
    AccountController.cs – konto og innlogging

    Hva filen gjør: Innlogging, registrering av ny bruker, glemt passord, profil, utlogging og
    sletting av konto.
    Identity gjør det tekniske (sjekker passord, lagrer brukeren, lager koder). Denne
    controlleren styrer rekkefølgen og hva brukeren ser.

    På nettsiden: Innloggings- og registreringsskjemaet på forsiden, «Glemt passord», «Profil»,
    «Logg ut» og «Slett konto».

    Oppgavekrav: 8, 9, 14, 18, 20
*/

using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using FirstWebAppInDocker.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Hosting;

namespace FirstWebAppInDocker.Controllers;

/*
    Håndterer registrering, innlogging, passord, profil og kontosletting.
    Autentisering og brukeradministrasjon utføres via ASP.NET Core Identity.
*/
public class AccountController : Controller
{
    #region Felt og konstruktør

    /*
        Begrep: UserManager (fra ASP.NET Core Identity) lager, finner, endrer og sletter brukere i
        tabellen AspNetUsers.
    */
    private readonly UserManager<ApplicationUser> _userManager;

    /*
        Begrep: SignInManager logger brukeren inn og ut, sjekker passordet og lager
        innloggingscookien.
    */
    private readonly SignInManager<ApplicationUser> _signInManager;

    /*
        Forteller om appen kjører i Development (lokalt) eller Production. Brukes for å slå av
        demo-innlogging utenfor utviklingsmiljøet.
    */
    private readonly IWebHostEnvironment? _environment;

    // Sender e-post (bekreftelseslenker og passordlenker). Lokalt havner de i Mailpit.
    private readonly IEmailCodeSender? _emailSender;

    /*
        Begrep: en logger skriver meldinger til loggen (docker compose logs -f app). Vises ikke for
        brukeren.
    */
    private readonly ILogger<AccountController>? _logger;

    private readonly ApplicationDbContext? _context;

    // Oppretter kontrolleren med Identity og portalens tjenester.
    public AccountController(
        UserManager<ApplicationUser> userManager,
        SignInManager<ApplicationUser> signInManager,
        /*
            Noen avhengigheter er valgfrie, slik at testene kan lage controlleren uten e-post og
            logging.
        */
        IWebHostEnvironment? environment = null,
        IEmailCodeSender? emailSender = null,
        ILogger<AccountController>? logger = null,
        ApplicationDbContext? context = null)
    {
        _userManager = userManager;
        _signInManager = signInManager;
        _environment = environment;
        _emailSender = emailSender;
        _logger = logger;
        _context = context;
    }

    #endregion

    #region Innlogging

    /*
        POST /Account/Login – innloggingsskjemaet på forsiden.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        /*
            Begrep: ModelState er resultatet av valideringen av skjemaet (reglene i LoginViewModel).
            IsValid er false hvis for eksempel e-posten mangler.
        */
        if (!ModelState.IsValid)
        {
            /*
                Begrep: TempData lagrer en melding til neste side. Forsiden viser den som rød tekst
                over innloggingsskjemaet.
            */
            TempData["LoginError"] = "Fyll inn gyldig e-post og passord.";

            return RedirectToAction("Index", "Home");
        }

        // Trim fjerner mellomrom før og etter, i tilfelle brukeren kom borti mellomromstasten.
        string email = model.Email.Trim();

        // Slår opp brukeren i databasen. Er e-posten ukjent, blir user null.
        ApplicationUser? user = await _userManager.FindByEmailAsync(email);

        /*
            Samme feilmelding uansett om e-posten ikke finnes, passordet er feil eller kontoen
            ikke er bekreftet. Da kan ingen bruke skjemaet til å finne ut hvilke e-poster som er
            registrert.
        */
        if (user is null)
        {
            /*
                Skriver hendelsen i aktivitetsloggen (Admin → Aktivitetslogg), så admin kan se
                mislykkede innlogginger.
            */
            await this.AuditAsync(
                AuditActions.LoginFailed,
                "Ukjent e-postadresse",
                userEmailOverride: email);

            TempData["LoginError"] = "Feil e-post eller passord, eller kontoen er ikke bekreftet.";

            return RedirectToAction("Index", "Home");
        }

        // Brukeren har ikke klikket på bekreftelseslenken i e-posten ennå.
        if (!user.EmailConfirmed)
        {
            // Samme feilmelding som ved ukjent e-post eller feil passord.
            TempData["LoginError"] = "Feil e-post eller passord, eller kontoen er ikke bekreftet.";

            return RedirectToAction("Index", "Home");
        }

        // Fjerner et eventuelt gammelt «Husk meg»-valg fra et tidligere, avbrutt innloggingsforsøk.
        HttpContext.Session.Remove(SessionKeys.PendingTwoFactorRememberMe);

        Microsoft.AspNetCore.Identity.SignInResult result =
            /*
                Identity sjekker passordet og teller feil forsøk (låser etter 5). isPersistent
                er «Husk meg».
            */
            await _signInManager.PasswordSignInAsync(
                user,
                model.Password,
                isPersistent: model.RememberMe,
                lockoutOnFailure: true);

        // Riktig passord og ingen tofaktor: brukeren er logget inn.
        if (result.Succeeded)
        {
            /*
                Finner hovedrollen (admin, offentlig aktør eller frivillig). Den bestemmer hva
                menyen og dashbordet viser.
            */
            string role = await GetPrimaryRoleAsync(user);

            /*
                Lagrer navn, rolle og kontaktinfo i Session, så sidene slipper å slå dem opp i
                databasen hver gang. Begrep: Session er et lite lager på serveren som hører til én
                nettleser.
            */
            CreateSession(user, role);

            await this.AuditAsync(
                AuditActions.Login,
                $"Innlogging med passord ({role})",
                user.Id,
                user.Email);

            // På nettsiden: brukeren havner på dashbordet.
            return RedirectToAction("Dashboard", "Home");
        }

        /*
            Passordet var riktig, men brukeren har tofaktor på.
            På nettsiden: man sendes videre til siden der man skriver inn koden fra e-posten.
        */
        if (result.RequiresTwoFactor)
        {
            /*
                Husker «Husk meg»-valget til etter at koden er skrevet inn, siden innloggingen ikke
                er ferdig ennå.
            */
            HttpContext.Session.SetString(
                SessionKeys.PendingTwoFactorRememberMe,
                model.RememberMe ? "true" : "false");

            return RedirectToAction("Login", "TwoFactor");
        }

        // For mange feil passord (5): Identity har låst kontoen i 10 minutter (se Program.cs).
        if (result.IsLockedOut)
        {
            await this.AuditAsync(
                AuditActions.LoginFailed,
                "Kontoen er låst etter for mange forsøk",
                user.Id,
                user.Email);

            TempData["LoginError"] =
                "Brukeren er midlertidig låst " +
                "etter for mange feilaktige " +
                "innloggingsforsøk.";

            return RedirectToAction("Index", "Home");
        }

        // Kommer vi hit, var passordet feil. Identity har allerede telt forsøket.
        await this.AuditAsync(AuditActions.LoginFailed, "Feil passord", user.Id, user.Email);

        TempData["LoginError"] = "Feil e-post eller passord, eller kontoen er ikke bekreftet.";

        return RedirectToAction("Index", "Home");
    }

    #endregion

    #region Glemt passord

    /*
        GET /Account/ForgotPassword
        Viser skjema for å be om passordtilbakestilling.

        Returnerer: Et MVC-resultat.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ForgotPassword()
    {
        // På nettsiden: lenken «Glemt passord?» under innloggingsskjemaet åpner denne siden.
        return View(new ForgotPasswordViewModel());
    }

    /*
        POST /Account/ForgotPassword
        «Glemt passord». Lager en engangslenke og sender den på e-post. Man får samme
        melding uansett om e-posten finnes eller ikke.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Samme opprydding av e-posten som ved innlogging.
        string email = model.Email.Trim();

        ApplicationUser? user = await _userManager.FindByEmailAsync(email);

        // Samme svar uansett om e-postadressen finnes.

        if (user is null)
        {
            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        // Ubekreftede kontoer får ingen lenke, men samme svar på skjermen.
        if (!await _userManager.IsEmailConfirmedAsync(user))
        {
            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        // Uten e-posttjeneste kan vi ikke sende lenken. Vi logger det, men brukeren får samme side.
        if (_emailSender is null)
        {
            _logger?.LogWarning(
                "E-posttjenesten er ikke tilgjengelig " +
                "for tilbakestilling av passord.");

            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        /*
            Begrep: et token er en hemmelig engangskode. Identity lager den, og den slutter å virke
            når passordet er byttet.
        */
        string token = await _userManager.GeneratePasswordResetTokenAsync(user);

        // Gjør koden om til tegn som kan stå trygt i en lenke.
        string encodedToken = EmailTokenEncoding.Encode(token);

        /*
            Bygger hele lenken som står i e-posten, for eksempel
            http://localhost:8080/Account/ResetPassword?userId=...&code=...
        */
        string? resetUrl = Url.Action(
            action: nameof(ResetPassword),
            controller: "Account",
            values: new
            {
                userId = user.Id,
                code = encodedToken
            },
            protocol: Request.Scheme);

        if (string.IsNullOrWhiteSpace(resetUrl))
        {
            _logger?.LogWarning("Kunne ikke generere lenke for " + "tilbakestilling av passord.");

            return RedirectToAction(nameof(ForgotPasswordConfirmation));
        }

        /*
            Begrep: try/catch fanger feil. Går sendingen galt, krasjer ikke siden, feilen havner i
            loggen.
        */
        try
        {
            await _emailSender.SendPasswordResetAsync(email, resetUrl);
        }
        catch (Exception exception)
        {
            _logger?.LogError(
                exception,
                "Kunne ikke sende passordtilbakestilling " +
                "for bruker {UserId}.",
                user.Id);
        }

        return RedirectToAction(nameof(ForgotPasswordConfirmation));
    }

    /*
        GET /Account/ForgotPasswordConfirmation
        Viser en generell bekreftelse etter forespørsel om passordtilbakestilling.

        Returnerer: Et MVC-resultat.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ForgotPasswordConfirmation()
    {
        // På nettsiden: «Hvis e-posten finnes, har vi sendt en lenke».
        return View();
    }

    /*
        GET /Account/ResetPassword
        Viser skjema for tilbakestilling dersom lenkens parametere finnes.

        userId: Brukeridentifikator fra lenken.
        code: Kodet tilbakestillingstoken.
        Returnerer: Et MVC-resultat.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ResetPassword(string? userId, string? code)
    {
        // Mangler userId eller code i adressen, er lenken ødelagt eller klippet av.
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(code))
        {
            return BadRequest("Tilbakestillingslenken er ugyldig.");
        }

        /*
            ID og kode legges i skjulte felt i skjemaet, så de sendes med når brukeren trykker
            «Lagre».
        */
        ResetPasswordViewModel model = new ResetPasswordViewModel
        {
            UserId = userId,
            Code = code
        };

        return View(model);
    }

    /*
        POST /Account/ResetPassword
        Siden man kommer til fra lenken i e-posten. Koden må være gyldig og ikke utløpt.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Finner brukeren ut fra ID-en som sto i lenken.
        ApplicationUser? user = await _userManager.FindByIdAsync(model.UserId);

        if (user is null)
        {
            ModelState.AddModelError(
                string.Empty,
                "Lenken er ugyldig eller utløpt. " +
                "Be om en ny tilbakestillingslenke.");

            return View(model);
        }

        /*
            Gjør lenkekoden tilbake til det tokenet Identity laget (se
            Services/EmailTokenEncoding.cs). null betyr at koden er ødelagt.
        */
        string? token = EmailTokenEncoding.Decode(model.Code);

        if (token is null)
        {
            ModelState.AddModelError(string.Empty, "Tilbakestillingslenken er ugyldig.");

            return View(model);
        }

        IdentityResult result =
            // Identity sjekker tokenet og passordkravene, og lagrer det nye passordet som hash.
            await _userManager.ResetPasswordAsync(user, token, model.NewPassword);

        if (!result.Succeeded)
        {
            // Går gjennom hver feil og viser den ved riktig felt i skjemaet.
            foreach (IdentityError error in result.Errors)
            {
                // Utløpt eller allerede brukt lenke.
                if (error.Code == "InvalidToken")
                {
                    ModelState.AddModelError(
                        string.Empty,
                        "Lenken er ugyldig eller utløpt. " +
                        "Be om en ny tilbakestillingslenke.");
                }
                else
                {
                    /*
                        Andre feil gjelder passordet, for eksempel at det mangler tall eller
                        spesialtegn.
                    */
                    ModelState.AddModelError(nameof(model.NewPassword), error.Description);
                }
            }

            return View(model);
        }

        /*
            Begrep: Post-Redirect-Get. Etter et vellykket skjema sendes brukeren til en ny side, så
            skjemaet ikke sendes på nytt hvis man trykker F5.
        */
        return RedirectToAction(nameof(ResetPasswordConfirmation));
    }

    /*
        GET /Account/ResetPasswordConfirmation
        Viser bekreftelse etter vellykket passordtilbakestilling.

        Returnerer: Et MVC-resultat.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ResetPasswordConfirmation()
    {
        return View();
    }

    #endregion

    #region Registrering

    /*
        POST /Account/Register – registreringsskjemaet på forsiden.
        Nye brukere får alltid rollen frivillig (ResourceProvider). Offentlige aktører lages
        bare av admin.
    */
    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        // Husker det brukeren skrev, så skjemaet er fylt ut igjen hvis noe var feil.
        SaveRegistrationValues(model);

        if (!ModelState.IsValid)
        {
            // Feilmeldingen vises over registreringsskjemaet på forsiden.
            TempData["RegisterError"] =
                "Kontroller at alle feltene er " +
                "fylt ut riktig, og at " +
                "passordene er like.";

            return RedirectToAction("Index", "Home");
        }

        // Opprett ikke en konto dersom bekreftelsesmail ikke kan sendes.
        if (_emailSender is null)
        {
            _logger?.LogError("Registrering avvist fordi e-posttjenesten ikke er konfigurert.");

            TempData["RegisterError"] =
                "Registrering er midlertidig utilgjengelig. " +
                "Kontakt administrator.";

            return RedirectToAction("Index", "Home");
        }

        string email = model.Email.Trim();

        // Hver e-post kan bare ha én konto.
        ApplicationUser? existingUser = await _userManager.FindByEmailAsync(email);

        if (existingUser is not null)
        {
            TempData["RegisterError"] =
                "Det finnes allerede en bruker " +
                "med denne e-postadressen.";

            return RedirectToAction("Index", "Home");
        }

        // Setter sammen landkode og nummer, for eksempel +47 og 12345678 til +4712345678.
        string? fullPhoneNumber = BuildPhoneNumber(model.PhoneCountryCode, model.PhoneNumber);

        // Lager brukerobjektet i minnet. Det lagres ikke før CreateAsync under.
        ApplicationUser user = new ApplicationUser
        {
            // Identity krever et brukernavn. Vi bruker e-posten, så man logger inn med den.
            UserName = email,
            Email = email,
            Name = model.Name.Trim(),
            PhoneNumber = fullPhoneNumber,
            // Tidspunkt i UTC (verdens felles tid), så det blir likt uansett tidssone på serveren.
            CreatedAt = DateTime.UtcNow,
            // Kontoen virker ikke før e-posten er bekreftet med lenken man får tilsendt.
            EmailConfirmed = false
        };

        /*
            Lagrer den nye brukeren i databasen (tabellen AspNetUsers). Passordet lagres aldri
            som tekst, bare som en hash.
        */
        IdentityResult createResult = await _userManager.CreateAsync(user, model.Password);

        // For eksempel for svakt passord. Alle feilene settes sammen til én melding.
        if (!createResult.Succeeded)
        {
            string errors = string.Join(
                " ",
                createResult.Errors.Select(error => error.Description));

            TempData["RegisterError"] = errors;

            return RedirectToAction("Index", "Home");
        }

        IdentityResult roleResult =
            /*
                Gir den nye brukeren rollen frivillig (ResourceProvider). Lagres i tabellen
                AspNetUserRoles.
            */
            await _userManager.AddToRoleAsync(user, IdentitySeeder.ResourceProviderRole);

        if (!roleResult.Succeeded)
        {
            /*
                Kunne ikke rollen settes, slettes brukeren igjen, så vi ikke står igjen med en
                halvferdig konto.
            */
            await _userManager.DeleteAsync(user);

            string errors = string.Join(" ", roleResult.Errors.Select(error => error.Description));

            TempData["RegisterError"] =
                "Brukeren kunne ikke få riktig rolle. " +
                errors;

            return RedirectToAction("Index", "Home");
        }

        // Engangskoden som skal stå i bekreftelseslenken i e-posten.
        string confirmationToken = await _userManager.GenerateEmailConfirmationTokenAsync(user);

        if (string.IsNullOrWhiteSpace(confirmationToken))
        {
            TempData["RegisterError"] =
                "Kontoen ble opprettet, men " +
                "bekreftelseslenken kunne ikke lages.";

            return RedirectToAction("Index", "Home");
        }

        // Koden inneholder tegn som + og /, som ikke kan stå i en lenke. Encode gjør dem trygge.
        string encodedToken = EmailTokenEncoding.Encode(confirmationToken);

        /*
            Lenken peker til EmailVerificationController.Confirm. Det er den brukeren klikker på i
            e-posten (lokalt i Mailpit).
        */
        string? confirmationUrl = Url.Action(
            action: "Confirm",
            controller: "EmailVerification",
            values: new
            {
                userId = user.Id,
                code = encodedToken
            },
            protocol: Request.Scheme);

        if (string.IsNullOrWhiteSpace(confirmationUrl))
        {
            TempData["RegisterError"] =
                "Kontoen ble opprettet, men " +
                "bekreftelseslenken kunne ikke lages.";

            return RedirectToAction("Index", "Home");
        }

        try
        {
            // Sender bekreftelses-e-posten med lenken.
            await _emailSender.SendConfirmationAsync(email, confirmationUrl);
        }
        catch (Exception exception)
        {
            _logger?.LogError(
                exception,
                "Bekreftelsesmail kunne ikke sendes til bruker {UserId}.",
                user.Id);

            TempData["RegisterError"] =
                "Kontoen ble opprettet, men vi " +
                "klarte ikke å sende bekreftelsesmail. " +
                "Kontakt administrator.";

            return RedirectToAction("Index", "Home");
        }

        // Tømmer Session, så ingen gamle verdier fra en tidligere innlogging blir liggende.
        HttpContext.Session.Clear();

        /*
            Husker hvem som nettopp registrerte seg, så siden «Sjekk e-posten din» vet hvilken konto
            den skal følge med på.
        */
        HttpContext.Session.SetString(SessionKeys.PendingRegistrationUserId, user.Id);

        // På nettsiden: brukeren ser «Sjekk e-posten din».
        return RedirectToAction(nameof(RegistrationPending));
    }

    /*
        GET /Account/RegistrationPending
        Siden «Sjekk e-posten din». Den spør serveren med jevne mellomrom om e-posten er
        bekreftet, og går videre av seg selv.
    */
    [AllowAnonymous]
    [HttpGet]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> RegistrationPending()
    {
        // Henter ID-en som ble lagret i Session ved registreringen.
        string? pendingUserId =
            HttpContext.Session.GetString(SessionKeys.PendingRegistrationUserId);

        // Ingen registrering på gang i denne nettleseren: tilbake til forsiden.
        if (string.IsNullOrWhiteSpace(pendingUserId))
        {
            return RedirectToAction("Index", "Home");
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(pendingUserId);

        if (user is null)
        {
            HttpContext.Session.Remove(SessionKeys.PendingRegistrationUserId);

            return RedirectToAction("Index", "Home");
        }

        // Har brukeren klikket på lenken ennå?
        bool emailConfirmed = await _userManager.IsEmailConfirmedAsync(user);

        bool twoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(user);

        /*
            Begrep: ViewData er som ViewBag, en måte å sende verdier til viewet. Er alt ferdig,
            viser siden «Kontoen er klar» i stedet for å vente.
        */
        ViewData["RegistrationComplete"] = emailConfirmed && twoFactorEnabled;

        return View();
    }

    #endregion

    #region Demoinnlogging, utlogging og ingen tilgang

    /*
        POST /Account/DemoPublicActorLogin
        Demo-knapp for å logge inn som offentlig aktør. Virker bare i utviklingsmiljøet.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DemoPublicActorLogin()
    {
        /*
            Utenfor utviklingsmiljøet later vi som om siden ikke finnes (404). Da kan ingen bruke
            demo-knappen i ekte drift.
        */
        if (_environment?.IsDevelopment() != true)
        {
            return NotFound();
        }

        ApplicationUser? publicActor =
            /*
                Henter testbrukeren offentlig@beredskap.no som lages ved oppstart
                (Data/IdentitySeeder.cs).
            */
            await _userManager.FindByEmailAsync(IdentitySeeder.PublicActorEmail);

        if (publicActor is null)
        {
            TempData["LoginError"] =
                "Offentlig testbruker finnes " +
                "ikke i databasen.";

            return RedirectToAction("Index", "Home");
        }

        bool hasCorrectRole =
            // Sjekker at testbrukeren faktisk har rollen offentlig aktør.
            await _userManager.IsInRoleAsync(publicActor, IdentitySeeder.PublicActorRole);

        if (!hasCorrectRole)
        {
            TempData["LoginError"] = "Offentlig testbruker mangler riktig rolle.";

            return RedirectToAction("Index", "Home");
        }

        /*
            Demo-knappen hopper over passord og kode, så den skal ikke virke for kontoer med
            tofaktor.
        */
        bool twoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(publicActor);

        if (twoFactorEnabled)
        {
            TempData["LoginError"] =
                "Demoinnlogging kan ikke brukes " +
                "når tofaktorautentisering er aktivert. " +
                "Logg inn med e-post og passord.";

            return RedirectToAction("Index", "Home");
        }

        // Logger ut en eventuell annen bruker først.
        await _signInManager.SignOutAsync();

        /*
            Logger inn uten passord. isPersistent: false betyr at cookien forsvinner når nettleseren
            lukkes.
        */
        await _signInManager.SignInAsync(publicActor, isPersistent: false);

        CreateSession(publicActor, IdentitySeeder.PublicActorRole);

        await this.AuditAsync(
            AuditActions.Login,
            "Demoinnlogging som offentlig aktør",
            publicActor.Id,
            publicActor.Email);

        return RedirectToAction("Dashboard", "Home");
    }

    /*
        POST /Account/Logout
        «Logg ut». Utlogging er et skjema (POST), ikke en vanlig lenke, så en annen
        nettside ikke kan logge deg ut.
    */
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        // Logger utloggingen før brukeren er borte, så vi vet hvem det var.
        await this.AuditAsync(AuditActions.Logout, "Logget ut");

        // Sletter innloggingscookien.
        await _signInManager.SignOutAsync();

        // Tømmer navn og rolle fra Session.
        HttpContext.Session.Clear();

        return RedirectToAction("Index", "Home");
    }

    /*
        GET /Account/AccessDenied
        Viser en tilgangsfeil via forsiden.

        Returnerer: Et MVC-resultat.
    */
    [AllowAnonymous]
    [HttpGet]
    public IActionResult AccessDenied()
    {
        /*
            ASP.NET sender brukeren hit når [Authorize(Roles = ...)] stopper dem, for eksempel en
            frivillig som prøver å åpne /Admin/Users.
        */
        TempData["LoginError"] =
            "Du har ikke tilgang til denne " +
            "delen av Beredskapsportalen.";

        return RedirectToAction("Index", "Home");
    }

    #endregion

    #region Profil

    /*
        GET /Account/Profile
        «Profil»: navn, telefon og e-post.
    */
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Profile()
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        /*
            Deler +4712345678 i landkode (+47) og nummer, så de kan vises i hvert sitt felt. Begrep:
            (string, string?) er en tuple, to verdier i én.
        */
        (string CountryCode, string? Number) phone = UserSession.SplitPhoneNumber(user.PhoneNumber);

        // Fyller skjemaet på profilsiden med det som er lagret i dag.
        ProfileViewModel model = new ProfileViewModel
        {
            Name = user.Name,

            Email =
                user.Email
                // ?? betyr «hvis venstre side er null, bruk høyre side».
                ?? user.UserName
                ?? string.Empty,

            PhoneCountryCode = phone.CountryCode,
            PhoneNumber = phone.Number
        };

        return View(model);
    }

    /*
        POST /Account/Profile
        Oppdaterer profilopplysninger og starter bekreftelse ved e-postendring.

        model: Endrede profilopplysninger.
        Returnerer: Et MVC-resultat.
    */
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileViewModel model)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // E-posten brukeren skrev i skjemaet.
        string newEmail = model.Email.Trim();

        string currentEmail =
            user.Email
            ?? user.UserName
            ?? string.Empty;

        // Er e-posten endret? OrdinalIgnoreCase betyr at store og små bokstaver regnes som like.
        bool emailChanged =
            !string.Equals(currentEmail, newEmail, StringComparison.OrdinalIgnoreCase);

        if (emailChanged)
        {
            // Den nye e-posten kan ikke tilhøre en annen bruker.
            ApplicationUser? userWithEmail = await _userManager.FindByEmailAsync(newEmail);

            if (userWithEmail is not null && userWithEmail.Id != user.Id)
            {
                ModelState.AddModelError(
                    nameof(ProfileViewModel.Email),
                    "Det finnes allerede en bruker " +
                    "med denne e-postadressen.");

                return View(model);
            }

            // Brukernavn er også e-post, så det sjekkes på samme måte.
            ApplicationUser? userWithUserName = await _userManager.FindByNameAsync(newEmail);

            if (userWithUserName is not null && userWithUserName.Id != user.Id)
            {
                ModelState.AddModelError(
                    nameof(ProfileViewModel.Email),
                    "Denne e-postadressen kan ikke brukes.");

                return View(model);
            }

            if (_emailSender is null)
            {
                ModelState.AddModelError(
                    nameof(ProfileViewModel.Email),
                    "E-posttjenesten er ikke tilgjengelig. " +
                    "E-postadressen er ikke endret.");

                return View(model);
            }
        }

        // Navn og telefon lagres med en gang. E-posten venter til den nye adressen er bekreftet.
        user.Name = model.Name.Trim();

        user.PhoneNumber = BuildPhoneNumber(model.PhoneCountryCode, model.PhoneNumber);

        // Lagrer endringene i tabellen AspNetUsers.
        IdentityResult updateResult = await _userManager.UpdateAsync(user);

        if (!updateResult.Succeeded)
        {
            foreach (IdentityError error in updateResult.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        // Lager innloggingscookien på nytt, så den har det nye navnet.
        await _signInManager.RefreshSignInAsync(user);

        // Oppdaterer Session, så det nye navnet vises i menyen øverst med en gang.
        HttpContext.Session.SetString(SessionKeys.UserName, user.Name);

        HttpContext.Session.SetString(SessionKeys.UserEmail, currentEmail);

        HttpContext.Session.SetString(SessionKeys.ContactEmail, currentEmail);

        HttpContext.Session.SetString(SessionKeys.PhoneCountryCode, model.PhoneCountryCode);

        if (string.IsNullOrWhiteSpace(model.PhoneNumber))
        {
            HttpContext.Session.Remove(SessionKeys.PhoneNumber);
        }
        else
        {
            HttpContext.Session.SetString(SessionKeys.PhoneNumber, model.PhoneNumber.Trim());
        }

        if (!emailChanged)
        {
            // Grønn melding øverst på profilsiden.
            TempData["ProfileSuccess"] = "Profilen ble oppdatert.";

            return RedirectToAction(nameof(Profile));
        }

        // Ny e-post må bekreftes fra den nye adressen før den tas i bruk.
        string changeToken = await _userManager.GenerateChangeEmailTokenAsync(user, newEmail);

        if (string.IsNullOrWhiteSpace(changeToken))
        {
            ModelState.AddModelError(
                nameof(ProfileViewModel.Email),
                "Navn og telefon er lagret, men " +
                "vi kunne ikke lage en bekreftelseslenke. " +
                "Den gamle e-postadressen er fortsatt aktiv.");

            return View(model);
        }

        // Gjør koden trygg å ha i en lenke.
        string encodedToken = EmailTokenEncoding.Encode(changeToken);

        // Lenken går til EmailVerificationController.ConfirmChange med ny e-post og kode.
        string? confirmationUrl = Url.Action(
            action: "ConfirmChange",
            controller: "EmailVerification",
            values: new
            {
                userId = user.Id,
                newEmail = newEmail,
                code = encodedToken
            },
            protocol: Request.Scheme);

        if (string.IsNullOrWhiteSpace(confirmationUrl))
        {
            ModelState.AddModelError(
                nameof(ProfileViewModel.Email),
                "Navn og telefon er lagret, men " +
                "bekreftelseslenken kunne ikke lages. " +
                "Den gamle e-postadressen er fortsatt aktiv.");

            return View(model);
        }

        try
        {
            /*
                Sendes til den NYE adressen, så vi vet at brukeren faktisk eier den. ! betyr at vi
                vet at _emailSender ikke er null (det ble sjekket over).
            */
            await _emailSender!.SendConfirmationAsync(newEmail, confirmationUrl);
        }
        catch (Exception)
        {
            ModelState.AddModelError(
                nameof(ProfileViewModel.Email),
                "Navn og telefon er lagret, men " +
                "vi klarte ikke å sende bekreftelseslenken. " +
                "Den gamle e-postadressen fungerer fortsatt. " +
                "Prøv igjen senere.");

            return View(model);
        }

        TempData["ProfileSuccess"] =
            "Profilopplysningene er lagret. " +
            "Vi har sendt en bekreftelseslenke " +
            "til den nye e-postadressen. " +
            "Den gamle adressen fungerer " +
            "frem til den nye er bekreftet.";

        return RedirectToAction(nameof(Profile));
    }

    #endregion

    #region Slett konto

    /*
        POST /Account/DeleteAccount
        «Slett konto». Krever avkrysning og riktig passord. Admin kan ikke slette seg
        selv her.

        Sletter brukerens konto og tilhørende data i én databasetransaksjon.

        currentPassword: Brukerens gjeldende passord.
        confirmDeletion: Bekreftelse på permanent sletting.
        Returnerer: Et MVC-resultat.
    */
    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteAccount(string? currentPassword, bool confirmDeletion)
    {
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        /*
            Krev bekreftelse fra profilsiden.

            confirmDeletion er avkrysningsboksen «Jeg forstår at kontoen slettes».
        */
        if (!confirmDeletion)
        {
            TempData["ProfileError"] = "Du må bekrefte at du vil slette kontoen.";

            return RedirectToAction(nameof(Profile));
        }

        // Krev riktig passord.
        if (string.IsNullOrWhiteSpace(currentPassword) ||
            /*
                Passordet må skrives inn på nytt, så ingen kan slette kontoen fra en PC som står
                ulåst.
            */
            !await _userManager.CheckPasswordAsync(user, currentPassword))
        {
            TempData["ProfileError"] = "Passordet er feil. Kontoen er ikke slettet.";

            return RedirectToAction(nameof(Profile));
        }

        // Administratorer må fortsatt beskyttes.
        if (await _userManager.IsInRoleAsync(user, IdentitySeeder.AdminRole))
        {
            TempData["ProfileError"] =
                "Administratorkontoer kan ikke slettes " +
                "fra profilsiden.";

            return RedirectToAction(nameof(Profile));
        }

        // Uten database kan vi ikke slette dataene til brukeren, så vi stopper.
        if (_context is null)
        {
            _logger?.LogError("Databasekontekst mangler ved kontosletting.");

            TempData["ProfileError"] =
                "Databasen er ikke tilgjengelig. " +
                "Kontoen er ikke slettet.";

            return RedirectToAction(nameof(Profile));
        }

        try
        {
            /*
                Identity og resten av applikasjonen
                bruker ApplicationDbContext.

                For atomisk sletting må UserManager
                bruke samme scoped DbContext-instans.
            */

            await using IDbContextTransaction transaction =
                /*
                    Alt slettes i én operasjon: ressurser, behov, varsler og brukeren. Går noe
                    galt, angres alt.
                */
                await _context.Database.BeginTransactionAsync();

            // Lagrer ID og e-post før brukeren slettes, så vi kan finne dataene som hører til.
            string userId = user.Id;
            string? email = user.Email;

            // Alle ressursene brukeren eier.
            List<Resource> ownedResources =
                await _context.Resources
                    .Where(resource => resource.OwnerUserId == userId)
                    .ToListAsync();

            /*
                Behov fra eldre versjoner kan være
                knyttet til e-post i stedet for bruker-ID.
            */

            List<Need> ownedNeeds =
                await _context.Needs
                    .Where(need =>
                        need.OwnerUserId == userId ||
                        (need.OwnerUserId == null && email != null && need.OwnerEmail == email))
                    .ToListAsync();

            // Alle varslene til brukeren (varselklokka).
            List<Notification> notifications =
                /*
                    RemoveRange merker radene for sletting. Ingenting skjer i databasen før
                    SaveChangesAsync.
                */
                await _context.Notifications
                    .Where(notification => notification.UserId == userId)
                    .ToListAsync();

            /*
                NeedAssignment har Cascade for både
                ResourceId og NeedId i ApplicationDbContext.

                Dermed slettes tilknyttede forespørsler
                og tildelinger når disse oppføringene
                slettes, forutsatt at databaseskjemaet
                har de samme fremmednøkkelreglene.
            */

            _context.Notifications
                .RemoveRange(notifications);

            _context.Resources
                .RemoveRange(ownedResources);

            _context.Needs
                .RemoveRange(ownedNeeds);

            /*
                Sender slettingen til MariaDB, men innenfor transaksjonen, så den kan fortsatt
                angres.
            */
            await _context.SaveChangesAsync();

            // Sletter selve brukeren og rollene hens fra Identity-tabellene.
            IdentityResult deleteResult = await _userManager.DeleteAsync(user);

            if (!deleteResult.Succeeded)
            {
                /*
                    Rollback angrer alt som er gjort i transaksjonen, så ingenting er halvveis
                    slettet.
                */
                await transaction.RollbackAsync();

                _logger?.LogWarning(
                    "Kontosletting feilet for bruker {UserId}: {Errors}",
                    userId,
                    string.Join(", ", deleteResult.Errors.Select(error => error.Code)));

                TempData["ProfileError"] =
                    "Kontoen kunne ikke slettes. " +
                    "Alle databaseendringene ble rullet tilbake.";

                return RedirectToAction(nameof(Profile));
            }

            // Først her blir slettingen permanent.
            await transaction.CommitAsync();

            _logger?.LogInformation(
                "Bruker {UserId} slettet sin konto, " +
                "{ResourceCount} ressurser, " +
                "{NeedCount} behov og " +
                "{NotificationCount} varsler.",
                userId,
                ownedResources.Count,
                ownedNeeds.Count,
                notifications.Count);
        }
        catch (DbUpdateException exception)
        {
            _logger?.LogError(exception, "Databasefeil under kontosletting for {UserId}.", user.Id);

            TempData["ProfileError"] =
                "Databasen kunne ikke fullføre slettingen. " +
                "Kontroller databaserelasjonene og prøv igjen.";

            return RedirectToAction(nameof(Profile));
        }
        catch (Exception exception)
        {
            _logger?.LogError(exception, "Uventet feil under kontosletting for {UserId}.", user.Id);

            TempData["ProfileError"] =
                "Det oppstod en feil under kontoslettingen. " +
                "Kontroller kontostatus før du prøver igjen.";

            return RedirectToAction(nameof(Profile));
        }

        // Utføres først etter vellykket commit.

        await _signInManager.SignOutAsync();

        HttpContext.Session.Clear();

        // Meldingen vises på forsiden etter at brukeren er logget ut.
        TempData["AccountDeleted"] =
            "Kontoen din og tilhørende ressurser " +
            "og behov er slettet permanent.";

        return RedirectToAction("Index", "Home");
    }

    #endregion

    #region Hjelpemetoder

    /*
        Kombinerer landskode og telefonnummer uten mellomrom eller bindestreker.

        countryCode: Telefonens landskode.
        phoneNumber: Lokalt telefonnummer.
        Returnerer: Normalisert telefonnummer eller null.
    */
    private static string? BuildPhoneNumber(string countryCode, string? phoneNumber)
    {
        // Telefon er valgfritt. Tomt felt lagres som null (ingen verdi).
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return null;
        }

        string normalizedCountryCode = countryCode.Trim();

        // Fjerner mellomrom og bindestreker, så 123 45 678 og 123-45-678 lagres likt.
        string normalizedPhoneNumber =
            phoneNumber
                .Replace(" ", string.Empty)
                .Replace("-", string.Empty);

        return normalizedCountryCode
            + normalizedPhoneNumber;
    }

    /*
        Velger brukerens primære rolle etter portalens rolleprioritet.

        user: Brukeren som rollene skal hentes for.
        Returnerer: Rollen som brukes til sesjonsinformasjon.
    */
    private async Task<string> GetPrimaryRoleAsync(ApplicationUser user)
    {
        // Henter alle rollene brukeren har fra tabellen AspNetUserRoles.
        IList<string> roles = await _userManager.GetRolesAsync(user);

        // Velger den viktigste rollen etter felles regel i Services/UserRoles.cs.
        return UserRoles.PrimaryRole(roles);
    }

    /*
        Lagrer navn, rolle og e-post i Session, slik at menyen øverst kan vise dem uten å spørre
        databasen hver gang. Det er fortsatt Identity-cookien som bestemmer om man er innlogget.
    */
    private void CreateSession(ApplicationUser user, string role)
    {
        /*
            Selve utfyllingen skjer i Services/UserSession.cs, så den er lik for vanlig innlogging
            og tofaktor.
        */
        UserSession.Fill(HttpContext.Session, user, role);
    }

    /*
        Bevarer skjemaverdier ved redirect til eksisterende registreringspopup.

        model: Registreringsdata.
    */
    private void SaveRegistrationValues(RegisterViewModel model)
    {
        /*
            Verdiene leses av forsiden og settes tilbake i registreringsskjemaet. Passordet huskes
            aldri.
        */
        TempData["RegisterName"] =
            model.Name?.Trim()
            ?? string.Empty;

        TempData["RegisterEmail"] =
            model.Email?.Trim()
            ?? string.Empty;

        TempData["RegisterPhoneCountryCode"] =
            model.PhoneCountryCode?.Trim()
            ?? "+47";

        TempData["RegisterPhoneNumber"] =
            model.PhoneNumber?.Trim()
            ?? string.Empty;
    }

    #endregion
}
