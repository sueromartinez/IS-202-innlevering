/*
    HomeController.cs – forsiden og dashbordet

    Hva filen gjør: Viser forsiden og dashbordet. Dashbordet har forskjellig innhold for hver
    rolle.

    På nettsiden: Forsiden med informasjon og innlogging, og «Oversikt»-siden man kommer til
    etter innlogging.

    Oppgavekrav: 13, 18, 19
*/

using System.Diagnostics;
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
    Håndterer forsiden, dashboardet
    og generell feilhåndtering.
*/
public class HomeController : Controller
{
    #region Felt og konstruktør

    /*
        Begrep: ApplicationDbContext er koblingen til databasen (EF Core). Gjennom _context.Needs og
        _context.Resources henter vi tabellene som C#-lister i stedet for å skrive SQL selv.
    */
    private readonly ApplicationDbContext _context;

    /*
        Begrep: UserManager kommer fra ASP.NET Core Identity og brukes til å finne den innloggede
        brukeren (navn, e-post, ID).
    */
    private readonly UserManager<ApplicationUser>
        _userManager;

    /*
        Begrep: konstruktøren kjøres når ASP.NET lager controlleren. Verdiene sendes inn automatisk
        (dependency injection), fordi de er registrert i Program.cs.
    */
    public HomeController(ApplicationDbContext context, UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    #endregion

    #region Forside

    /*
        GET / – forsiden. Er man allerede innlogget, sendes man rett til dashbordet.

        Viser forsiden for besøkende.

        Brukere som allerede er innlogget
        sendes direkte til Dashboard.

        Dette gjør at en gyldig innloggingscookie
        også gjenkjennes når nettleseren åpnes
        på nytt.
    */
    [HttpGet]
    public IActionResult Index()
    {
        /*
            User er den som besøker siden. IsAuthenticated er true hvis personen har en gyldig
            innloggingscookie. ?. betyr «hvis Identity ikke er null».
        */
        if (User.Identity?.IsAuthenticated == true)
        {
            // Innlogget: send nettleseren videre til /Home/Dashboard i stedet for å vise forsiden.
            return RedirectToAction(nameof(Dashboard));
        }

        /*
            Ikke innlogget: vis Views/Home/Index.cshtml, altså forsiden med «Logg inn» og
            «Registrer».
        */
        return View();
    }

    #endregion

    #region Dashbord

    /*
        GET /Home/Dashboard – krever innlogging. Rollen hentes fra Identity.

        Viser dashboardet til en innlogget bruker.

        Ressursleverandører ser kun egne ressurser.
        Eierskap bestemmes primært gjennom
        ASP.NET Core Identity sin bruker-ID.

        Offentlige aktører får behov og
        ressurser fra databasen.
    */
    [Authorize]
    [HttpGet]
    public async Task<IActionResult> Dashboard()
    {
        /*
            Henter hele brukeren fra databasen ut fra innloggingscookien. ? betyr at svaret kan være
            null, for eksempel hvis brukeren er slettet mens hen var innlogget.
        */
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            // Challenge sender brukeren til innloggingssiden.
            return Challenge();
        }

        // Samme rolleprioritet som resten av portalen (se Services/UserRoles.cs).
        string userRole = User.GetPrimaryRole();

        /*
            Identity er sannhetskilden
            for innlogging og brukerroller.
        */

        /*
            Begrep: ViewBag er en «sekk» med verdier controlleren sender til viewet. Navnet vises
            øverst på dashbordet ("Hei, ..."). Har brukeren ikke navn, brukes e-posten.
        */
        ViewBag.UserName =
            string.IsNullOrWhiteSpace(user.Name)
                ? user.Email
                : user.Name;

        // Viewet bruker rollen til å velge hvilke kort, tellere og knapper som vises på dashbordet.
        ViewBag.UserRole = userRole;

        /*
            Begrep: en ViewModel er en pakke med akkurat de dataene siden trenger. Starter tom og
            fylles ut under, avhengig av rollen.
        */
        DashboardViewModel model = new DashboardViewModel();

        // --- Public actor / admin ---

        /*
            Offentlig aktør og admin: alle uløste behov og alle ressurser, til tellerne og
            kartet.
        */
        if (userRole == IdentitySeeder.PublicActorRole || userRole == IdentitySeeder.AdminRole)
        {
            model =
                new DashboardViewModel
                {
                    Needs =
                        /*
                            Henter behovene fra tabellen Needs. Begrep: await betyr at metoden
                            venter på databasen uten å blokkere serveren for andre brukere imens.
                        */
                        await _context.Needs
                            // AsNoTracking: bare lesing, ingen endring. Gjør spørringen raskere.
                            .AsNoTracking()
                            // Løste behov skal ikke vises i kartet, tellerne eller listen.
                            .Where(need => need.Status != NeedStatus.Resolved)
                            // Nyeste først. need => need.CreatedAt er en lambda (liten funksjon).
                            .OrderByDescending(need => need.CreatedAt)
                            // Først her sendes spørringen til MariaDB, og svaret blir en liste.
                            .ToListAsync(),

                    Resources =
                        /*
                            Alle ressurser, slik at de kan vises som markører på kartet og telles i
                            kortene øverst.
                        */
                        await _context.Resources
                            .AsNoTracking()
                            .OrderByDescending(resource => resource.CreatedAt)
                            .ToListAsync()
                };
        }

        // --- Ressursleverandør ---

        // Frivillig: bare egne ressurser, til listen og nivået/poengene.
        if (userRole == IdentitySeeder.ResourceProviderRole)
        {
            /*
                E-posten lagres i en egen variabel fordi EF Core må kunne gjøre den om til en verdi
                i SQL-spørringen under.
            */
            string? userEmail = user.Email;

            model =
                new DashboardViewModel
                {
                    Resources =
                        await _context.Resources
                            .AsNoTracking()
                            /*
                                Bare ressurser som tilhører denne brukeren. Det er dette som gjør at
                                en frivillig aldri ser andres ressurser i «Mine ressurser» og på
                                dashbordet.
                            */
                            .Where(
                                resource =>

                                    // Permanent eierskapskobling.
                                    resource.OwnerUserId
                                        == user.Id

                                    /*
                                        || betyr «eller»: ressursen er brukerens hvis enten ID-en
                                        eller (for gamle data) e-posten stemmer.
                                    */
                                    ||

                                    /*
                                        Støtte for eldre ressurser
                                        uten OwnerUserId.
                                    */
                                    (
                                        resource.OwnerUserId
                                            == null

                                        // && betyr «og»: begge delene må stemme.
                                        &&

                                        resource.OwnerEmail
                                            == userEmail)
                            )
                            .OrderByDescending(resource => resource.CreatedAt)
                            .ToListAsync()
                };
        }

        /*
            Sender ViewModel-en til Views/Home/Dashboard.cshtml, som tegner kortene, listen og
            kartet.
        */
        return View(model);
    }

    #endregion

    #region Feilside

    /*
        GET /Home/Error

        ResponseCache med Duration = 0 og NoStore: nettleseren skal aldri lagre feilsiden, så man
        ikke ser en gammel feilmelding.
    */
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(
            new ErrorViewModel
            {
                /*
                    RequestId er en ID for akkurat denne forespørselen. Den vises på feilsiden, så
                    man kan finne feilen igjen i loggen.
                */
                RequestId =
                    Activity.Current?.Id
                    ?? HttpContext.TraceIdentifier
            });
    }

    #endregion
}
