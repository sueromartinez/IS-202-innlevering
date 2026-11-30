/*
    AdminController.cs – administrasjon

    Hva filen gjør: Alt admin kan gjøre: se brukere, endre rolle, deaktivere og aktivere
    brukere, opprette offentlige aktører, se og slette ressursene til en bruker, og lese
    aktivitetsloggen.

    På nettsiden: Admin-sidene «Brukere», «Ressursene til bruker», «Ny offentlig aktør» og
    «Aktivitetslogg».

    Oppgavekrav: 4, 10, 14, 18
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
    Bare Admin. Skriver en vanlig bruker /Admin/Users i adressefeltet, sendes hen til «Ingen
    tilgang».

    Brukeradministrasjon. Kun for Admin.

    Administrator kan:
    - Se alle brukere.
    - Opprette offentlige aktører.
    - Endre roller.
    - Deaktivere og reaktivere kontoer.
    - Se ressursene til en valgt bruker.
    - Slette ressurser uten tildelingshistorikk.

    Brukerkontoer slettes ikke.
    Historikk over tildelinger skal beholdes.
*/
[Authorize(Roles = IdentitySeeder.AdminRole)]
public class AdminController : Controller
{
    #region Felt og konstruktør

    // Antall rader per side i aktivitetsloggen.
    private const int AuditPageSize = 50;

    // De eneste rollene admin kan velge. Alt annet avvises.
    private static readonly string[] AllowedRoles =
    {
        IdentitySeeder.ResourceProviderRole,
        IdentitySeeder.PublicActorRole,
        IdentitySeeder.AdminRole
    };

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly ApplicationDbContext? _context;

    private readonly ILogger<AdminController>? _logger;

    public AdminController(
        UserManager<ApplicationUser> userManager,
        ApplicationDbContext? context = null,
        ILogger<AdminController>? logger = null)
    {
        _userManager = userManager;
        _context = context;
        _logger = logger;
    }

    #endregion

    #region Brukere

    /*
        GET /Admin/Users – brukerlisten. Deaktiverte brukere er låst ute "for alltid" med
        Identity sin innebygde låsefunksjon.
    */
    [HttpGet]
    public async Task<IActionResult> Users()
    {
        // Adminens egen ID. Brukes til å skjule «Endre rolle» og «Deaktiver» på egen rad.
        string? currentUserId = _userManager.GetUserId(User);

        List<ApplicationUser> users =
            // Alle brukerne, sortert på navn. _userManager.Users er tabellen AspNetUsers.
            await _userManager.Users
                .AsNoTracking()
                .OrderBy(user => user.Name)
                .ToListAsync();

        // Rollene til alle brukerne hentes i én spørring i stedet for én per bruker (N+1).
        Dictionary<string, List<string>> rolesByUser = await LoadRolesByUserAsync(users);

        // Én rad per bruker i tabellen på siden «Brukere».
        List<AdminUserViewModel> model = new List<AdminUserViewModel>();

        foreach (ApplicationUser user in users)
        {
            List<string> roles =
                // Slår opp rollene til brukeren i tabellen fra LoadRolesByUserAsync.
                rolesByUser.TryGetValue(user.Id, out List<string>? userRoles)
                    ? userRoles
                    : new List<string>();

            /*
                LockoutEnd er tidspunktet en låsing varer til. Ligger det i fremtiden, er brukeren
                låst nå.
            */
            bool isLocked =
                user.LockoutEnd.HasValue
                && user.LockoutEnd.Value
                    > DateTimeOffset.UtcNow;

            /*
                Deaktivering låser «for alltid» (over 50 år frem). En vanlig låsing etter feil
                passord varer bare 10 minutter.
            */
            bool isDeactivated =
                isLocked
                && user.LockoutEnd!.Value
                    > DateTimeOffset.UtcNow.AddYears(50);

            model.Add(new AdminUserViewModel
            {
                Id = user.Id,

                Name =
                    string.IsNullOrWhiteSpace(user.Name)
                        ? "(uten navn)"
                        : user.Name,

                Email = user.Email ?? string.Empty,

                Role =
                    roles.Count == 0
                        ? "Ingen rolle"
                        // Viser den viktigste rollen, etter samme regel som resten av portalen.
                        : UserRoles.PrimaryRole(roles),

                IsDeactivated = isDeactivated,

                IsTemporarilyLocked = isLocked && !isDeactivated,

                IsCurrentUser = user.Id == currentUserId,

                CreatedAt = user.CreatedAt
            });
        }

        // Viser Views/Admin/Users.cshtml med tabellen og knappene.
        return View(model);
    }

    /*
        POST /Admin/ChangeRole
        Endre rolle. Admin kan ikke endre sin egen rolle, så ingen låser seg selv ute.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangeRole(string userId, string role)
    {
        // Godtar bare de tre kjente rollene. Alt annet er tuklet med i skjemaet.
        if (!AllowedRoles.Contains(role))
        {
            return BadRequest();
        }

        // Admin kan ikke endre sin egen rolle.
        if (userId == _userManager.GetUserId(User))
        {
            TempData["AdminError"] = "Du kan ikke endre din egen rolle.";

            return RedirectToAction(nameof(Users));
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return NotFound();
        }

        /*
            Rollene brukeren har i dag. De fjernes, og den nye legges til, så brukeren alltid har
            nøyaktig én rolle.
        */
        IList<string> currentRoles = await _userManager.GetRolesAsync(user);

        await _userManager.RemoveFromRolesAsync(user, currentRoles);

        await _userManager.AddToRoleAsync(user, role);

        /*
            Gjør brukerens gamle innlogging ugyldig, så den nye rollen gjelder med en gang.

            Begrep: sikkerhetsstempelet er en verdi som ligger i innloggingscookien. Når det endres,
            blir gamle cookies ugyldige, og brukeren må logge inn på nytt.
        */
        await _userManager.UpdateSecurityStampAsync(user);

        await this.AuditAsync(
            AuditActions.RoleChanged,
            $"{user.Name} ({user.Email}): {string.Join(", ", currentRoles)} → {role}");

        // Grønn melding øverst på «Brukere».
        TempData["AdminSuccess"] = $"Rollen til {user.Name} ble endret.";

        return RedirectToAction(nameof(Users));
    }

    /*
        POST /Admin/Deactivate
        Deaktiver bruker. Brukeren kastes ut og kommer ikke inn igjen, men dataene
        beholdes.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Deactivate(string userId)
    {
        // Admin kan ikke deaktivere seg selv.
        if (userId == _userManager.GetUserId(User))
        {
            TempData["AdminError"] = "Du kan ikke deaktivere deg selv.";

            return RedirectToAction(nameof(Users));
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return NotFound();
        }

        // Slår på låsing for brukeren...
        await _userManager.SetLockoutEnabledAsync(user, true);

        // ...og låser til år 9999. Identity nekter innlogging så lenge låsingen varer.
        await _userManager.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);

        /*
            Ugyldiggjør eksisterende innlogging
            ved neste sikkerhetsstempelkontroll.
        */

        // Kaster brukeren ut av innlogginger som allerede er aktive.
        await _userManager.UpdateSecurityStampAsync(user);

        await this.AuditAsync(
            AuditActions.UserDeactivated,
            $"{user.Name} ({user.Email}) ble deaktivert");

        TempData["AdminSuccess"] = $"{user.Name} ble deaktivert.";

        return RedirectToAction(nameof(Users));
    }

    // POST /Admin/Reactivate
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reactivate(string userId)
    {
        ApplicationUser? user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return NotFound();
        }

        // null betyr ingen låsing. Brukeren kan logge inn igjen.
        await _userManager.SetLockoutEndDateAsync(user, null);

        // Nullstiller telleren for feil passord.
        await _userManager.ResetAccessFailedCountAsync(user);

        await this.AuditAsync(
            AuditActions.UserReactivated,
            $"{user.Name} ({user.Email}) ble reaktivert");

        TempData["AdminSuccess"] = $"{user.Name} kan logge inn igjen.";

        return RedirectToAction(nameof(Users));
    }

    #endregion

    #region Ressursene til en bruker

    /*
        GET /Admin/UserResources
        Ressursene til én bruker.
    */
    [HttpGet]
    public async Task<IActionResult> UserResources(string userId)
    {
        if (string.IsNullOrWhiteSpace(userId))
        {
            return BadRequest("Bruker-ID mangler.");
        }

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return NotFound("Brukeren finnes ikke.");
        }

        // Rollen vises øverst på siden, sammen med navn og kontaktinfo.
        IList<string> roles = await _userManager.GetRolesAsync(user);

        string role =
            roles.FirstOrDefault()
            ?? "Ingen rolle";

        // --- Brukerinformasjon til view ---

        // Opplysningene om brukeren sendes til viewet med ViewBag.
        ViewBag.ManagedUserId = user.Id;

        ViewBag.ManagedUserName =
            string.IsNullOrWhiteSpace(user.Name)
                ? "(uten navn)"
                : user.Name;

        ViewBag.ManagedUserEmail = user.Email ?? string.Empty;

        ViewBag.ManagedUserPhone = user.PhoneNumber ?? string.Empty;

        ViewBag.ManagedUserRole = role;

        ViewBag.ManagedUserCreatedAt = user.CreatedAt;

        if (_context is null)
        {
            // Begrep: throw kaster en feil. Den fanges av ASP.NET, som viser feilsiden.
            throw new InvalidOperationException("Databasetilkoblingen er ikke tilgjengelig.");
        }

        // --- Hent ressursene ---

        string? ownerEmail = user.Email;

        /*
            OwnerUserId er hovedkoblingen.

            Eldre ressurser kan mangle OwnerUserId.
            Da brukes OwnerEmail som reserve.

            Ressurser som tilhører en annen
            bruker-ID skal aldri tas med.
        */

        // Alle ressursene brukeren eier, nyeste først.
        List<Resource> resources =
            await _context.Resources
                .AsNoTracking()
                .Where(resource =>

                    resource.OwnerUserId == user.Id

                    ||

                    (
                        resource.OwnerUserId == null
                        &&
                        ownerEmail != null
                        &&
                        resource.OwnerEmail == ownerEmail)
                )
                .OrderByDescending(resource => resource.CreatedAt)
                .ToListAsync();

        return View(resources);
    }

    /*
        POST /Admin/DeleteUserResource
        Admin sletter en ressurs, med samme sperrer som for eieren (ikke opptatt, ikke
        historikk).

        Sletter en ressurs som tilhører den
        angitte brukeren.

        Sikkerhetskontroller:

        1. Kun Admin har tilgang.
        2. POST med antiforgery-token.
        3. Brukeren må eksistere.
        4. Ressursen må tilhøre brukeren.
        5. Opptatte ressurser kan ikke slettes.
        6. Ressurser med tildelingshistorikk
           kan ikke slettes.

        Dette hindrer at vi mister historikk
        gjennom cascade delete.
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteUserResource(string userId, int resourceId)
    {
        // --- Kontroller inndata ---

        // Ugyldige verdier fra skjemaet gir 400.
        if (string.IsNullOrWhiteSpace(userId) || resourceId <= 0)
        {
            return BadRequest("Ugyldig bruker eller ressurs.");
        }

        // --- Kontroller bruker ---

        ApplicationUser? user = await _userManager.FindByIdAsync(userId);

        if (user is null)
        {
            return NotFound("Brukeren finnes ikke.");
        }

        if (_context is null)
        {
            throw new InvalidOperationException("Databasetilkoblingen er ikke tilgjengelig.");
        }

        // --- Finn ressursen og kontroller eierskap ---

        // Ressursen må finnes OG tilhøre brukeren admin ser på.
        Resource? resource =
            await _context.Resources
                .FirstOrDefaultAsync(item =>

                    item.Id == resourceId

                    &&

                    (
                        item.OwnerUserId == user.Id

                        ||

                        (
                            item.OwnerUserId == null
                            &&
                            user.Email != null
                            &&
                            item.OwnerEmail == user.Email)
                    ));

        if (resource is null)
        {
            /*
                Ikke slett en ressurs som ikke
                eksisterer eller ikke tilhører
                den valgte brukeren.
            */

            return NotFound("Ressursen finnes ikke hos denne brukeren.");
        }

        // --- Beskytt opptatte ressurser ---

        // Opptatte ressurser kan ikke slettes, heller ikke av admin.
        if (resource.Status == ResourceStatus.Busy)
        {
            TempData["AdminError"] =
                $"Ressursen «{resource.ResourceName}» " +
                "kan ikke slettes fordi den er opptatt " +
                "med et behov.";

            /*
                Tilbake til ressurslisten for samme bruker. new { userId } legger ?userId=... i
                adressen.
            */
            return RedirectToAction(
                nameof(UserResources),
                new { userId });
        }

        // --- Kontroller tildelingshistorikk ---

        /*
            Databaseoppsettet har cascade delete
            mellom Resource og NeedAssignment.

            Derfor må vi kontrollere at ingen
            tildelinger er knyttet til ressursen.

            Vi beskytter både:
            - Ventende forespørsler
            - Bekreftede tildelinger
            - Avslåtte forespørsler
            - Avbrutte forespørsler

            Alle disse kan være viktige
            for historikken i Beredskapsportalen.
        */

        // Har ressursen forespørsler? Da må historikken beholdes.
        bool hasAssignments =
            await _context.NeedAssignments
                .AsNoTracking()
                .AnyAsync(assignment => assignment.ResourceId == resource.Id);

        if (hasAssignments)
        {
            TempData["AdminError"] =
                $"Ressursen «{resource.ResourceName}» " +
                "kan ikke slettes fordi den har " +
                "tilknyttede forespørsler eller " +
                "tildelingshistorikk. " +
                "Historikken må beholdes.";

            return RedirectToAction(
                nameof(UserResources),
                new { userId });
        }

        // --- Slett ressursen ---

        // ID og navn lagres før slettingen, til loggen og meldingen.
        int deletedResourceId = resource.Id;

        string deletedResourceName = resource.ResourceName;

        _context.Resources.Remove(resource);

        try
        {
            await _context.SaveChangesAsync();
        }

        /*
            Begrep: DbUpdateException kommer når databasen avviser en endring, for eksempel på grunn
            av en kobling til en annen tabell.
        */
        catch (DbUpdateException exception)
        {
            /*
                Dersom databasen avviser sletting,
                beholder vi ressursen og viser
                en forståelig feilmelding.

                Dette kan blant annet skje dersom
                en ny tilknytning oppstår samtidig
                som administrator forsøker å slette.
            */

            _logger?.LogError(
                exception,
                "Administrator kunne ikke slette " +
                "ressurs {ResourceId} for bruker {UserId}.",
                deletedResourceId,
                userId);

            TempData["AdminError"] =
                "Ressursen kunne ikke slettes. " +
                "Prøv igjen eller kontroller om " +
                "den har nye tilknytninger.";

            return RedirectToAction(
                nameof(UserResources),
                new { userId });
        }

        // --- Loggfør handlingen ---

        // Hvilken admin som slettet, til loggen.
        string? adminId = _userManager.GetUserId(User);

        _logger?.LogInformation(
            "Administrator {AdminId} slettet " +
            "ressurs {ResourceId} for bruker {UserId}.",
            adminId,
            deletedResourceId,
            userId);

        // --- Vis bekreftelse ---

        await this.AuditAsync(
            AuditActions.ResourceDeleted,
            $"Administrator slettet ressurs #{deletedResourceId} «{deletedResourceName}» (eier {userId})");

        TempData["AdminSuccess"] =
            $"Ressursen «{deletedResourceName}» " +
            "ble slettet.";

        return RedirectToAction(
            nameof(UserResources),
            new { userId });
    }

    #endregion

    #region Opprett offentlig aktør

    /*
        GET /Admin/CreatePublicActor
        Skjemaet for ny offentlig aktør. Offentlige aktører kan ikke registrere seg selv,
        så vi vet at de som ser alle ressursene er godkjent av admin.
    */
    [HttpGet]
    public IActionResult CreatePublicActor()
    {
        // Tomt skjema med navn, e-post og passord.
        return View(new CreatePublicActorViewModel());
    }

    // POST /Admin/CreatePublicActor
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePublicActor(CreatePublicActorViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        string email = model.Email.Trim();

        // E-posten kan ikke være i bruk fra før.
        if (await _userManager.FindByEmailAsync(email) is not null)
        {
            ModelState.AddModelError(
                nameof(model.Email),
                "Det finnes allerede en bruker " +
                "med denne e-posten.");

            return View(model);
        }

        ApplicationUser user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            Name = model.Name.Trim(),
            // Admin oppretter kontoen, så e-posten regnes som bekreftet med en gang.
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow
        };

        // Lagrer brukeren. Passordet lagres som hash.
        IdentityResult result = await _userManager.CreateAsync(user, model.Password);

        if (!result.Succeeded)
        {
            foreach (IdentityError error in result.Errors)
            {
                ModelState.AddModelError(string.Empty, error.Description);
            }

            return View(model);
        }

        // Gir rollen offentlig aktør.
        await _userManager.AddToRoleAsync(user, IdentitySeeder.PublicActorRole);

        await this.AuditAsync(
            AuditActions.UserCreated,
            $"Opprettet offentlig aktør {user.Name} ({user.Email})");

        TempData["AdminSuccess"] = $"{user.Name} ble opprettet som offentlig aktør.";

        return RedirectToAction(nameof(Users));
    }

    #endregion

    #region Aktivitetslogg

    /*
        GET /Admin/AuditLog – aktivitetsloggen med filter og 50 rader per side. Bare den siden
        som vises, hentes fra databasen.
    */
    [HttpGet]
    public async Task<IActionResult> AuditLog(
        // Ikke «action»: det navnet er reservert for ruten i MVC.
        string? handling,
        string? q,
        int days = 7,
        int page = 1)
    {
        if (_context is null)
        {
            return Problem("Databasen er ikke tilgjengelig.");
        }

        /*
            Bare faste valg for periode godtas.

            Bare 1, 7, 30 eller 365 dager er lov. Alt annet blir 7. is 1 or 7 ... er et mønster som
            sjekker flere verdier.
        */
        days = days is 1 or 7 or 30 or 365 ? days : 7;

        // Sidenummeret kan ikke være lavere enn 1.
        page = Math.Max(1, page);

        // Starttidspunktet for perioden, for eksempel 7 dager tilbake.
        DateTime since = DateTime.UtcNow.AddDays(-days);

        // Starter spørringen. Filtrene under legges til før den sendes til databasen.
        IQueryable<AuditLogEntry> query =
            _context.AuditLog
                .AsNoTracking()
                .Where(entry => entry.Timestamp >= since);

        // Filter på type handling, valgt i nedtrekkslisten (for eksempel «Innlogging»).
        if (!string.IsNullOrWhiteSpace(handling))
        {
            query = query.Where(entry => entry.Action == handling);
        }

        // Fritekstsøk i e-post og detaljer. Contains blir til LIKE '%tekst%' i SQL.
        if (!string.IsNullOrWhiteSpace(q))
        {
            string search = q.Trim();

            query = query.Where(entry =>
                (entry.UserEmail != null && entry.UserEmail.Contains(search))
                || entry.Details.Contains(search));
        }

        // Totalt antall treff, til sidenummereringen.
        int total = await query.CountAsync();

        List<AuditLogEntry> entries =
            await query
                .OrderByDescending(entry => entry.Timestamp)
                .ThenByDescending(entry => entry.Id)
                // Hopper over radene på sidene før. Side 2 hopper over de første 50.
                .Skip((page - 1) * AuditPageSize)
                .Take(AuditPageSize)
                .ToListAsync();

        /*
            Antall per handling i perioden, til oppsummeringen øverst.

            Teller antall av hver handling i perioden. GroupBy + Count blir GROUP BY i SQL.
        */
        Dictionary<string, int> counts =
            await _context.AuditLog
                .AsNoTracking()
                .Where(entry => entry.Timestamp >= since)
                .GroupBy(entry => entry.Action)
                .Select(group => new { group.Key, Count = group.Count() })
                .ToDictionaryAsync(item => item.Key, item => item.Count);

        // Sender radene, filtrene og tallene til Views/Admin/AuditLog.cshtml.
        return View(new AuditLogViewModel
        {
            Entries = entries,
            Action = string.IsNullOrWhiteSpace(handling) ? null : handling,
            Query = string.IsNullOrWhiteSpace(q) ? null : q.Trim(),
            Days = days,
            Page = page,
            TotalCount = total,
            PageSize = AuditPageSize,
            ActionCounts = counts
        });
    }

    #endregion

    #region Hjelpemetoder

    /*
        Henter rollene til brukerne som en oppslagstabell: bruker-ID → rollenavn. Med databasen
        tilgjengelig skjer det i én spørring (JOIN mellom AspNetUserRoles og AspNetRoles). Uten
        database (i noen tester) spør vi UserManager for hver bruker.
    */
    private async Task<Dictionary<string, List<string>>> LoadRolesByUserAsync(
        List<ApplicationUser> users)
    {
        // I noen tester finnes ingen database. Da spør vi UserManager for hver bruker i stedet.
        if (_context is null)
        {
            Dictionary<string, List<string>> result = new Dictionary<string, List<string>>();

            foreach (ApplicationUser user in users)
            {
                IList<string> roles = await _userManager.GetRolesAsync(user);

                result[user.Id] = roles.ToList();
            }

            return result;
        }

        /*
            Kobler AspNetUserRoles (bruker-ID, rolle-ID) med AspNetRoles (rolle-ID, rollenavn).
            Begrep: Join slår sammen to tabeller der verdiene er like, som JOIN i SQL.
        */
        var userRoles =
            await _context.UserRoles
                .AsNoTracking()
                .Join(
                    _context.Roles,
                    userRole => userRole.RoleId,
                    role => role.Id,
                    (userRole, role) => new { userRole.UserId, RoleName = role.Name })
                .ToListAsync();

        // Grupperer per bruker og lager oppslagstabellen bruker-ID → liste med rollenavn.
        return userRoles
            .Where(item => item.RoleName != null)
            .GroupBy(item => item.UserId)
            .ToDictionary(
                group => group.Key,
                group => group.Select(item => item.RoleName!).ToList());
    }

    #endregion
}
