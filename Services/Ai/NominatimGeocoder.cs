/*
    NominatimGeocoder.cs – reserve for adressesøk

    Hva filen gjør: Slår opp stedsnavn hos OpenStreetMap (Nominatim) når Kartverket ikke finner
    noe, for eksempel "Kjevik flyplass".
*/

using System.Globalization;
using System.Text.Json;

namespace FirstWebAppInDocker.Services.Ai;

// Svaret fra et stedsoppslag: koordinater og det fulle navnet på stedet.
public record GeocodeResult(double Latitude, double Longitude, string DisplayName);

/*
    Gjør et stedsnavn ("Grimstad sentrum") om til koordinater
    via Nominatim (OpenStreetMap), samme tjeneste som kartet bruker.

    Kalles fra serveren, ikke fra modellen direkte. Nominatim krever
    en beskrivende User-Agent og maks ett kall i sekundet.
*/
public class NominatimGeocoder
{
    #region Felt og konstruktør

    private readonly HttpClient _httpClient;

    private readonly ILogger<NominatimGeocoder> _logger;

    public NominatimGeocoder(HttpClient httpClient, ILogger<NominatimGeocoder> logger)
    {
        _logger = logger;

        _httpClient = httpClient;
        _httpClient.BaseAddress = new Uri("https://nominatim.openstreetmap.org/");
        _httpClient.Timeout = TimeSpan.FromSeconds(10);

        // Nominatim krever at hver app sier hvem den er (User-Agent). Ellers kan de blokkere oss.
        _httpClient.DefaultRequestHeaders.UserAgent.ParseAdd(
            "Beredskapsportal-studentprosjekt/1.0");
    }

    #endregion

    #region Adressesøk

    /*
        Returnerer null hvis stedet ikke finnes eller tjenesten ikke svarer.
        Søket begrenses til Norge.
    */
    public async Task<GeocodeResult?> GeocodeAsync(
        string place,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(place))
        {
            return null;
        }

        /*
            limit=1 gir bare beste treff, countrycodes=no begrenser til Norge. EscapeDataString gjør
            æ, ø, å og mellomrom trygge i adressen.
        */
        string url =
            "search?format=jsonv2&limit=1&countrycodes=no&q="
            + Uri.EscapeDataString(place.Trim());

        try
        {
            // Spør Nominatim og venter på svar.
            using HttpResponseMessage response = await _httpClient.GetAsync(url, cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using JsonDocument document =
                await JsonDocument.ParseAsync(
                    await response.Content.ReadAsStreamAsync(cancellationToken),
                    cancellationToken: cancellationToken);

            JsonElement root = document.RootElement;

            // Svaret er en liste. Tom liste betyr at stedet ikke ble funnet.
            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            {
                return null;
            }

            JsonElement first = root[0];

            // Nominatim returnerer koordinatene som tekst.
            double latitude = double.Parse(
                // InvariantCulture: punktum er desimaltegn, uansett språkinnstilling på serveren.
                first.GetProperty("lat").GetString()!, CultureInfo.InvariantCulture);

            double longitude = double.Parse(
                first.GetProperty("lon").GetString()!, CultureInfo.InvariantCulture);

            string displayName =
                first.TryGetProperty("display_name", out JsonElement name)
                    ? name.GetString() ?? place
                    : place;

            // Sami bruker koordinatene til å søke etter ressurser rundt stedet.
            return new GeocodeResult(latitude, longitude, displayName);
        }
        catch (Exception exception) when (
            exception is HttpRequestException or TaskCanceledException or JsonException or FormatException)
        {
            /*
                Feiler oppslaget, logger vi det og svarer null. Sami sier da fra at stedet ikke ble
                funnet.
            */
            _logger.LogWarning(exception, "Geokoding feilet for {Place}", place);
            return null;
        }
    }

    #endregion
}
