/*
    NotificationBellViewComponent.cs – varselklokka

    Hva filen gjør: Teller uleste varsler for den innloggede og tegner klokka. En View Component
    er som en liten controller med egen visning, som kan legges inn i menyen på alle sider.

    På nettsiden: Tallet på klokka i menyen.

    Oppgavekrav: 19
*/

using System.Security.Claims;
using FirstWebAppInDocker.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.ViewComponents;

/*
    Viser varselklokken i menyen med antall uleste varsler.
    Brukes fra _TopNavigation og andre headere med
    @await Component.InvokeAsync("NotificationBell").
*/
public class NotificationBellViewComponent : ViewComponent
{
    /*
        Begrep: en ViewComponent er en liten, selvstendig del av en side med sin egen kode, litt som
        en mini-controller. Her: klokka i menyen, som vises på alle sider.
    */
    #region Felt og konstruktør

    private readonly ApplicationDbContext _context;

    public NotificationBellViewComponent(ApplicationDbContext context)
    {
        _context = context;
    }

    #endregion

    #region Varselklokke

    // Kjøres hver gang en side med menyen lastes.
    public async Task<IViewComponentResult> InvokeAsync()
    {
        // Bruker-ID fra innloggingscookien. Tom hvis ingen er innlogget.
        string? userId = UserClaimsPrincipal.FindFirstValue(ClaimTypes.NameIdentifier);

        int unreadCount = 0;

        if (!string.IsNullOrEmpty(userId))
        {
            unreadCount =
                /*
                    Teller uleste varsler i databasen. Indeksen på (UserId, IsRead) i
                    ApplicationDbContext gjør dette raskt.
                */
                await _context.Notifications
                    .CountAsync(notification =>
                        notification.UserId == userId
                        && !notification.IsRead);
        }

        /*
            Viser Views/Shared/Components/NotificationBell/Default.cshtml med tallet. På nettsiden:
            det røde tallet på klokka.
        */
        return View(unreadCount);
    }

    #endregion
}
