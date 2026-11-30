/*
    NeedController.cs – behov

    Hva filen gjør: Registrere, vise, endre og slette behov. Bare offentlige aktører og admin
    har tilgang. Man kan registrere flere behov i samme skjema.

    På nettsiden: Sidene «Registrer behov» (skjema + kart for hvert behov), «Behov» og «Endre
    behov».

    Oppgavekrav: 10, 11, 18, 20, 21, 22
*/

using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using FirstWebAppInDocker.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Controllers;

/*
    Frivillige slipper ikke inn i denne controlleren i det hele tatt.

    Håndterer registrering, oversikt, endring og sletting av behov.

    ASP.NET Core Identity brukes til autentisering,
    rollebasert tilgang og permanent eierskap.

    Nye behov kobles til OwnerUserId.
    Eldre behov kan kobles til Identity via OwnerEmail.

    Bare offentlige aktører og admin. Rollen sjekkes av ASP.NET før metodene i det hele tatt kjøres.
*/
[Authorize(Roles = IdentitySeeder.PublicActorRole + "," + IdentitySeeder.AdminRole)]
public class NeedController : Controller
{
    #region Felt og konstruktør

    private readonly ApplicationDbContext _context;

    private readonly UserManager<ApplicationUser> _userManager;

    public NeedController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    #endregion

    #region Behovsoversikt

    /*
        GET /Need/NeedOverview
        På nettsiden: «Behov», nyeste behov først. Alle offentlige aktører ser alle behov, men
        kan bare endre sine egne.
    */
    [HttpGet]
    public async Task<IActionResult> NeedOverview()
    {
        // Ekstra rollesjekk (se Hjelpemetoder nederst). null betyr at alt er i orden.
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        /*
            Oppgrader eventuelle eldre behov som
            ennå ikke har permanent bruker-ID.

            Gamle behov fra før vi lagret bruker-ID, kobles til brukeren nå.
        */
        await LinkLegacyNeedsToIdentityUserAsync(user);

        // Henter alle behov, nyeste først. Viewet viser «Endre»/«Slett» bare på brukerens egne.
        List<Need> needs = await _context.Needs
            .AsNoTracking()
            .OrderByDescending(need => need.CreatedAt)
            .ToListAsync();

        // Viser Views/Need/NeedOverview.cshtml.
        return View(needs);
    }

    #endregion

    #region Registrer behov

    // GET /Need/RegisterNeed
    [HttpGet]
    public async Task<IActionResult> RegisterNeed()
    {
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        // Skjemaet kan ha flere behov. Vi starter med ett tomt.
        RegisterNeedsViewModel model = new RegisterNeedsViewModel();

        ApplicationUser? currentUser = await _userManager.GetUserAsync(User);

        /*
            Navn og telefon fylles inn på forhånd fra profilen, så det går raskere å registrere
            i en krise.
        */
        model.Needs.Add(new NeedItemViewModel
        {
            // ?. betyr: hvis currentUser er null, blir verdien null i stedet for at koden krasjer.
            ContactName = currentUser?.Name,
            ContactPhone = currentUser?.PhoneNumber
        });

        // Viser Views/Need/RegisterNeed.cshtml med kart og skjema.
        return View(model);
    }

    /*
        POST /Need/RegisterNeed
        Registrerer ett eller flere behov.

        Eierens permanente Identity-ID og e-post
        hentes fra den innloggede brukeren.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegisterNeed(RegisterNeedsViewModel model)
    {
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        // Behovet må ha en eier, så vi trenger en innlogget bruker med e-post.
        if (user is null || string.IsNullOrWhiteSpace(user.Email))
        {
            return Challenge();
        }

        // Skjemaet kom inn uten noen behov, for eksempel hvis alle ble fjernet med knappen.
        if (model.Needs.Count == 0)
        {
            model.Needs.Add(new NeedItemViewModel());

            ModelState.AddModelError(string.Empty, "Legg til minst ett behov.");

            return View(model);
        }

        /*
            Ekstra sjekk: hvert behov må ha en plassering i kartet og en type.
            På nettsiden: feilmeldingen vises ved riktig behov fordi feltnavnet er
            "Needs[i].Latitude".

            i er nummeret på behovet i skjemaet (0, 1, 2 ...), så feilen kan knyttes til riktig
            behov.
        */
        for (int i = 0; i < model.Needs.Count; i++)
        {
            NeedItemViewModel item = model.Needs[i];

            // Ingen koordinater betyr at brukeren ikke klikket i kartet.
            if (item.Latitude is null || item.Longitude is null)
            {
                ModelState.AddModelError($"Needs[{i}].Latitude", "Velg plassering i kartet.");
            }

            if (!item.ResourceType.HasValue)
            {
                ModelState.AddModelError($"Needs[{i}].ResourceType", "Velg type behov.");
            }
        }

        // Noe er feil: vis skjemaet igjen med det brukeren skrev og feilmeldingene.
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Alle behovene lagres samtidig. Enten lagres alle, eller ingen.
        foreach (NeedItemViewModel item in model.Needs)
        {
            // Gjør skjemaets ViewModel om til en Need, som er det som lagres i tabellen Needs.
            Need need = new Need
            {
                // ! og .Value: vi vet at typen er valgt, fordi det ble sjekket over.
                ResourceType = item.ResourceType!.Value,

                Priority = item.Priority,

                Quantity = item.Quantity,

                Description = item.Description.Trim(),

                Latitude = item.Latitude!.Value,

                Longitude = item.Longitude!.Value,

                // .Date fjerner klokkeslettet, så fristen bare er en dato.
                Deadline = item.Deadline?.Date,

                ContactName = NormalizeText(item.ContactName),

                ContactPhone = NormalizeText(item.ContactPhone),

                // Permanent eierskap.
                OwnerUserId = user.Id,

                // Beholdes for bakoverkompatibilitet.
                OwnerEmail = user.Email
            };

            // Legger behovet i kø for lagring. Ingenting skjer i databasen ennå.
            _context.Needs.Add(need);
        }

        // Nå lagres alle behovene i MariaDB i én INSERT-runde.
        await _context.SaveChangesAsync();

        // Logger registreringen i aktivitetsloggen.
        await this.AuditAsync(AuditActions.NeedCreated, $"Registrerte {model.Needs.Count} behov.");

        // Grønn melding øverst på «Behov»-siden.
        TempData["NeedSuccess"] = $"{model.Needs.Count} behov ble registrert.";

        // Post-Redirect-Get: brukeren sendes til «Behov», der de nye behovene nå vises.
        return RedirectToAction(nameof(NeedOverview));
    }

    #endregion

    #region Endre og slette behov

    /*
        GET /Need/EditNeed/5 – bare eieren får åpne siden. Andre får "finnes ikke".
    */
    [HttpGet]
    public async Task<IActionResult> EditNeed(int id)
    {
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        // Finner behovet bare hvis det tilhører brukeren. Er det noen andres, får vi null.
        Need? need = await FindOwnNeedAsync(id, user);

        if (need is null)
        {
            /*
                404 «finnes ikke», også når behovet er noen andres. Da kan man ikke gjette seg frem
                til andres behov ved å endre tallet i adressen.
            */
            return NotFound();
        }

        // Fyller skjemaet med verdiene som er lagret i dag.
        NeedItemViewModel model = new NeedItemViewModel
        {
            Id = need.Id,

            ResourceType = need.ResourceType,

            Priority = need.Priority,

            Quantity = need.Quantity,

            Description = need.Description,

            Latitude = need.Latitude,

            Longitude = need.Longitude,

            Deadline = need.Deadline,

            ContactName = need.ContactName,

            ContactPhone = need.ContactPhone
        };

        return View(model);
    }

    /*
        POST /Need/EditNeed
        Lagrer endringer på et behov som
        tilhører den innloggede brukeren.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditNeed(NeedItemViewModel model)
    {
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        /*
            Samme eierskapssjekk når skjemaet sendes inn, så ingen kan endre ID-en i skjemaet og
            overskrive andres behov.
        */
        Need? need = await FindOwnNeedAsync(model.Id, user);

        if (need is null)
        {
            return NotFound();
        }

        if (model.Latitude is null || model.Longitude is null)
        {
            ModelState.AddModelError(nameof(model.Latitude), "Velg plassering i kartet.");
        }

        if (!model.ResourceType.HasValue)
        {
            ModelState.AddModelError(nameof(model.ResourceType), "Velg type behov.");
        }

        if (!ModelState.IsValid)
        {
            return View(model);
        }

        // Kopierer de nye verdiene inn i behovet. EF Core merker hvilke felt som er endret.
        need.ResourceType = model.ResourceType!.Value;

        need.Priority = model.Priority;

        need.Quantity = model.Quantity;

        need.Description = model.Description.Trim();

        need.Latitude = model.Latitude!.Value;

        need.Longitude = model.Longitude!.Value;

        need.Deadline = model.Deadline?.Date;

        need.ContactName = NormalizeText(model.ContactName);

        need.ContactPhone = NormalizeText(model.ContactPhone);

        /*
            OwnerUserId og OwnerEmail endres ikke.

            Lagrer endringene (UPDATE i databasen).
        */
        await _context.SaveChangesAsync();

        await this.AuditAsync(
            AuditActions.NeedUpdated,
            $"Endret behov #{need.Id} ({EnumDisplay.Name(need.ResourceType)}).");

        // Grønn melding på «Behov»-siden.
        TempData["NeedSuccess"] = "Behovet ble oppdatert.";

        return RedirectToAction(nameof(NeedOverview));
    }

    /*
        POST /Need/DeleteNeed
        Slettingen fjerner også forespørslene som hører til behovet.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteNeed(int id)
    {
        IActionResult? accessFailure = CheckAccess();

        if (accessFailure is not null)
        {
            return accessFailure;
        }

        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            return Challenge();
        }

        // Bare eieren kan slette.
        Need? need = await FindOwnNeedAsync(id, user);

        if (need is null)
        {
            return NotFound();
        }

        // Teksten lages før slettingen, mens vi fortsatt har ID og type.
        string deletedText = $"Slettet behov #{need.Id} ({EnumDisplay.Name(need.ResourceType)}).";

        /*
            Merker behovet for sletting. Forespørslene som hører til, slettes automatisk (Cascade i
            ApplicationDbContext).
        */
        _context.Needs.Remove(need);

        await _context.SaveChangesAsync();

        await this.AuditAsync(AuditActions.NeedDeleted, deletedText);

        TempData["NeedSuccess"] = "Behovet ble slettet.";

        return RedirectToAction(nameof(NeedOverview));
    }

    #endregion

    #region Hjelpemetoder

    // Tom tekst lagres som null.
    private static string? NormalizeText(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    /*
        Eierskapssjekk: behovet må ha min bruker-ID, eller (for gamle behov) min e-post.

        Finner et behov dersom det tilhører brukeren.

        Først kontrolleres OwnerUserId.

        Eldre behov uten OwnerUserId kan identifiseres
        via OwnerEmail og kobles permanent til brukeren.

        Dersom et behov allerede har OwnerUserId
        til en annen bruker, gir ikke lik e-post
        tilgang til behovet.
    */
    private async Task<Need?> FindOwnNeedAsync(int id, ApplicationUser user)
    {
        /*
            Finner behovet med riktig ID OG riktig eier i samme spørring. Begrep:
            FirstOrDefaultAsync gir første treff, eller null hvis ingen.
        */
        Need? need = await _context.Needs
            .FirstOrDefaultAsync(
                need =>
                    need.Id == id
                    &&
                    (
                        need.OwnerUserId == user.Id
                        ||
                        (need.OwnerUserId == null && need.OwnerEmail == user.Email))
            );

        if (need is null)
        {
            return null;
        }

        /*
            Oppgrader eldre behov til permanent eierskap.

            Gammelt behov som bare hadde e-post: lagre bruker-ID-en nå, så det virker også etter
            e-postbytte.
        */
        if (need.OwnerUserId is null)
        {
            need.OwnerUserId = user.Id;

            await _context.SaveChangesAsync();
        }

        return need;
    }

    /*
        Finner eldre behov som ble opprettet før
        OwnerUserId ble innført.

        Dersom OwnerEmail samsvarer med brukerens
        nåværende Identity-e-post, knyttes behovene
        permanent til brukerens Identity-ID.

        Eksisterende e-postopplysninger beholdes.
    */
    private async Task LinkLegacyNeedsToIdentityUserAsync(ApplicationUser user)
    {
        if (string.IsNullOrWhiteSpace(user.Email))
        {
            return;
        }

        // Behov uten bruker-ID, men med brukerens e-post.
        List<Need> legacyNeeds = await _context.Needs
            .Where(need => need.OwnerUserId == null && need.OwnerEmail == user.Email)
            .ToListAsync();

        if (legacyNeeds.Count == 0)
        {
            return;
        }

        // Kobler hvert av dem til brukerens ID.
        foreach (Need need in legacyNeeds)
        {
            need.OwnerUserId = user.Id;
        }

        await _context.SaveChangesAsync();
    }

    /*
        Ekstra rollesjekk. Returnerer ingenting hvis alt er i orden, ellers et ferdig svar (send
        til innlogging, eller "ingen tilgang").
    */
    private IActionResult? CheckAccess()
    {
        // Ikke innlogget: Challenge sender til innlogging.
        if (User.Identity?.IsAuthenticated != true)
        {
            return Challenge();
        }

        // User.IsInRole leser rollene fra innloggingscookien, uten å spørre databasen.
        bool isPublicActor = User.IsInRole(IdentitySeeder.PublicActorRole);

        bool isAdmin = User.IsInRole(IdentitySeeder.AdminRole);

        if (!isPublicActor && !isAdmin)
        {
            // Innlogget, men feil rolle: Forbid sender til «Ingen tilgang».
            return Forbid();
        }

        return null;
    }

    #endregion
}
