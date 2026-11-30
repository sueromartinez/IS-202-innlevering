/*
    DemoDataSeeder.cs – eksempeldata

    Hva filen gjør: Fyller en tom database med oppdiktede ressurser, behov og testbrukere.
    Kjøres bare i utviklingsmiljøet.

    På nettsiden: Gjør at kart, lister og dashbord har innhold første gang man åpner portalen.

    Oppgavekrav: 4
*/

using FirstWebAppInDocker.Models;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Data;

/*
    Fyller en tom database med falske data for demo (EXPO):
    to ressursleverandører med ressurser rundt Grimstad, Arendal,
    Lillesand og Kristiansand, og noen behov fra den offentlige testbrukeren.

    Gjør ingenting hvis det allerede finnes ressurser eller behov.
    Alle personer, firma og telefonnummer er oppdiktet.
*/
public static class DemoDataSeeder
{
    #region Konstanter og felt

    public const string VolunteerEmail = "frivillig@beredskap.no";

    public const string CompanyEmail = "entreprenor@beredskap.no";

    // Passordet til demobrukerne. Brukes bare lokalt i utviklingsmiljøet, aldri i drift.
    private const string DemoPassword = "Test123!";

    /*
        Eldre versjoner av demodataene hadde adresser i fritekst
        («Arendal», «Lillesand» ...) uten kommune. Rapportene viste dem da
        som «Ukjent kommune». Her byttes de til samme format som skjemaet
        lager: «sted, postnummer poststed – kommune kommune».
        Bare demoressurser endres, og bare hvis adressen er helt lik den gamle.

        Oppslagstabell: gammel adresse → ny adresse i riktig format.
    */
    private static readonly Dictionary<string, string> LegacyDemoAddresses = new()
    {
        ["Grimstad gjestehavn"] = "Grimstad gjestehavn, 4876, Grimstad – Grimstad kommune",
        ["Fevik"] = "Fevik, 4870, Fevik – Grimstad kommune",
        ["Grimstad"] = "Grimstad sentrum, 4876, Grimstad – Grimstad kommune",
        ["Arendal industriområde"] = "Arendal industriområde, 4848, Arendal – Arendal kommune",
        ["Lillesand"] = "Lillesand sentrum, 4790, Lillesand – Lillesand kommune",
        ["Kristiansand øst"] = "Kristiansand øst, 4630, Kristiansand S – Kristiansand kommune",
        ["Arendal"] = "Arendal sentrum, 4836, Arendal – Arendal kommune",
        ["Landvik"] = "Landvik, 4885, Grimstad – Grimstad kommune"
    };

    #endregion

    #region Oppstart

    public static async Task SeedAsync(IServiceProvider services)
    {
        using IServiceScope scope = services.CreateScope();

        ApplicationDbContext context = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        UserManager<ApplicationUser> userManager = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        /*
            Finnes det allerede ressurser eller behov, legges det ikke inn demodata på nytt. Da blir
            ikke testdataene dine overskrevet ved omstart.
        */
        if (await context.Resources.AnyAsync() || await context.Needs.AnyAsync())
        {
            /*
                Databasen er allerede fylt. Retter bare gamle demoadresser,
                så demoressursene havner i riktig kommune i rapportene.
            */
            await FixLegacyDemoAddressesAsync(context);
            return;
        }

        // Behovene eies av den offentlige testbrukeren fra IdentitySeeder.
        ApplicationUser? publicActor =
            await userManager.FindByEmailAsync(IdentitySeeder.PublicActorEmail);

        /*
            Lager de to demobrukerne hvis de ikke finnes. På nettsiden: man kan logge inn som
            frivillig@beredskap.no og se ressursene deres.
        */
        ApplicationUser volunteer =
            await EnsureUserAsync(userManager, VolunteerEmail, "Kari Frivillig");

        ApplicationUser company =
            await EnsureUserAsync(userManager, CompanyEmail, "Sørlandet Maskin AS (demo)");

        /*
            AddRange legger mange ressurser i kø for lagring samtidig. Koordinatene er ekte steder
            på Sørlandet, så de havner riktig på kartet.
        */
        context.Resources.AddRange(
            CreateResource(volunteer, ResourceType.Boat, "Sjark med påhengsmotor",
                "5,5 m båt, kan frakte personer og utstyr i grunt vann.", 1, "6 personer",
                "Hele døgnet ved varsel", "Grimstad gjestehavn, 4876, Grimstad – Grimstad kommune", 58.3399, 8.5950, "90000001"),

            CreateResource(volunteer, ResourceType.Generator, "Bensinaggregat 3 kW",
                "Bærbart aggregat, nok til lys, varme og lading.", 2, "3 kW",
                "Kvelder og helg", "Fevik, 4870, Fevik – Grimstad kommune", 58.3797, 8.6886, "90000001"),

            CreateResource(volunteer, ResourceType.Personnel, "Frivillige fra idrettslaget",
                "Gruppe som kan bære, fylle sandsekker og hjelpe med evakuering.", 8, "8 personer",
                "Etter avtale", "Grimstad sentrum, 4876, Grimstad – Grimstad kommune", 58.3436, 8.5838, "90000001"),

            CreateResource(company, ResourceType.Machinery, "Hjullaster",
                "Hjullaster med skuffe, kan flytte masser og rydde veier.", 1, "2,5 m³ skuffe",
                "Hverdager 07–16, ellers ved behov", "Arendal industriområde, 4848, Arendal – Arendal kommune", 58.4570, 8.7500, "90000002"),

            CreateResource(company, ResourceType.SandAndGravel, "Sand og sandsekker",
                "Tørr sand og 500 tomme sandsekker på lager.", 500, "20 tonn sand",
                "Hele døgnet", "Lillesand sentrum, 4790, Lillesand – Lillesand kommune", 58.2500, 8.3780, "90000002"),

            CreateResource(company, ResourceType.Transport, "Lastebil med kran",
                "Lastebil som kan frakte aggregat, sand og maskiner.", 1, "12 tonn",
                "Hverdager", "Kristiansand øst, 4630, Kristiansand S – Kristiansand kommune", 58.1530, 8.0400, "90000002"),

            CreateResource(company, ResourceType.Drone, "Drone med varmekamera",
                "Sertifisert operatør med drone for søk og observasjon.", 1, "40 min flytid",
                "Ved varsel", "Arendal sentrum, 4836, Arendal – Arendal kommune", 58.4615, 8.7725, "90000002"),

            CreateResource(volunteer, ResourceType.Premises, "Grendehus med kjøkken",
                "Oppvarmet lokale som kan brukes til evakuerte.", 1, "60 personer",
                "Hele døgnet", "Landvik, 4885, Grimstad – Grimstad kommune", 58.3570, 8.5170, "90000001"));

        /*
            Noen behov eid av den offentlige testbrukeren, så Koordinering og «Finn ressurser» har
            noe å vise.
        */
        context.Needs.AddRange(
            CreateNeed(publicActor?.Id, ResourceType.SandAndGravel, NeedPriority.Acute, 200,
                "Flom i Grimstad sentrum. Trenger sandsekker for å beskytte bygg ved havna.", 58.3405, 8.5934),

            CreateNeed(publicActor?.Id, ResourceType.Boat, NeedPriority.Acute, 2,
                "Evakuering av beboere i lavtliggende områder i Grimstad sentrum.", 58.3418, 8.5905),

            CreateNeed(publicActor?.Id, ResourceType.Generator, NeedPriority.Planned, 3,
                "Reservestrøm til sykehjem i Arendal ved varslet uvær.", 58.4630, 8.7660),

            CreateNeed(publicActor?.Id, ResourceType.Drone, NeedPriority.Planned, 1,
                "Oversiktsbilder av flomområdet langs Nidelva.", 58.4300, 8.7100));

        // Lagrer alt i én omgang.
        await context.SaveChangesAsync();
    }

    #endregion

    #region Hjelpemetoder

    private static async Task FixLegacyDemoAddressesAsync(ApplicationDbContext context)
    {
        // De gamle adressene vi leter etter.
        List<string> oldAddresses = LegacyDemoAddresses.Keys.ToList();

        List<Resource> legacy =
            await context.Resources
                .Where(resource =>
                    (resource.OwnerEmail == VolunteerEmail || resource.OwnerEmail == CompanyEmail)
                    && resource.Address != null
                    && oldAddresses.Contains(resource.Address))
                .ToListAsync();

        if (legacy.Count == 0)
        {
            return;
        }

        foreach (Resource resource in legacy)
        {
            // Bytter til den nye adressen fra oppslagstabellen.
            resource.Address = LegacyDemoAddresses[resource.Address!];
        }

        await context.SaveChangesAsync();
    }

    private static async Task<ApplicationUser> EnsureUserAsync(
        UserManager<ApplicationUser> userManager,
        string email,
        string name)
    {
        // Lager brukeren bare hvis den ikke finnes fra før.
        ApplicationUser? user = await userManager.FindByEmailAsync(email);

        if (user is null)
        {
            user = new ApplicationUser
            {
                UserName = email,
                Email = email,
                Name = name,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };

            IdentityResult result = await userManager.CreateAsync(user, DemoPassword);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException($"Kunne ikke opprette demobruker {email}.");
            }
        }

        // Sørger for at demobrukeren har rollen frivillig.
        if (!await userManager.IsInRoleAsync(user, IdentitySeeder.ResourceProviderRole))
        {
            await userManager.AddToRoleAsync(user, IdentitySeeder.ResourceProviderRole);
        }

        return user;
    }

    // Hjelpemetode som lager én ressurs, så listen over blir kort og lett å lese.
    private static Resource CreateResource(
        ApplicationUser owner,
        ResourceType type,
        string name,
        string description,
        int quantity,
        string capacity,
        string availability,
        string address,
        double latitude,
        double longitude,
        string phone)
    {
        return new Resource
        {
            ResourceType = type,
            ResourceName = name,
            Description = description,
            Quantity = quantity,
            Capacity = capacity,
            Availability = availability,
            Address = address,
            Latitude = latitude,
            Longitude = longitude,
            ContactEmail = owner.Email,
            ContactPhoneCountryCode = "+47",
            ContactPhoneNumber = phone,
            OwnerUserId = owner.Id,
            OwnerEmail = owner.Email!,
            Status = ResourceStatus.Available,
            CreatedAt = DateTime.UtcNow
        };
    }

    // Hjelpemetode som lager ett behov.
    private static Need CreateNeed(
        string? ownerUserId,
        ResourceType type,
        NeedPriority priority,
        int quantity,
        string description,
        double latitude,
        double longitude)
    {
        return new Need
        {
            ResourceType = type,
            Priority = priority,
            Quantity = quantity,
            Description = description,
            Latitude = latitude,
            Longitude = longitude,
            // Den offentlige testbrukeren eier behovene.
            OwnerUserId = ownerUserId,
            OwnerEmail = IdentitySeeder.PublicActorEmail,
            Status = NeedStatus.New
        };
    }

    #endregion
}
