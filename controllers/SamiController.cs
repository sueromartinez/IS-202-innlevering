/*
    SamiController.cs – adressen chatten til Sami snakker med

    Hva filen gjør: Chatvinduet (wwwroot/js/sami.js) sender samtalen hit som JSON. Controlleren
    rydder i det som kom inn, finner ut hvem brukeren er, og sender alt videre til
    SamiAssistantService. Svaret går tilbake som JSON: tekst, eventuelle forslag til match og
    utkast til ressurs.

    På nettsiden: Chatboblen nede i hjørnet. Svarene kommer uten at siden lastes på nytt.

    Oppgavekrav: 10, 14, 19, 20
*/

using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using FirstWebAppInDocker.Services.Ai;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;

namespace FirstWebAppInDocker.Controllers;

/*
    Begrep: DTO betyr Data Transfer Object, en klasse som bare beskriver hvordan data ser ut når de
    sendes mellom nettleseren og serveren. Én melding i chatten.
*/
public class SamiChatMessageDto
{
    // Hvem som skrev meldingen: "user" (brukeren) eller "assistant" (Sami).
    public string Role { get; set; } = "user";

    // Selve teksten. string.Empty betyr tom tekst som standard, aldri null.
    public string Text { get; set; } = string.Empty;
}

// Hele forespørselen fra sami.js: listen med meldinger i samtalen så langt.
public class SamiChatRequestDto
{
    public List<SamiChatMessageDto> Messages { get; set; } = new();
}

/*
    Bare innloggede brukere kan bruke Sami, både fordi hvert kall koster penger og fordi Sami
    har tilgang til data.

    Endepunktet chat-widgeten snakker med: POST /Sami/Chat.

    - Krever innlogging og antiforgery-token (sendes i headeren
      RequestVerificationToken fra widgeten).
    - Rollen hentes fra Identity, aldri fra nettleseren.
    - API-nøkkel og modell finnes bare på serveren.
*/
[Authorize]
public class SamiController : Controller
{
    #region Felt og konstruktør

    /*
        Grenser: maks 20 meldinger og 2000 tegn per melding. Holder kostnadene nede og hindrer
        misbruk.
    */
    private const int MaxMessages = 20;

    private const int MaxMessageLength = 2000;

    /*
        Tjenesten som snakker med AI-modellen og kjører verktøyene
        (Services/Ai/SamiAssistantService.cs).
    */
    private readonly SamiAssistantService _sami;

    private readonly UserManager<ApplicationUser> _userManager;

    private readonly ILogger<SamiController> _logger;

    public SamiController(
        SamiAssistantService sami,
        UserManager<ApplicationUser> userManager,
        ILogger<SamiController> logger)
    {
        _sami = sami;
        _userManager = userManager;
        _logger = logger;
    }

    #endregion

    #region Chat

    /*
        POST /Sami/Chat
        Også chatten sender med sikkerhetskoden mot CSRF (i en header fra sami.js).
    */
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Chat(
        /*
            [FromBody] ber ASP.NET lese JSON-en i forespørselen og gjøre den om til et
            SamiChatRequestDto-objekt.
        */
        [FromBody] SamiChatRequestDto request,
        /*
            Begrep: et CancellationToken sier fra hvis brukeren lukker siden. Da kan vi stoppe
            AI-kallet i stedet for å vente på et svar ingen skal lese.
        */
        CancellationToken cancellationToken)
    {
        /*
            Bare de siste meldingene sendes til modellen,
            slik at lange samtaler ikke blir trege eller dyre.
        */
        List<SamiChatMessageDto> recent =
            // Mangler listen helt, bruker vi en tom liste i stedet.
            (request.Messages ?? new List<SamiChatMessageDto>())
                // Fjerner tomme meldinger.
                .Where(message => !string.IsNullOrWhiteSpace(message.Text))
                // Beholder bare de 20 siste.
                .TakeLast(MaxMessages)
                .ToList();

        // Samtalen må starte med brukeren.
        while (recent.Count > 0 && recent[0].Role != "user")
        {
            // Fjerner den første meldingen til samtalen starter med en melding fra brukeren.
            recent.RemoveAt(0);
        }

        /*
            recent[^1] betyr siste element i listen. Siste melding må være fra brukeren, ellers er
            det ingenting å svare på.
        */
        if (recent.Count == 0 || recent[^1].Role != "user")
        {
            // 400 med feilmelding som JSON. Chatten viser den i en boble.
            return BadRequest(new { error = "Skriv en melding til Sami." });
        }

        // Gjør meldingene fra nettleseren om til typen Sami-tjenesten bruker.
        List<ChatMessage> history =
            recent
                .Select(message => new ChatMessage
                {
                    /*
                        Alt som ikke er "user", regnes som Sami. Nettleseren kan altså ikke sende
                        inn andre roller.
                    */
                    Role = message.Role == "user" ? ChatRole.User : ChatRole.Assistant,
                    // Lange meldinger klippes til 2000 tegn. [..n] betyr de første n tegnene.
                    Text = message.Text.Length > MaxMessageLength
                        ? message.Text[..MaxMessageLength]
                        : message.Text
                })
                .ToList();

        // Den innloggede brukeren, slått opp fra innloggingscookien.
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        if (user is null)
        {
            // 401: ikke innlogget (lenger).
            return Unauthorized();
        }

        /*
            Forteller Sami hvem som spør og hvilken rolle hen har. Rollen bestemmer hvilke
            verktøy Sami får bruke. Rollen kommer fra serveren, aldri fra det brukeren skriver,
            så man kan ikke lure Sami til å tro at man er admin.
        */
        SamiContext context = new SamiContext
        {
            UserId = user.Id,
            // Navnet Sami bruker når den svarer, for eksempel «Hei, Anne».
            UserName = string.IsNullOrWhiteSpace(user.Name) ? "bruker" : user.Name,
            /*
                Begrep: switch velger en verdi ut fra hva rollen er. Admin blir SamiRole.Admin,
                offentlig aktør blir PublicActor, alle andre blir Volunteer.
            */
            Role = User.GetPrimaryRole() switch
            {
                IdentitySeeder.AdminRole => SamiRole.Admin,
                IdentitySeeder.PublicActorRole => SamiRole.PublicActor,
                _ => SamiRole.Volunteer
            }
        };

        try
        {
            /*
                Selve AI-kallet. Sami kan bruke verktøy flere ganger før den svarer (se
                Services/Ai/SamiAssistantService.cs).
            */
            SamiReply reply = await _sami.RunAsync(context, history, cancellationToken);

            /*
                Sender svaret som JSON til sami.js. Svaret har tre deler: teksten, forslag til match
                og utkast til ressurs.
            */
            return Json(new
            {
                // Teksten som vises i chatboblen.
                reply = reply.Text,
                // Forslag til match. sami.js viser dem som kort med knappen «Send forespørsel».
                suggestions = reply.Suggestions.Select(suggestion => new
                {
                    needId = suggestion.NeedId,
                    resourceId = suggestion.ResourceId,
                    resourceName = suggestion.ResourceName,
                    resourceType = suggestion.ResourceTypeName,
                    needDescription = suggestion.NeedDescription,
                    distanceKm = suggestion.DistanceKm,
                    reason = suggestion.Reason
                }),
                /*
                    Utkast til ressurs. Feltnavnene er de samme som i registreringsskjemaet,
                    så widgeten kan sende dem rett til /Resource/RegisterResource.
                */
                resourceDrafts = reply.ResourceDrafts.Select(draft => new
                {
                    fields = new Dictionary<string, string?>
                    {
                        ["ResourceType"] = draft.ResourceType,
                        ["ResourceName"] = draft.ResourceName,
                        ["Description"] = draft.Description,
                        /*
                            Tall gjøres om til tekst med punktum som desimaltegn (InvariantCulture),
                            slik skjemaet forventer.
                        */
                        ["Quantity"] = draft.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["Capacity"] = draft.Capacity,
                        ["AvailabilityMonths"] = draft.AvailabilityMonths.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["StreetAddress"] = draft.StreetAddress,
                        ["PostalLocation"] = draft.PostalLocation,
                        ["Municipality"] = draft.Municipality,
                        ["Latitude"] = draft.Latitude.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["Longitude"] = draft.Longitude.ToString(System.Globalization.CultureInfo.InvariantCulture),
                        ["ContactPhoneCountryCode"] = draft.ContactPhoneCountryCode,
                        ["ContactPhoneNumber"] = draft.ContactPhoneNumber
                    },
                    // Kortversjonen som vises i chatten før brukeren trykker «Registrer ressursen».
                    summary = new
                    {
                        typeName = draft.ResourceTypeName,
                        name = draft.ResourceName,
                        description = draft.Description,
                        quantity = draft.Quantity,
                        capacity = draft.Capacity,
                        availability = draft.AvailabilityName,
                        // Setter sammen adressedelene med komma, og hopper over de som er tomme.
                        address = string.Join(", ", new[] { draft.StreetAddress, draft.PostalLocation, draft.Municipality }
                            .Where(part => !string.IsNullOrWhiteSpace(part))),
                        phone = draft.ContactPhoneNumber is null
                            ? null
                            : draft.ContactPhoneCountryCode + " " + draft.ContactPhoneNumber
                    }
                })
            });
        }
        /*
            Er AI-tjenesten nede, får brukeren en vennlig melding. Resten av portalen virker som
            vanlig.
        */
        catch (ChatModelUnavailableException exception)
        {
            // Skriver advarselen i loggen, så vi kan se det i docker compose logs.
            _logger.LogWarning(exception, "Sami er ikke tilgjengelig");

            // 503 betyr «tjenesten er ikke tilgjengelig». Chatten viser meldingen til brukeren.
            return StatusCode(503, new
            {
                error = "Sami er ikke tilgjengelig akkurat nå. Du kan fortsatt bruke portalen som vanlig, "
                        + "f.eks. «Finn ressurser» på et behov."
            });
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Brukeren lukket siden mens Sami tenkte.
            return new EmptyResult();
        }
        catch (Exception exception)
        {
            /*
                Uventet feil (f.eks. et svar fra modellen vi ikke forstod).
                Svarer med JSON, slik at widgeten kan vise en forståelig melding.

                Den tekniske feilen havner bare i loggen. Brukeren får en vennlig melding.
            */
            _logger.LogError(exception, "Uventet feil i Sami");

            return StatusCode(500, new
            {
                error = "Noe gikk galt hos Sami. Prøv igjen, eller still spørsmålet på en annen måte."
            });
        }
    }

    #endregion
}
