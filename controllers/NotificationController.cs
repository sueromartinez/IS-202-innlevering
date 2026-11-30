/*
    NotificationController.cs – varsler

    Hva filen gjør: Viser den innloggede brukerens varsler og markerer dem som lest.

    På nettsiden: Siden «Varsler». Nye varsler er uthevet første gang de vises. Tallet på klokka
    kommer fra NotificationBellViewComponent.

    Oppgavekrav: 10, 18
*/

using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Controllers;

/*
    Varsellisten bak varselklokken. Alle innloggede brukere har en.

    [Authorize] på klassen betyr at alle sidene her krever innlogging. Varsler er personlige.
*/
[Authorize]
public class NotificationController : Controller
{
    #region Felt og konstruktør

    private readonly ApplicationDbContext _context;

    private readonly UserManager<ApplicationUser> _userManager;

    public NotificationController(
        ApplicationDbContext context,
        UserManager<ApplicationUser> userManager)
    {
        _context = context;
        _userManager = userManager;
    }

    #endregion

    #region Varsler

    /*
        GET /Notification
        Viser de siste varslene. Uleste varsler vises uthevet
        én gang, og markeres deretter som lest.
    */
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        /*
            ID-en til den innloggede brukeren, hentet fra innloggingscookien. ! betyr at vi vet den
            ikke er null, fordi [Authorize] krever innlogging.
        */
        string userId = _userManager.GetUserId(User)!;

        List<Notification> notifications =
            /*
                Henter bare denne brukerens varsler, nyeste først, og maks 50 så siden ikke blir for
                lang.
            */
            await _context.Notifications
                .Where(notification => notification.UserId == userId)
                .OrderByDescending(notification => notification.CreatedAt)
                .Take(50)
                .ToListAsync();

        /*
            Lager en kopi av lest-status før den endres,
            slik at visningen kan utheve de som var nye.

            Begrep: HashSet er en samling uten duplikater som er rask å slå opp i. Viewet sjekker
            for hvert varsel om ID-en er i settet, og viser det i så fall uthevet.
        */
        HashSet<int> unreadIds =
            notifications
                .Where(notification => !notification.IsRead)
                .Select(notification => notification.Id)
                .ToHashSet();

        /*
            Nå har brukeren sett varslene, så alle markeres som lest. Da forsvinner tallet på
            varselklokka i menyen.
        */
        foreach (Notification notification in notifications)
        {
            notification.IsRead = true;
        }

        // Lagrer IsRead = true i databasen. EF Core har fulgt med på endringene og lager én UPDATE.
        await _context.SaveChangesAsync();

        // Sender listen over nye varsler til viewet.
        ViewBag.UnreadIds = unreadIds;

        // Viser Views/Notification/Index.cshtml med listen.
        return View(notifications);
    }

    #endregion
}
