/*
    SamiTools.cs – verktøyene Sami kan bruke

    Hva filen gjør: Hvert verktøy har et navn, en beskrivelse og en liste over hva det trenger
    (det modellen ser). Når modellen ber om et verktøy, kjører ExecuteAsync riktig C#-metode.
    Viktigste regel: Sami kan aldri gjøre mer enn brukeren selv har lov til.
    - Hvilke verktøy Sami får, avhenger av rollen.
    - Rollen sjekkes på nytt før hvert verktøy kjøres.
    - Sami sender aldri forespørsler og lagrer aldri ressurser selv. Han lager forslag og utkast
      som vises som kort med en knapp, og brukeren må trykke selv.

    På nettsiden: Forslagskortene med «Send forespørsel» og ressursutkastene med «Registrer
    ressursen» i chatten.

    Oppgavekrav: 10, 14
*/

using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services.Matching;
using FirstWebAppInDocker.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Services.Ai;

// De tre rollene Sami skiller mellom. SamiController gjør Identity-rollen om til en av disse.
public enum SamiRole
{
    Volunteer,
    PublicActor,
    Admin
}

/*
    Hvem Sami snakker med. Rollen bestemmer hvilke verktøy
    modellen får se og får lov til å bruke.
*/
public class SamiContext
{
    // Brukerens ID. Verktøyene bruker den til å finne «mine» ressurser.
    public string UserId { get; init; } = string.Empty;

    public string UserName { get; init; } = string.Empty;

    // Rollen bestemmer hvilke verktøy modellen får se og bruke.
    public SamiRole Role { get; init; }
}

/*
    Et forslag fra Sami om å koble en ressurs til et behov.
    Vises som et kort i chatten med en "Send forespørsel"-knapp.
    Ingenting lagres før et menneske trykker på knappen.
*/
public class SamiSuggestion
{
    public int NeedId { get; init; }

    public int ResourceId { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public string ResourceTypeName { get; init; } = string.Empty;

    public string NeedDescription { get; init; } = string.Empty;

    // Avstanden er regnet ut av systemet, ikke av modellen.
    public double DistanceKm { get; init; }

    public string Reason { get; init; } = string.Empty;
}

/*
    Et utkast til en ny ressurs som Sami har fylt ut for en frivillig.
    Vises som et kort i chatten med knappen "Registrer ressursen".
    Knappen sender det vanlige registreringsskjemaet, så ressursen
    valideres og lagres akkurat som når brukeren fyller ut skjemaet selv.
    Feltnavnene er de samme som i RegisterResourceViewModel.
*/
public class SamiResourceDraft
{
    // Feltene har samme navn som i registreringsskjemaet, så utkastet kan sendes rett dit.
    public string ResourceType { get; init; } = string.Empty;

    public string ResourceTypeName { get; init; } = string.Empty;

    public string ResourceName { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public int Quantity { get; init; }

    public string? Capacity { get; init; }

    public int AvailabilityMonths { get; init; }

    public string AvailabilityName { get; init; } = string.Empty;

    public string StreetAddress { get; init; } = string.Empty;

    public string? PostalLocation { get; init; }

    public string? Municipality { get; init; }

    public double Latitude { get; init; }

    public double Longitude { get; init; }

    public string? ContactPhoneCountryCode { get; init; }

    public string? ContactPhoneNumber { get; init; }
}

/*
    Det Sami har laget i løpet av ett svar, i tillegg til teksten:
    forslag til koblinger og utkast til ressurser. Vises som kort i chatten.
*/
public class SamiTurnOutput
{
    public List<SamiSuggestion> Suggestions { get; } = new();

    public List<SamiResourceDraft> ResourceDrafts { get; } = new();
}

/*
    Verktøyene Sami kan bruke. All tilgang til data går gjennom her.

    Sikkerhet:
    - Hvert verktøy sjekker rollen på nytt, selv om modellen bare
      får se verktøyene den har lov til (forsvar i dybden).
    - Ingen verktøy returnerer kontaktinformasjon (e-post/telefon).
    - Ingen verktøy endrer data. suggest_match og prepare_resource_registration
      lager bare forslag/utkast som brukeren selv må bekrefte.
*/
public class SamiTools
{
    #region Felt og konstruktør

    /*
        Verktøysvarene sendes til modellen som JSON. SnakeCaseLower gir feltnavn som resource_name,
        som modellene forstår godt.
    */
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        // Beholder æ, ø og å som vanlige tegn, så modellen leser dem riktig.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    /*
        Verktøyene. Den siste delen er et JSON-skjema som forteller modellen hvilke opplysninger
        verktøyet trenger.
    */
    private static readonly ChatToolDefinition GetPortalPages = Define(
        "get_portal_pages",
        "Lister sidene i portalen som brukeren har tilgang til, med lenke og forklaring. Bruk når brukeren spør hvor noe er eller hvordan de gjør noe.",
        """{ "type": "object", "properties": {} }""");

    /*
        Hvert verktøy defineres med Define(navn, beskrivelse, JSON-skjema). Beskrivelsen forteller
        modellen når verktøyet skal brukes.
    */
    private static readonly ChatToolDefinition GetResourceTypes = Define(
        "get_resource_types",
        "Lister ressurstypene i portalen (verdi og norsk navn). Bruk før find_nearby_resources for å velge riktige typer.",
        """{ "type": "object", "properties": {} }""");

    private static readonly ChatToolDefinition GetRegistrationRules = Define(
        "get_registration_rules",
        "Gir feltene og valideringsreglene i registreringsskjemaet brukeren bruker (ressurs for frivillige, behov for offentlige aktører).",
        """{ "type": "object", "properties": {} }""");

    private static readonly ChatToolDefinition GetMyResources = Define(
        "get_my_resources",
        "Lister ressursene brukeren selv har registrert, med type og status.",
        """{ "type": "object", "properties": {} }""");

    // For frivillige. Gir bare omtrentlig avstand, aldri nøyaktig sted (personvern).
    private static readonly ChatToolDefinition FindNeedsICanHelpWith = Define(
        "find_needs_i_can_help_with",
        "Finner åpne behov som passer brukerens egne tilgjengelige ressurser. Returnerer bare omtrentlig avstand, ikke eksakt sted.",
        """
        {
          "type": "object",
          "properties": {
            "radius_km": { "type": "number", "description": "Søkeradius i km. Standard 50." }
          }
        }
        """);

    private static readonly ChatToolDefinition GetOpenNeeds = Define(
        "get_open_needs",
        "Lister registrerte behov som ikke er løst (status Ny, Vurderes eller Tildelt), med id, type, prioritet, frist og beskrivelse. Akutte behov først.",
        """
        {
          "type": "object",
          "properties": {
            "resource_type": { "type": "string", "description": "Valgfritt: bare behov av denne ressurstypen (verdi fra get_resource_types)." }
          }
        }
        """);

    private static readonly ChatToolDefinition GetNeedDetails = Define(
        "get_need_details",
        "Henter ett behov med posisjon, status og forespørsler som allerede er sendt.",
        """
        {
          "type": "object",
          "properties": {
            "need_id": { "type": "integer", "description": "Id til behovet." }
          },
          "required": ["need_id"]
        }
        """);

    private static readonly ChatToolDefinition GeocodePlace = Define(
        "geocode_place",
        "Gjør et stedsnavn i Norge om til koordinater, f.eks. 'Grimstad sentrum'. Bruk når brukeren beskriver en hendelse et sted.",
        """
        {
          "type": "object",
          "properties": {
            "place": { "type": "string", "description": "Stedsnavn eller adresse." }
          },
          "required": ["place"]
        }
        """);

    // Hovedverktøyet for offentlige aktører. Bruker samme søk som siden «Finn ressurser».
    private static readonly ChatToolDefinition FindNearbyResources = Define(
        "find_nearby_resources",
        "Finner TILGJENGELIGE ressurser nær et punkt eller et behov, sortert etter avstand (beregnet av systemet). Oppgi enten need_id, eller latitude og longitude.",
        """
        {
          "type": "object",
          "properties": {
            "need_id": { "type": "integer", "description": "Søk rundt dette behovet. Uten resource_types brukes behovets type." },
            "latitude": { "type": "number" },
            "longitude": { "type": "number" },
            "radius_km": { "type": "number", "description": "Søkeradius i km. Standard 50." },
            "resource_types": {
              "type": "array",
              "items": { "type": "string" },
              "description": "Ressurstyper (verdier fra get_resource_types). Tom = alle typer."
            },
            "max_results": { "type": "integer", "description": "Maks antall treff, standard 8." }
          }
        }
        """);

    // Lager bare et forslag. Forespørselen sendes først når et menneske trykker på knappen.
    private static readonly ChatToolDefinition SuggestMatch = Define(
        "suggest_match",
        "Foreslår å koble en ressurs til et registrert behov. Brukeren får et kort med knappen 'Send forespørsel'. Ingenting lagres før brukeren trykker. Bruk bare id-er du har fått fra andre verktøy.",
        """
        {
          "type": "object",
          "properties": {
            "need_id": { "type": "integer" },
            "resource_id": { "type": "integer" },
            "reason": { "type": "string", "description": "Kort begrunnelse (maks 1–2 setninger) som vises til brukeren og den frivillige." }
          },
          "required": ["need_id", "resource_id", "reason"]
        }
        """);

    // Bare for admin.
    private static readonly ChatToolDefinition GetStatistics = Define(
        "get_statistics",
        "Gir tall for hele portalen: antall ressurser per type og status, behov per status og antall brukere.",
        """{ "type": "object", "properties": {} }""");

    private static readonly ChatToolDefinition SearchHelp = Define(
        "search_help",
        "Søker i hjelpeartiklene om hvordan portalen fungerer: innlogging, passord, tofaktor, profil, mørk modus/tema, nivå og poeng, varsler, kart, registrering, forespørsler, koordinering, roller og admin. Bruk dette for ALLE spørsmål om hvordan man gjør noe i portalen.",
        """
        {
          "type": "object",
          "properties": {
            "query": { "type": "string", "description": "Spørsmålet eller noen stikkord, f.eks. 'mørk modus' eller 'gå opp i nivå'." }
          },
          "required": ["query"]
        }
        """);

    private static readonly ChatToolDefinition GetMyLevel = Define(
        "get_my_level",
        "Gir brukerens nåværende nivå, poeng og hvor mange ressurser som mangler til neste nivå.",
        """{ "type": "object", "properties": {} }""");

    // Lager et utkast. Ressursen lagres først når den frivillige trykker «Registrer ressursen».
    private static readonly ChatToolDefinition PrepareResourceRegistration = Define(
        "prepare_resource_registration",
        "Lager et utkast til en ny ressurs for brukeren. Systemet slår opp adressen og sjekker reglene i skjemaet. Brukeren får et kort med knappen «Registrer ressursen»; ingenting lagres før brukeren trykker. Spør brukeren om opplysninger som mangler i stedet for å finne på dem. Lag et nytt utkast hvis brukeren vil endre noe.",
        """
        {
          "type": "object",
          "properties": {
            "resource_type": { "type": "string", "description": "Ressurstype (verdi fra get_resource_types, f.eks. 'Boat')." },
            "resource_name": { "type": "string", "description": "Kort navn, maks 100 tegn, f.eks. 'Sjark med påhengsmotor'." },
            "description": { "type": "string", "description": "Hva ressursen kan brukes til, maks 500 tegn. Skriv den ut fra det brukeren har sagt." },
            "quantity": { "type": "integer", "description": "Antall, minst 1." },
            "capacity": { "type": "string", "description": "Valgfritt, f.eks. '8 personer' eller '3 kW'." },
            "availability_months": { "type": "integer", "description": "Hvor lenge ressursen skal være tilgjengelig: 1, 3, 6, 12, 24 eller 36 måneder." },
            "location": { "type": "string", "description": "Adresse eller sted der ressursen står, f.eks. 'Storgata 5, Grimstad'." },
            "phone_country_code": { "type": "string", "description": "Valgfritt: +47, +45 eller +46. Standard +47." },
            "phone_number": { "type": "string", "description": "Valgfritt telefonnummer for ressursen." }
          },
          "required": ["resource_type", "resource_name", "description", "quantity", "availability_months", "location"]
        }
        """);

    private readonly ApplicationDbContext _context;

    private readonly ResourceMatchingService _matching;

    private readonly NominatimGeocoder _geocoder;

    // Slår opp adresser hos Kartverket når Sami lager et ressursutkast.
    private readonly IAddressLookup _addressLookup;

    public SamiTools(
        ApplicationDbContext context,
        ResourceMatchingService matching,
        NominatimGeocoder geocoder,
        IAddressLookup addressLookup)
    {
        _context = context;
        _matching = matching;
        _geocoder = geocoder;
        _addressLookup = addressLookup;
    }

    #endregion

    #region Verktøyliste

    /*
        Verktøy per rolle. Frivillig: hjelp, egne ressurser, registrere ressurs, behov i
        nærheten.
        Offentlig aktør: åpne behov, finne ressurser, foreslå match. Admin: i tillegg
        statistikk. En ukjent rolle får ingen verktøy.
    */
    public IReadOnlyList<ChatToolDefinition> GetDefinitions(SamiRole role)
    {
        return role switch
        {
            // Frivillig: hjelp, egne ressurser, nivå, ressursutkast og behov de kan hjelpe med.
            SamiRole.Volunteer => new[]
            {
                SearchHelp, GetPortalPages, GetResourceTypes, GetRegistrationRules,
                GetMyResources, GetMyLevel, PrepareResourceRegistration, FindNeedsICanHelpWith
            },

            // Offentlig aktør: behov, stedsoppslag, ressurssøk og forslag til match.
            SamiRole.PublicActor => new[]
            {
                SearchHelp, GetPortalPages, GetResourceTypes, GetRegistrationRules,
                GetOpenNeeds, GetNeedDetails, GeocodePlace,
                FindNearbyResources, SuggestMatch
            },

            // Admin: det samme som offentlig aktør, pluss statistikk.
            SamiRole.Admin => new[]
            {
                SearchHelp, GetPortalPages, GetResourceTypes, GetRegistrationRules,
                GetOpenNeeds, GetNeedDetails, GeocodePlace,
                FindNearbyResources, SuggestMatch, GetStatistics
            },

            // Ukjent rolle får ingen verktøy. Det er tryggere enn å gi alt.
            _ => Array.Empty<ChatToolDefinition>()
        };
    }

    #endregion

    #region Kjør verktøy

    /*
        Utfører et verktøykall og returnerer resultatet som JSON-tekst
        som sendes tilbake til modellen.
    */
    public async Task<string> ExecuteAsync(
        ChatToolCall call,
        SamiContext context,
        SamiTurnOutput output,
        CancellationToken cancellationToken)
    {
        /*
            Modellen kan i teorien be om et verktøy den ikke fikk. Derfor sjekkes rollen en gang til
            her (forsvar i dybden).
        */
        bool allowed = GetDefinitions(context.Role).Any(tool => tool.Name == call.Name);

        if (!allowed)
        {
            return Serialize(new { error = "Dette verktøyet er ikke tilgjengelig for brukeren." });
        }

        try
        {
            /*
                Velger metoden ut fra verktøynavnet modellen sendte. Svaret blir JSON-tekst som går
                tilbake til modellen.
            */
            return call.Name switch
            {
                "search_help" => Serialize(Help(call.Arguments, context.Role)),
                "get_my_level" => await MyLevelAsync(context, cancellationToken),
                "prepare_resource_registration" => await PrepareResourceAsync(call.Arguments, output, cancellationToken),
                "get_portal_pages" => Serialize(PortalPages(context.Role)),
                "get_resource_types" => Serialize(ResourceTypes()),
                "get_registration_rules" => Serialize(RegistrationRules(context.Role)),
                "get_my_resources" => await MyResourcesAsync(context, cancellationToken),
                "find_needs_i_can_help_with" => await NeedsICanHelpWithAsync(call.Arguments, context),
                "get_open_needs" => await OpenNeedsAsync(call.Arguments, cancellationToken),
                "get_need_details" => await NeedDetailsAsync(call.Arguments, cancellationToken),
                "geocode_place" => await GeocodeAsync(call.Arguments, cancellationToken),
                "find_nearby_resources" => await NearbyResourcesAsync(call.Arguments, cancellationToken),
                "suggest_match" => await SuggestMatchAsync(call.Arguments, output.Suggestions, cancellationToken),
                "get_statistics" => await StatisticsAsync(cancellationToken),
                _ => Serialize(new { error = "Ukjent verktøy." })
            };
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            /*
                Pakker feilen inn med verktøynavnet. SamiAssistantService logger den, og modellen
                får bare en kort feilmelding.
            */
            throw new SamiToolException(call.Name, exception);
        }
    }

    #endregion

    #region Verktøy: hjelp og portal

    private static object PortalPages(SamiRole role)
    {
        /*
            Sidene Sami kan lenke til. Sami får bare stier herfra, så den aldri finner på en side
            som ikke finnes.
        */
        List<object> pages = new List<object>
        {
            new { title = "Oversikt", url = "/Home/Dashboard", description = "Startsiden etter innlogging." }
        };

        /*
            Frivillige får bare sine egne sider. Begrep: new { title = ..., url = ... } er en anonym
            type, et lite objekt uten eget klassenavn.
        */
        if (role == SamiRole.Volunteer)
        {
            pages.Add(new { title = "Mine ressurser", url = "/Resource/ResourceOverview", description = "Ressursene du har registrert." });
            pages.Add(new { title = "Registrer ressurs", url = "/Resource/RegisterResource", description = "Skjema for å registrere en ny ressurs du kan tilby." });
            pages.Add(new { title = "Forespørsler", url = "/Request", description = "Forespørsler om dine ressurser. Her bekrefter eller avslår du." });
            pages.Add(new { title = "Behov jeg kan hjelpe med", url = "/Request/MatchingNeeds", description = "Åpne behov som passer ressursene dine." });
        }
        else
        {
            pages.Add(new { title = "Behov", url = "/Need/NeedOverview", description = "Alle registrerte behov. Trykk «Finn ressurser» på et behov for å matche." });
            pages.Add(new { title = "Registrer behov", url = "/Need/RegisterNeed", description = "Skjema for å registrere ett eller flere behov." });
            pages.Add(new { title = "Ressurser", url = "/Resource/ResourceOverview", description = "Alle registrerte ressurser med kontaktinformasjon." });
            pages.Add(new { title = "Koordinering", url = "/Match", description = "Oversikt over uløste behov, sendte forespørsler og historikk." });
            pages.Add(new { title = "Rapporter", url = "/Report", description = "Situasjonsrapport med nøkkeltall og mangler, og vurdering fra Sami." });
            pages.Add(new { title = "Ressursliste per kommune", url = "/Report/Resources", description = "Utskriftsvennlig ressursliste, og eksport som CSV (Excel) eller JSON." });
        }

        // Admin får i tillegg admin-sidene.
        if (role == SamiRole.Admin)
        {
            pages.Add(new { title = "Brukere", url = "/Admin/Users", description = "Administrer brukere: roller, deaktivering og opplåsing." });
            pages.Add(new { title = "Opprett offentlig aktør", url = "/Admin/CreatePublicActor", description = "Lag konto for en kommune, etat eller annen offentlig aktør." });
            pages.Add(new { title = "Aktivitetslogg", url = "/Admin/AuditLog", description = "Hvem gjorde hva og når: innlogginger, endringer, forespørsler og eksport." });
        }

        pages.Add(new { title = "Varsler", url = "/Notification", description = "Varsler om forespørsler og svar (klokken øverst)." });
        pages.Add(new { title = "Profil", url = "/Account/Profile", description = "Endre navn, e-post og telefonnummer, og se status for tofaktor." });

        return new { pages };
    }

    private static object ResourceTypes()
    {
        return new
        {
            /*
                Alle verdiene i ResourceType-enumen, med norsk navn. Modellen bruker value når den
                søker.
            */
            resource_types = Enum.GetValues<ResourceType>()
                .Select(type => new { value = type.ToString(), name = EnumDisplay.Name(type) })
        };
    }

    private static object RegistrationRules(SamiRole role)
    {
        if (role == SamiRole.Volunteer)
        {
            return new
            {
                // Reglene i skjemaet, så Sami kan forklare dem riktig.
                form = "Registrer ressurs",
                url = "/Resource/RegisterResource",
                fields = new object[]
                {
                    new { field = "Ressurstype", required = true, rule = "Velg fra listen (se get_resource_types)." },
                    new { field = "Navn på ressurs", required = true, rule = "Maks 100 tegn, f.eks. «Traktor med henger»." },
                    new { field = "Beskrivelse", required = true, rule = "Maks 500 tegn. Beskriv hva ressursen kan brukes til." },
                    new { field = "Antall", required = true, rule = "Minst 1." },
                    new { field = "Kapasitet", required = false, rule = "Maks 200 tegn, f.eks. «8 personer» eller «20 tonn»." },
                    new { field = "Hvor lenge skal ressursen være tilgjengelig?", required = true, rule = "1, 3 eller 6 måneder, eller 1, 2 eller 3 år." },
                    new { field = "Adresse", required = false, rule = "Skriv adressen og velg et forslag fra Kartverket. Da fylles postnummer, kommune og kartet ut automatisk." },
                    new { field = "Plassering i kartet", required = true, rule = "Settes av adressen, eller ved å klikke i kartet. Uten plassering kan skjemaet ikke sendes." },
                    new { field = "Kontakt-e-post", required = false, rule = "Gyldig e-post. Står den tom, brukes e-posten på kontoen." },
                    new { field = "Landkode og telefonnummer", required = false, rule = "Landkode +47, +45 eller +46. Norske og danske nummer har 8 sifre, svenske 7–10." }
                }
            };
        }

        return new
        {
            form = "Registrer behov",
            url = "/Need/RegisterNeed",
            note = "Flere behov kan registreres i samme skjema.",
            fields = new object[]
            {
                new { field = "Type behov", required = true, rule = "Velg ressurstype fra listen." },
                new { field = "Prioritet", required = true, rule = "Akutt eller Planlagt." },
                new { field = "Antall", required = true, rule = "Mellom 1 og 9999." },
                new { field = "Beskrivelse", required = true, rule = "Maks 500 tegn." },
                new { field = "Plassering i kartet", required = true, rule = "Klikk i kartet der behovet er." }
            }
        };
    }

    private static object Help(JsonElement arguments, SamiRole role)
    {
        string? query = GetString(arguments, "query");

        // Søker i hjelpeartiklene (SamiHelpGuide.cs) etter spørsmålet.
        List<SamiHelpArticle> articles = SamiHelpGuide.Search(query, role);

        // Ingen treff: Sami får beskjed om å si ærlig at den ikke vet, og listen over emner.
        if (articles.Count == 0)
        {
            return new
            {
                found = false,
                note = "Fant ingen artikkel som passer. Svar at du ikke vet sikkert, og nevn emnene under som brukeren kan spørre om.",
                topics = SamiHelpGuide.TopicsFor(role)
            };
        }

        return new
        {
            found = true,
            note = "Svar bare ut fra disse artiklene. Står ikke svaret her, si det ærlig.",
            articles = articles.Select(article => new
            {
                title = article.Title,
                text = article.Text
            })
        };
    }

    private async Task<string> MyLevelAsync(
        SamiContext context,
        CancellationToken cancellationToken)
    {
        // Henter e-posten til brukeren, for å finne gamle ressurser som bare er koblet via e-post.
        string? email =
            await _context.Users
                .Where(user => user.Id == context.UserId)
                .Select(user => user.Email)
                .FirstOrDefaultAsync(cancellationToken);

        /*
            Samme utvalg som dashboardet: egne ressurser, også eldre
            ressurser som bare er koblet via e-post.
        */
        List<Resource> resources =
            await _context.Resources
                .AsNoTracking()
                .Where(resource =>
                    resource.OwnerUserId == context.UserId
                    || (resource.OwnerUserId == null && resource.OwnerEmail == email))
                .ToListAsync(cancellationToken);

        /*
            Poeng og nivå regnes ut i DashboardViewModel. Ved å gjenbruke den sier Sami det samme
            som dashbordet viser.
        */
        DashboardViewModel progress = new DashboardViewModel { Resources = resources };

        return Serialize(new
        {
            resources_registered = progress.ResourceCount,
            points = progress.RankPoints,
            level = progress.RankName,
            is_top_level = progress.IsTopRank,
            next = progress.NextRankTitle,
            hint = progress.NextRankHint,
            levels = progress.RankLevels.Select(level => new
            {
                name = level.Name,
                title = level.Title,
                requirement = level.Description,
                current = level.IsCurrent
            }),
            page_url = "/Home/Dashboard"
        });
    }

    #endregion

    #region Verktøy: ressurser

    /*
        Registrere ressurs via chatten: Sami slår opp adressen hos Kartverket og sjekker feltene
        med de samme reglene som skjemaet. Resultatet er et utkast. Når brukeren trykker
        «Registrer ressursen», sendes det til den vanlige RegisterResource-metoden.
    */
    private async Task<string> PrepareResourceAsync(
        JsonElement arguments,
        SamiTurnOutput output,
        CancellationToken cancellationToken)
    {
        // Samler opp hva som mangler, så Sami kan spørre om alt i én melding.
        List<string> missing = new List<string>();

        // Leser argumentene modellen sendte. Hjelpemetodene nederst gir null hvis et felt mangler.
        ResourceType? type = ParseResourceType(GetString(arguments, "resource_type"));
        string name = GetString(arguments, "resource_name")?.Trim() ?? string.Empty;
        string description = GetString(arguments, "description")?.Trim() ?? string.Empty;
        int? quantity = GetInt(arguments, "quantity");
        string? capacity = NullIfEmpty(GetString(arguments, "capacity"));
        int? months = GetInt(arguments, "availability_months");
        string? location = NullIfEmpty(GetString(arguments, "location"));
        string? phoneNumber = NullIfEmpty(GetString(arguments, "phone_number"));
        string phoneCountryCode = NullIfEmpty(GetString(arguments, "phone_country_code")) ?? "+47";

        // En linje per påkrevd felt.
        if (type is null) missing.Add("ressurstype (gyldig verdi fra get_resource_types)");
        if (name.Length == 0) missing.Add("navn på ressursen");
        if (description.Length == 0) missing.Add("beskrivelse");
        if (quantity is null) missing.Add("antall");
        if (months is null) missing.Add("hvor lenge ressursen skal være tilgjengelig (1, 3, 6, 12, 24 eller 36 måneder)");
        if (location is null) missing.Add("adresse eller sted");

        // Mangler noe, svarer vi modellen med hva som mangler. Ingen utkast lages.
        if (missing.Count > 0)
        {
            return Serialize(new
            {
                ok = false,
                missing,
                note = "Spør brukeren om det som mangler. Ikke finn på opplysninger."
            });
        }

        // Slår opp adressen hos Kartverket for å få koordinater, postnummer og kommune.
        AddressResult? address = await _addressLookup.LookupAsync(location!, cancellationToken);

        if (address is null)
        {
            return Serialize(new
            {
                ok = false,
                error = $"Fant ikke stedet «{location}». Be brukeren om en mer presis adresse, f.eks. gate, husnummer og sted."
            });
        }

        // Samme ViewModel som skjemaet bruker, så de samme reglene gjelder.
        RegisterResourceViewModel model = new RegisterResourceViewModel
        {
            ResourceType = type,
            ResourceName = name,
            Description = description,
            Quantity = quantity!.Value,
            Capacity = capacity,
            AvailabilityMonths = months,
            StreetAddress = address.StreetAddress,
            PostalLocation = address.PostalLocation,
            Municipality = address.Municipality,
            Latitude = address.Latitude,
            Longitude = address.Longitude,
            ContactPhoneCountryCode = phoneCountryCode,
            ContactPhoneNumber = phoneNumber
        };

        List<ValidationResult> errors = new List<ValidationResult>();

        /*
            Begrep: Validator kjører valideringsreglene ([Required], [StringLength] osv.) uten at
            det er et skjema. Feilene havner i listen errors.
        */
        bool valid = Validator.TryValidateObject(
            model,
            new ValidationContext(model),
            errors,
            validateAllProperties: true);

        if (!valid)
        {
            return Serialize(new
            {
                ok = false,
                errors = errors
                    .Select(error => error.ErrorMessage)
                    .Where(message => !string.IsNullOrWhiteSpace(message))
                    .Distinct()
                    .ToList(),
                note = "Forklar feilene for brukeren og spør om riktige opplysninger."
            });
        }

        // Teksten for perioden, for eksempel «6 måneder».
        string availabilityName = ResourceAvailability.Periods[months!.Value];

        // Utkastet som sendes til chatten. Koordinatene rundes til 6 desimaler (omtrent 10 cm).
        SamiResourceDraft draft = new SamiResourceDraft
        {
            ResourceType = type!.Value.ToString(),
            ResourceTypeName = EnumDisplay.Name(type.Value),
            ResourceName = name,
            Description = description,
            Quantity = quantity.Value,
            Capacity = capacity,
            AvailabilityMonths = months.Value,
            AvailabilityName = availabilityName,
            StreetAddress = address.StreetAddress,
            PostalLocation = address.PostalLocation,
            Municipality = address.Municipality,
            Latitude = Math.Round(address.Latitude, 6),
            Longitude = Math.Round(address.Longitude, 6),
            ContactPhoneCountryCode = phoneNumber is null ? null : phoneCountryCode,
            ContactPhoneNumber = phoneNumber
        };

        // Bare det nyeste utkastet vises, så brukeren ikke trykker på et gammelt.
        output.ResourceDrafts.Clear();
        output.ResourceDrafts.Add(draft);

        string place =
            string.Join(", ", new[] { address.StreetAddress, address.PostalLocation, address.Municipality }
                .Where(part => !string.IsNullOrWhiteSpace(part)));

        return Serialize(new
        {
            ok = true,
            found_address = place,
            available_for = availabilityName,
            // note er en beskjed til modellen om hva den skal si til brukeren.
            note = "Utkastet vises som et kort med knappen «Registrer ressursen». Ressursen er IKKE lagret ennå. "
                   + "Be brukeren sjekke adressen og trykke på knappen. Kontakt-e-post blir e-posten på kontoen."
        });
    }

    private async Task<string> MyResourcesAsync(
        SamiContext context,
        CancellationToken cancellationToken)
    {
        // Bare brukerens egne ressurser.
        List<Resource> resources =
            await _context.Resources
                .AsNoTracking()
                .Where(resource => resource.OwnerUserId == context.UserId)
                .OrderBy(resource => resource.ResourceName)
                .ToListAsync(cancellationToken);

        return Serialize(new
        {
            count = resources.Count,
            resources = resources.Select(resource => new
            {
                id = resource.Id,
                name = resource.ResourceName,
                type = EnumDisplay.Name(resource.ResourceType),
                quantity = resource.Quantity,
                status = EnumDisplay.Name(resource.Status)
            })
        });
    }

    #endregion

    #region Verktøy: behov og matching

    private async Task<string> NeedsICanHelpWithAsync(JsonElement arguments, SamiContext context)
    {
        // Radius fra modellen, eller 50 km hvis den ikke sendte noen.
        double radiusKm = GetDouble(arguments, "radius_km") ?? ResourceMatchingService.DefaultRadiusKm;

        List<NeedCandidate> needs =
            // Samme søk som siden «Behov jeg kan hjelpe med».
            await _matching.FindNeedsForProviderAsync(context.UserId, radiusKm);

        return Serialize(new
        {
            radius_km = radiusKm,
            count = needs.Count,
            page_url = "/Request/MatchingNeeds",
            needs = needs.Select(need => new
            {
                type = EnumDisplay.Name(need.ResourceType),
                priority = EnumDisplay.Name(need.Priority),
                quantity = need.Quantity,
                description = need.Description,
                // Bare omtrentlig avstand, ingen koordinater eller kontaktinfo.
                approx_distance_km = need.DistanceKm,
                matches_your_resource = need.MatchingResourceName
            })
        });
    }

    private async Task<string> OpenNeedsAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        // Alle behov som ikke er løst.
        IQueryable<Need> query =
            _context.Needs
                .AsNoTracking()
                .Where(need => need.Status != NeedStatus.Resolved);

        ResourceType? type = ParseResourceType(GetString(arguments, "resource_type"));

        // Filtrer på type hvis modellen ba om det.
        if (type.HasValue)
        {
            ResourceType filter = type.Value;
            query = query.Where(need => need.ResourceType == filter);
        }

        List<Need> needs =
            await query
                .OrderBy(need => need.Priority)
                .ThenByDescending(need => need.CreatedAt)
                // Maks 30, så svaret til modellen ikke blir for langt.
                .Take(30)
                .ToListAsync(cancellationToken);

        return Serialize(new
        {
            count = needs.Count,
            needs = needs.Select(need => new
            {
                id = need.Id,
                type = need.ResourceType.ToString(),
                type_name = EnumDisplay.Name(need.ResourceType),
                priority = EnumDisplay.Name(need.Priority),
                status = EnumDisplay.Name(need.Status),
                quantity = need.Quantity,
                description = need.Description,
                deadline = need.Deadline?.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture),
                registered = need.CreatedAt.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture),
                match_page_url = $"/Match/Need/{need.Id}"
            })
        });
    }

    private async Task<string> NeedDetailsAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        int? needId = GetInt(arguments, "need_id");

        // Henter behovet modellen spør om. Finnes ikke ID-en, blir need null.
        Need? need =
            needId is null
                ? null
                : await _context.Needs
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == needId.Value, cancellationToken);

        if (need is null)
        {
            return Serialize(new { error = "Fant ikke behovet. Bruk get_open_needs for å se gyldige id-er." });
        }

        // Forespørslene som allerede er sendt for behovet, så Sami ikke foreslår de samme igjen.
        var assignments =
            await _context.NeedAssignments
                .AsNoTracking()
                .Where(a => a.NeedId == need.Id)
                .Select(a => new
                {
                    ResourceId = a.ResourceId,
                    ResourceName = a.Resource!.ResourceName,
                    a.Status
                })
                .ToListAsync(cancellationToken);

        return Serialize(new
        {
            id = need.Id,
            type = need.ResourceType.ToString(),
            type_name = EnumDisplay.Name(need.ResourceType),
            priority = EnumDisplay.Name(need.Priority),
            status = EnumDisplay.Name(need.Status),
            quantity = need.Quantity,
            description = need.Description,
            latitude = need.Latitude,
            longitude = need.Longitude,
            match_page_url = $"/Match/Need/{need.Id}",
            requests_sent = assignments.Select(a => new
            {
                resource_id = a.ResourceId,
                resource_name = a.ResourceName,
                status = EnumDisplay.Name(a.Status)
            })
        });
    }

    private async Task<string> GeocodeAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        string? place = GetString(arguments, "place");

        if (string.IsNullOrWhiteSpace(place))
        {
            return Serialize(new { found = false, error = "Mangler stedsnavn." });
        }

        // Slår opp stedet hos Nominatim (OpenStreetMap).
        GeocodeResult? result = await _geocoder.GeocodeAsync(place, cancellationToken);

        if (result is null)
        {
            return Serialize(new
            {
                found = false,
                error = "Fant ikke stedet. Be brukeren om et mer presist sted, eller bruk et registrert behov."
            });
        }

        return Serialize(new
        {
            found = true,
            place = result.DisplayName,
            // Koordinatene modellen bruker i neste steg, find_nearby_resources.
            latitude = Math.Round(result.Latitude, 5),
            longitude = Math.Round(result.Longitude, 5)
        });
    }

    private async Task<string> NearbyResourcesAsync(
        JsonElement arguments,
        CancellationToken cancellationToken)
    {
        int? needId = GetInt(arguments, "need_id");
        double? latitude = GetDouble(arguments, "latitude");
        double? longitude = GetDouble(arguments, "longitude");
        double radiusKm = GetDouble(arguments, "radius_km") ?? ResourceMatchingService.DefaultRadiusKm;
        int maxResults = GetInt(arguments, "max_results") ?? 8;

        // Gjør typene modellen sendte om til ResourceType. Ugyldige typer hoppes over.
        List<ResourceType> types =
            GetStringArray(arguments, "resource_types")
                .Select(ParseResourceType)
                .Where(type => type.HasValue)
                .Select(type => type!.Value)
                .Distinct()
                .ToList();

        // Søk rundt et behov: bruk behovets plassering, og behovets type hvis ingen typer er valgt.
        if (needId.HasValue)
        {
            Need? need =
                await _context.Needs
                    .AsNoTracking()
                    .FirstOrDefaultAsync(n => n.Id == needId.Value, cancellationToken);

            if (need is null)
            {
                return Serialize(new { error = "Fant ikke behovet." });
            }

            latitude = need.Latitude;
            longitude = need.Longitude;

            if (types.Count == 0)
            {
                types.Add(need.ResourceType);
            }
        }

        // Uten behov eller koordinater vet vi ikke hvor vi skal søke.
        if (latitude is null || longitude is null)
        {
            return Serialize(new
            {
                error = "Oppgi need_id, eller latitude og longitude (bruk geocode_place for et stedsnavn)."
            });
        }

        List<ResourceCandidate> candidates =
            // Samme søk som siden «Finn ressurser». Derfor gir Sami og nettsiden samme svar.
            await _matching.FindNearbyResourcesAsync(
                latitude.Value,
                longitude.Value,
                radiusKm,
                types,
                maxResults,
                excludeRequestedForNeedId: needId);

        return Serialize(new
        {
            searched_types = types.Count == 0
                ? new List<string> { "alle typer" }
                : types.Select(type => EnumDisplay.Name(type)).ToList(),
            radius_km = radiusKm,
            count = candidates.Count,
            note = candidates.Count == 0
                ? "Ingen tilgjengelige ressurser funnet. Foreslå større radius eller andre ressurstyper."
                : "Avstand er luftlinje beregnet av systemet. Bruk disse tallene, ikke egne anslag.",
            resources = candidates.Select(candidate => new
            {
                id = candidate.ResourceId,
                name = candidate.ResourceName,
                type = EnumDisplay.Name(candidate.ResourceType),
                description = candidate.Description,
                quantity = candidate.Quantity,
                capacity = candidate.Capacity,
                availability = candidate.Availability,
                // Adresse, men aldri kontaktinfo til eieren.
                area = candidate.Address,
                distance_km = candidate.DistanceKm
            })
        });
    }

    /*
        Sami foreslår en match. Vi sjekker selv at behovet og ressursen finnes, er åpne og
        ledige, og ikke er spurt fra før. Vi stoler ikke blindt på ID-ene modellen sender.
    */
    private async Task<string> SuggestMatchAsync(
        JsonElement arguments,
        List<SamiSuggestion> suggestions,
        CancellationToken cancellationToken)
    {
        int? needId = GetInt(arguments, "need_id");
        int? resourceId = GetInt(arguments, "resource_id");
        string reason = GetString(arguments, "reason") ?? string.Empty;

        // Begge ID-ene må være med.
        if (needId is null || resourceId is null)
        {
            return Serialize(new { ok = false, error = "need_id og resource_id må oppgis." });
        }

        Need? need =
            await _context.Needs
                .AsNoTracking()
                .FirstOrDefaultAsync(n => n.Id == needId.Value, cancellationToken);

        Resource? resource =
            await _context.Resources
                .AsNoTracking()
                .FirstOrDefaultAsync(r => r.Id == resourceId.Value, cancellationToken);

        if (need is null || resource is null)
        {
            return Serialize(new { ok = false, error = "Behovet eller ressursen finnes ikke. Bruk bare id-er fra verktøyene." });
        }

        if (need.Status == NeedStatus.Resolved)
        {
            return Serialize(new { ok = false, error = "Behovet er allerede løst." });
        }

        if (resource.Status != ResourceStatus.Available)
        {
            return Serialize(new { ok = false, error = "Ressursen er ikke tilgjengelig." });
        }

        // Er ressursen allerede spurt om dette behovet?
        bool alreadyRequested =
            await _context.NeedAssignments.AnyAsync(a =>
                a.NeedId == need.Id
                && a.ResourceId == resource.Id
                && (a.Status == AssignmentStatus.Requested || a.Status == AssignmentStatus.Confirmed),
                cancellationToken);

        if (alreadyRequested)
        {
            return Serialize(new { ok = false, error = "Denne ressursen er allerede spurt om behovet." });
        }

        /*
            Legger til forslaget hvis det ikke er foreslått før i samme svar. På nettsiden: et kort
            med «Send forespørsel» i chatten.
        */
        if (suggestions.All(s => !(s.NeedId == need.Id && s.ResourceId == resource.Id)))
        {
            suggestions.Add(new SamiSuggestion
            {
                NeedId = need.Id,
                ResourceId = resource.Id,
                ResourceName = resource.ResourceName,
                ResourceTypeName = EnumDisplay.Name(resource.ResourceType),
                NeedDescription = need.Description,
                DistanceKm = Math.Round(
                    GeoDistance.HaversineKm(need.Latitude, need.Longitude, resource.Latitude, resource.Longitude),
                    1),
                // Begrunnelsen fra modellen klippes til 300 tegn.
                Reason = reason.Length > 300 ? reason[..300] : reason
            });
        }

        return Serialize(new
        {
            ok = true,
            note = "Forslaget vises som et kort med knappen «Send forespørsel». Ikke si at forespørselen er sendt."
        });
    }

    #endregion

    #region Verktøy: statistikk

    private async Task<string> StatisticsAsync(CancellationToken cancellationToken)
    {
        // Teller ressurser per type og status i databasen (GROUP BY).
        var resourcesByType =
            await _context.Resources
                .AsNoTracking()
                .GroupBy(resource => new { resource.ResourceType, resource.Status })
                .Select(group => new { group.Key.ResourceType, group.Key.Status, Count = group.Count() })
                .ToListAsync(cancellationToken);

        var needsByStatus =
            await _context.Needs
                .AsNoTracking()
                .GroupBy(need => need.Status)
                .Select(group => new { Status = group.Key, Count = group.Count() })
                .ToListAsync(cancellationToken);

        // Antall brukere totalt. Ingen navn eller e-poster sendes.
        int userCount = await _context.Users.CountAsync(cancellationToken);

        return Serialize(new
        {
            users = userCount,
            resources = resourcesByType.Select(row => new
            {
                type = EnumDisplay.Name(row.ResourceType),
                status = EnumDisplay.Name(row.Status),
                count = row.Count
            }),
            needs = needsByStatus.Select(row => new
            {
                status = EnumDisplay.Name(row.Status),
                count = row.Count
            })
        });
    }

    #endregion

    #region Hjelpemetoder

    private static string? NullIfEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static ChatToolDefinition Define(string name, string description, string schemaJson)
    {
        return new ChatToolDefinition
        {
            Name = name,
            Description = description,
            // Leser JSON-skjemaet fra teksten, så det kan sendes til modellen.
            Parameters = JsonNode.Parse(schemaJson)!.AsObject()
        };
    }

    private static string Serialize(object value)
    {
        // Gjør et C#-objekt om til JSON-tekst som modellen kan lese.
        return JsonSerializer.Serialize(value, JsonOptions);
    }

    /*
        Godtar både "Boat", "boat" og "Båt", fordi AI-modeller ikke alltid skriver likt.
    */
    private static ResourceType? ParseResourceType(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        // Prøver først det engelske navnet (Boat). IsDefined sjekker at verdien faktisk finnes.
        if (Enum.TryParse(value.Trim(), ignoreCase: true, out ResourceType parsed)
            && Enum.IsDefined(parsed))
        {
            return parsed;
        }

        // Så det norske navnet (Båt).
        foreach (ResourceType type in Enum.GetValues<ResourceType>())
        {
            if (string.Equals(EnumDisplay.Name(type), value.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return type;
            }
        }

        return null;
    }

    private static string? GetString(JsonElement arguments, string name)
    {
        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        // Tekst gis tilbake som den er. Et tall gjøres om til tekst.
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.Number => value.GetRawText(),
            _ => null
        };
    }

    // Leser et tall, også når modellen sender det som tekst ("12").
    private static double? GetDouble(JsonElement arguments, string name)
    {
        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty(name, out JsonElement value))
        {
            return null;
        }

        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number))
        {
            return double.IsFinite(number) ? number : null;
        }

        if (value.ValueKind == JsonValueKind.String
            && double.TryParse(
                value.GetString()?.Replace(',', '.'),
                NumberStyles.Float,
                CultureInfo.InvariantCulture,
                out double parsed)
            && double.IsFinite(parsed))
        {
            return parsed;
        }

        return null;
    }

    private static int? GetInt(JsonElement arguments, string name)
    {
        double? value = GetDouble(arguments, name);

        // Runder av til nærmeste hele tall. (int) gjør desimaltallet om til et heltall.
        return value is null ? null : (int)Math.Round(value.Value);
    }

    private static List<string> GetStringArray(JsonElement arguments, string name)
    {
        List<string> result = new List<string>();

        if (arguments.ValueKind != JsonValueKind.Object
            || !arguments.TryGetProperty(name, out JsonElement value))
        {
            return result;
        }

        // Vanlig tilfelle: en liste med tekster.
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.String && item.GetString() is string text)
                {
                    result.Add(text);
                }
            }
        }
        else if (value.ValueKind == JsonValueKind.String && value.GetString() is string single)
        {
            // Noen modeller sender "Boat, Generator" i stedet for en liste.
            result.AddRange(single.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        }

        return result;
    }

    #endregion
}

/*
    Et verktøy feilet (f.eks. databasefeil). Fanges i SamiAssistantService,
    som logger detaljene og gir modellen en kort feilmelding.
*/
public class SamiToolException : Exception
{
    public SamiToolException(string toolName, Exception inner)
        : base($"Verktøyet {toolName} feilet.", inner)
    {
        ToolName = toolName;
    }

    public string ToolName { get; }
}
