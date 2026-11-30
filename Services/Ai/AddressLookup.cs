/*
    AddressLookup.cs – fra adresse til kartposisjon

    Hva filen gjør: Slår først opp i Kartverkets adresse-API (offisielle norske adresser), og
    bruker Nominatim/OpenStreetMap som reserve for stedsnavn uten gateadresse.

    På nettsiden: Brukes når Sami registrerer en ressurs ut fra en adresse brukeren skriver i
    chatten.
*/

using System.Globalization;
using System.Text.Json;

namespace FirstWebAppInDocker.Services.Ai;

/*
    Resultatet av et adresseoppslag, delt opp slik
    registreringsskjemaet for ressurser vil ha det.
*/
public record AddressResult(
    string StreetAddress,
    string? PostalLocation,
    string? Municipality,
    double Latitude,
    double Longitude);

/*
    Gjør en adresse eller et stedsnavn om til en plassering.
    Eget grensesnitt, slik at testene kan bruke et falskt oppslag uten nettverk.

    Begrep: interfacet gjør at SamiTools ikke trenger å vite at det er Kartverket bak. I testene
    byttes det ut med et falskt oppslag.
*/
public interface IAddressLookup
{
    Task<AddressResult?> LookupAsync(string text, CancellationToken cancellationToken);
}

/*
    Slår opp adresser hos Kartverket, samme tjeneste som adressefeltet
    i registreringsskjemaet bruker. Finner Kartverket ingen adresse
    (f.eks. bare et stedsnavn som «Grimstad sentrum»), brukes Nominatim.
*/
public class KartverketAddressLookup : IAddressLookup
{
    #region Felt og konstruktør

    private readonly HttpClient _httpClient;

    // Reserve når Kartverket ikke finner en gateadresse.
    private readonly NominatimGeocoder _geocoder;

    private readonly ILogger<KartverketAddressLookup> _logger;

    public KartverketAddressLookup(
        HttpClient httpClient,
        NominatimGeocoder nominatim,
        ILogger<KartverketAddressLookup> logger)
    {
        _geocoder = nominatim;
        _logger = logger;

        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://api.kartverket.no/");
        _httpClient.Timeout = TimeSpan.FromSeconds(10);
    }

    #endregion

    #region Adressesøk

    public async Task<AddressResult?> LookupAsync(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        // Teksten brukeren skrev til Sami, for eksempel «Storgata 1, Grimstad».
        string query = text.Trim();

        // Prøver Kartverket først. Det gir gate, postnummer og kommune hver for seg.
        AddressResult? address = await SearchKartverketAsync(query, cancellationToken);

        if (address is not null)
        {
            return address;
        }

        // Stedsnavn uten gateadresse: bruk Nominatim og behold teksten som adresse.
        GeocodeResult? place = await _geocoder.GeocodeAsync(query, cancellationToken);

        if (place is null)
        {
            return null;
        }

        return new AddressResult(
            // Teksten brukes som adresse, klippet til 200 tegn.
            query.Length > 200 ? query[..200] : query,
            null,
            null,
            place.Latitude,
            place.Longitude);
    }

    #endregion

    #region Hjelpemetoder

    private async Task<AddressResult?> SearchKartverketAsync(string query, CancellationToken cancellationToken)
    {
        /*
            treffPerSide=1 gir bare beste treff. utkoordsys=4326 betyr vanlige GPS-koordinater
            (breddegrad og lengdegrad).
        */
        string url =
            "adresser/v1/sok?treffPerSide=1&utkoordsys=4326&sok="
            + Uri.EscapeDataString(query);

        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using JsonDocument document =
                await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);

            // Kartverket svarer med en liste under adresser. Tom liste betyr ingen treff.
            if (!document.RootElement.TryGetProperty("adresser", out JsonElement addresses)
                || addresses.ValueKind != JsonValueKind.Array
                || addresses.GetArrayLength() == 0)
            {
                return null;
            }

            JsonElement item = addresses[0];

            // representasjonspunkt er koordinatene til adressen.
            if (!item.TryGetProperty("representasjonspunkt", out JsonElement point)
                || !TryGetNumber(point, "lat", out double latitude)
                || !TryGetNumber(point, "lon", out double longitude))
            {
                return null;
            }

            // Leser ut delene av adressen, slik skjemaet vil ha dem.
            string? street = GetString(item, "adressetekst");
            string? postalCode = GetString(item, "postnummer");
            string? postalPlace = GetString(item, "poststed");
            string? municipality = GetString(item, "kommunenavn");

            if (string.IsNullOrWhiteSpace(street))
            {
                return null;
            }

            // Setter sammen postnummer og poststed, for eksempel «4876, GRIMSTAD».
            string? postalLocation =
                string.Join(", ", new[] { postalCode, postalPlace }.Where(value => !string.IsNullOrWhiteSpace(value)));

            return new AddressResult(
                street,
                string.IsNullOrWhiteSpace(postalLocation) ? null : postalLocation,
                ToTitleCase(municipality),
                latitude,
                longitude);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or JsonException)
        {
            _logger.LogWarning(exception, "Adresseoppslag hos Kartverket feilet for {Query}", query);
            return null;
        }
    }

    private static string? GetString(JsonElement element, string name)
    {
        // Henter et tekstfelt fra JSON, eller null hvis det mangler.
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;
    }

    private static bool TryGetNumber(JsonElement element, string name, out double number)
    {
        number = 0;

        /*
            Henter et tall fra JSON og sjekker at det er et gyldig tall. Begrep: out betyr at
            metoden gir tilbake en ekstra verdi gjennom parameteren.
        */
        return element.TryGetProperty(name, out JsonElement value)
            && value.ValueKind == JsonValueKind.Number
            && value.TryGetDouble(out number)
            && double.IsFinite(number);
    }

    // Kartverket skriver kommunenavn med store bokstaver ("GRIMSTAD").
    private static string? ToTitleCase(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return CultureInfo.InvariantCulture.TextInfo.ToTitleCase(value.ToLowerInvariant());
    }

    #endregion
}
