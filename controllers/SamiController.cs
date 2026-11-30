// Gir tilgang til klasser i Data-mappen.
// Her brukes blant annet IdentitySeeder for å finne navnene på rollene.
using FirstWebAppInDocker.Data;

// Gir tilgang til modellene i prosjektet.
// Her brukes blant annet ApplicationUser.
using FirstWebAppInDocker.Models;

// Gir tilgang til klassene som håndterer kommunikasjonen med Sami,
// for eksempel SamiAssistantService, ChatMessage og SamiReply.
using FirstWebAppInDocker.Services.Ai;

// Gir tilgang til [Authorize], som brukes til å kreve innlogging.
using Microsoft.AspNetCore.Authorization;

// Gir tilgang til ASP.NET Core Identity.
// Her brukes UserManager for å hente informasjon om den innloggede brukeren.
using Microsoft.AspNetCore.Identity;

// Gir tilgang til MVC-funksjoner som Controller, IActionResult,
// Json, BadRequest og attributter som [HttpPost].
using Microsoft.AspNetCore.Mvc;

// Forteller hvilket navnerom denne filen tilhører.
// Kontrolleren organiseres dermed sammen med prosjektets andre kontrollere.
namespace FirstWebAppInDocker.Controllers;

/// <summary>
/// Beskriver én melding i samtalen som nettleseren sender til serveren.
///
/// DTO står for Data Transfer Object. Klassen brukes til å overføre data
/// mellom chat-widgeten i nettleseren og serveren.
///
/// Den inneholder bare meldingens rolle og tekst.
/// Eventuelle verktøykall til modellen håndteres på serveren.
/// </summary>
public class SamiChatMessageDto
{
    // Angir hvem meldingen representerer i samtalen.
    // Verdien er som standard "user" dersom ingen annen verdi blir oppgitt.
    public string Role { get; set; } = "user";

    // Inneholder selve meldingsteksten.
    // string.Empty betyr at teksten er en tom streng som standard.
    public string Text { get; set; } = string.Empty;
}

/// <summary>
/// Beskriver hele forespørselen som nettleseren sender til Sami.
///
/// Forespørselen inneholder en liste med meldinger fra samtalen.
/// </summary>
public class SamiChatRequestDto
{
    // Lagrer meldingene som følger med forespørselen.
    // new() oppretter en tom liste som standard.
    public List<SamiChatMessageDto> Messages { get; set; } = new();
}

/// <summary>
/// Kontrolleren mottar forespørsler fra Sami-chatten på nettsiden.
///
/// Chat-metoden tar imot en POST-forespørsel på /Sami/Chat,
/// sender samtalen til SamiAssistantService og returnerer et JSON-svar.
///
/// Brukeren må være innlogget, og forespørselen må ha et gyldig
/// antiforgery-token.
/// </summary>

// Krever at brukeren er autentisert før vedkommende får tilgang
// til handlingene i denne kontrolleren.
[Authorize]

// Definerer SamiController.
// Den arver fra Controller og får dermed tilgang til MVC-hjelpemetoder
// som Json(), BadRequest(), Unauthorized() og StatusCode().
public class SamiController : Controller
{
    // Maksimalt antall meldinger fra samtalen som sendes videre til Sami.
    // const betyr at verdien er fast og ikke kan endres mens programmet kjører.
    private const int MaxMessages = 20;

    // Maksimal lengde på hver melding som sendes videre til Sami.
    // Lengden måles i tegn slik C#-strengens Length teller dem.
    private const int MaxMessageLength = 2000;

    // Referanse til tjenesten som håndterer samtalen med Sami.
    // readonly betyr at feltet settes i konstruktøren.
    private readonly SamiAssistantService _sami;

    // Brukes til å hente den innloggede ApplicationUser fra Identity.
    private readonly UserManager<ApplicationUser> _userManager;

    // Brukes til å registrere advarsler og feil på serveren.
    // SamiController brukes som kategori i loggene.
    private readonly ILogger<SamiController> _logger;

    // Konstruktøren kjøres når ASP.NET Core oppretter kontrolleren.
    public SamiController(
        // Sami-tjenesten blir sendt inn gjennom dependency injection.
        SamiAssistantService sami,

        // Identity sin UserManager blir også sendt inn.
        UserManager<ApplicationUser> userManager,

        // Loggeren blir sendt inn slik at kontrolleren kan logge hendelser.
        ILogger<SamiController> logger
    )
    {
        // Lagrer Sami-tjenesten slik at Chat-metoden kan bruke den senere.
        _sami = sami;

        // Lagrer UserManager slik at den innloggede brukeren kan hentes.
        _userManager = userManager;

        // Lagrer loggeren slik at feil kan registreres.
        _logger = logger;
    }

    // Angir at metoden skal håndtere HTTP POST-forespørsler.
    // Chat-widgeten sender meldinger til dette endepunktet.
    [HttpPost]

    // Krever et gyldig antiforgery-token for forespørselen.
    // Dette bidrar til å beskytte mot CSRF-angrep.
    [ValidateAntiForgeryToken]

    // Definerer Chat-handlingen.
    // async betyr at metoden kan vente på asynkrone operasjoner.
    // Task<IActionResult> betyr at den etter hvert returnerer et HTTP-resultat.
    public async Task<IActionResult> Chat(

        // [FromBody] ber ASP.NET Core lese forespørselens body
        // og forsøke å gjøre JSON-dataene om til et SamiChatRequestDto-objekt.
        [FromBody] SamiChatRequestDto request,

        // Tokenet gjør det mulig å avbryte arbeid dersom forespørselen avbrytes.
        CancellationToken cancellationToken
    )
    {
        // Oppretter en liste som skal inneholde meldingene som skal behandles.
        List<SamiChatMessageDto> recent =

            // Henter Messages fra forespørselen.
            // Hvis Messages er null, brukes en ny, tom liste i stedet.
            (request.Messages ?? new List<SamiChatMessageDto>())

                // Fjerner meldinger med tom tekst eller bare mellomrom.
                .Where(message => !string.IsNullOrWhiteSpace(message.Text))

                // Beholder bare de siste 20 meldingene som har tekst.
                .TakeLast(MaxMessages)

                // Utfører filtreringen og lager en ny liste med resultatet.
                .ToList();

        // Fortsetter så lenge listen har meldinger og den første
        // ikke har nøyaktig rollen "user".
        while (recent.Count > 0 && recent[0].Role != "user")
        {
            // Fjerner første melding.
            // Dette gjentas til samtalen starter med en brukermelding
            // eller listen er tom.
            recent.RemoveAt(0);
        }

        // Kontrollerer om listen er tom,
        // eller om den siste meldingen ikke er fra "user".
        if (recent.Count == 0 || recent[^1].Role != "user")
        {
            // Returnerer HTTP 400 Bad Request med en feilmelding som JSON.
            // Widgeten kan vise denne feilmeldingen til brukeren.
            return BadRequest(new { error = "Skriv en melding til Sami." });
        }

        // Oppretter en ny liste med meldingstypen Sami-tjenesten bruker.
        List<ChatMessage> history =
            recent

                // Gjør hver SamiChatMessageDto om til en ChatMessage.
                .Select(message => new ChatMessage
                {
                    // Hvis rollen er nøyaktig "user", brukes ChatRole.User.
                    // Alle andre rolleverdier blir her behandlet som Assistant.
                    Role = message.Role == "user"
                        ? ChatRole.User
                        : ChatRole.Assistant,

                    // Sjekker om teksten er lengre enn 2000 tegn.
                    Text = message.Text.Length > MaxMessageLength

                        // Hvis ja: behold bare de første 2000 tegnene.
                        ? message.Text[..MaxMessageLength]

                        // Hvis nei: bruk hele teksten.
                        : message.Text
                })

                // Gjør de omformede meldingene om til en liste.
                .ToList();

        // Henter ApplicationUser som tilhører den innloggede identiteten.
        // User er informasjon om den gjeldende brukeren i HTTP-forespørselen.
        // await venter på at den asynkrone operasjonen blir ferdig.
        ApplicationUser? user = await _userManager.GetUserAsync(User);

        // Kontrollerer om Identity faktisk fant en bruker.
        if (user is null)
        {
            // Returnerer et Unauthorized-resultat dersom brukeren ikke finnes.
            return Unauthorized();
        }

        // Oppretter et kontekstobjekt med informasjon Sami-tjenesten trenger
        // om brukeren som har sendt forespørselen.
        var context = new SamiContext
        {
            // Sender brukerens ID videre til Sami-tjenesten.
            UserId = user.Id,

            // Bruker "bruker" dersom navnet er tomt eller mangler.
            // Ellers brukes navnet som er lagret på brukeren.
            UserName = string.IsNullOrWhiteSpace(user.Name)
                ? "bruker"
                : user.Name,

            // Bestemmer hvilken Sami-rolle brukeren skal få.
            // Rollen sjekkes mot den autentiserte brukerens roller,
            // ikke mot en rolle sendt inn av chat-widgeten.
            Role =
                // Hvis brukeren er administrator, velges Admin.
                User.IsInRole(IdentitySeeder.AdminRole)
                    ? SamiRole.Admin

                // Hvis ikke: sjekk om brukeren er offentlig aktør.
                : User.IsInRole(IdentitySeeder.PublicActorRole)
                    ? SamiRole.PublicActor

                // Hvis ingen av rollene over passer, brukes Volunteer.
                : SamiRole.Volunteer
        };

        // Prøver å kjøre Sami-tjenesten.
        // Feil som oppstår inne i denne blokken kan fanges opp
        // av catch-blokkene under.
        try
        {
            // Sender brukerkontekst, samtalehistorikk og cancellationToken
            // til Sami-tjenesten og venter på svaret.
            SamiReply reply = await _sami.RunAsync(
                context,
                history,
                cancellationToken
            );

            // Gjør svaret om til JSON som nettleseren kan lese.
            return Json(new
            {
                // Tekstsvaret fra Sami.
                // Widgeten kan vise dette som en melding i samtalen.
                reply = reply.Text,

                // Gjør hvert forslag i svaret om til et enklere objekt
                // med feltene widgeten trenger.
                suggestions = reply.Suggestions.Select(suggestion => new
                {
                    // ID-en til behovet forslaget gjelder.
                    needId = suggestion.NeedId,

                    // ID-en til ressursen som foreslås.
                    resourceId = suggestion.ResourceId,

                    // Navnet på den foreslåtte ressursen.
                    resourceName = suggestion.ResourceName,

                    // Navnet på ressursens type.
                    resourceType = suggestion.ResourceTypeName,

                    // Beskrivelsen av behovet som ressursen foreslås til.
                    needDescription = suggestion.NeedDescription,

                    // Avstanden mellom behovet og ressursen, i kilometer.
                    distanceKm = suggestion.DistanceKm,

                    // Begrunnelsen Sami-tjenesten har gitt for forslaget.
                    reason = suggestion.Reason
                }),

                // Gjør hvert ressursutkast om til data som widgeten kan vise
                // og bruke til å fylle ut et registreringsskjema.
                resourceDrafts = reply.ResourceDrafts.Select(draft => new
                {
                    // En ordbok med feltnavn og verdier fra utkastet.
                    // Feltnavnene er laget for å samsvare med skjemaet
                    // for registrering av ressurser.
                    fields = new Dictionary<string, string?>
                    {
                        // Verdien for ressursens type.
                        ["ResourceType"] = draft.ResourceType,

                        // Navnet på ressursen.
                        ["ResourceName"] = draft.ResourceName,

                        // Beskrivelse av ressursen.
                        ["Description"] = draft.Description,

                        // Gjør antallet om til tekst.
                        // InvariantCulture gir et kultur-uavhengig tekstformat.
                        ["Quantity"] = draft.Quantity.ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        ),

                        // Ressursens kapasitet.
                        ["Capacity"] = draft.Capacity,

                        // Gjør tilgjengelighetsperioden i måneder om til tekst.
                        ["AvailabilityMonths"] = draft.AvailabilityMonths.ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        ),

                        // Gateadressen som er oppgitt for ressursen.
                        ["StreetAddress"] = draft.StreetAddress,

                        // Poststed eller annen postlokasjon.
                        ["PostalLocation"] = draft.PostalLocation,

                        // Kommunen som er oppgitt.
                        ["Municipality"] = draft.Municipality,

                        // Gjør breddegraden om til tekst i et kultur-uavhengig format.
                        ["Latitude"] = draft.Latitude.ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        ),

                        // Gjør lengdegraden om til tekst i et kultur-uavhengig format.
                        ["Longitude"] = draft.Longitude.ToString(
                            System.Globalization.CultureInfo.InvariantCulture
                        ),

                        // Landskoden til kontakttelefonen.
                        ["ContactPhoneCountryCode"] = draft.ContactPhoneCountryCode,

                        // Telefonnummeret til kontaktpersonen.
                        ["ContactPhoneNumber"] = draft.ContactPhoneNumber
                    },

                    // Lager en oppsummering av utkastet.
                    // Denne kan vises på en mer lesbar måte i widgeten.
                    summary = new
                    {
                        // Et visningsvennlig navn på ressurstypen.
                        typeName = draft.ResourceTypeName,

                        // Navnet på ressursen.
                        name = draft.ResourceName,

                        // Beskrivelsen av ressursen.
                        description = draft.Description,

                        // Antallet som er oppgitt.
                        quantity = draft.Quantity,

                        // Kapasiteten som er oppgitt.
                        capacity = draft.Capacity,

                        // Et visningsvennlig navn for tilgjengeligheten.
                        availability = draft.AvailabilityName,

                        // Setter sammen gateadresse, poststed og kommune
                        // til én tekst med komma mellom delene.
                        address = string.Join(
                            ", ",

                            // Oppretter en samling med adressedelene.
                            new[]
                            {
                                draft.StreetAddress,
                                draft.PostalLocation,
                                draft.Municipality
                            }

                            // Tar bare med deler som ikke er tomme.
                            .Where(part => !string.IsNullOrWhiteSpace(part))
                        ),

                        // Sjekker om telefonnummeret mangler.
                        phone = draft.ContactPhoneNumber is null

                            // Hvis nummeret mangler, returneres null.
                            ? null

                            // Ellers settes landskode og nummer sammen.
                            : draft.ContactPhoneCountryCode
                                + " "
                                + draft.ContactPhoneNumber
                    }
                })

                // Her avsluttes objektet for ressursutkastene.
            });

            // Her avsluttes JSON-svaret og returneres til nettleseren.
        }

        // Fanger en kjent feiltype som betyr at chatmodellen ikke er tilgjengelig.
        catch (ChatModelUnavailableException exception)
        {
            // Registrerer en advarsel på serveren med informasjon om feilen.
            _logger.LogWarning(exception, "Sami er ikke tilgjengelig");

            // Returnerer HTTP 503 Service Unavailable med en brukervennlig
            // feilmelding som widgeten kan vise.
            return StatusCode(503, new
            {
                // Forteller at Sami er utilgjengelig, men viser samtidig
                // til en alternativ funksjon i portalen.
                error = "Sami er ikke tilgjengelig akkurat nå. "
                        + "Du kan fortsatt bruke portalen som vanlig, "
                        + "f.eks. «Finn ressurser» på et behov."
            });
        }

        // Fanger en avbruddsfeil bare dersom cancellationToken
        // faktisk viser at forespørselen er avbrutt.
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            // Returnerer et tomt resultat når forespørselen er avbrutt.
            // Dette kan for eksempel skje dersom brukeren forlater siden.
            return new EmptyResult();
        }

        // Fanger andre feil som oppstår inne i try-blokken.
        catch (Exception exception)
        {
            // Logger den uventede feilen på serveren.
            // exception inneholder teknisk informasjon om hva som skjedde.
            _logger.LogError(exception, "Uventet feil i Sami");

            // Returnerer HTTP 500 Internal Server Error.
            return StatusCode(500, new
            {
                // Gir widgeten en forståelig feilmelding uten å sende
                // hele den tekniske feilen til brukeren.
                error = "Noe gikk galt hos Sami. Prøv igjen, "
                        + "eller still spørsmålet på en annen måte."
            });
        }

        // Her slutter Chat-metoden.
    }

    // Her slutter SamiController-klassen.
}