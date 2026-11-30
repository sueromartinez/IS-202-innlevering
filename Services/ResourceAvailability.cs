/*
    ResourceAvailability.cs – hvor lenge en ressurs er tilgjengelig

    Hva filen gjør: Valgene 1, 3, 6 og 12 måneder osv. Perioden og sluttdatoen lagres i
    tekstfeltet Availability, for eksempel "6 måneder; til 2027-05-01". En ressurs med utløpt
    periode regnes som utilgjengelig.

    På nettsiden: Feltet «Tilgjengelighet» i skjemaet og «Tilgjengelig til ...» i oversikten.
*/

using System.Globalization;
using FirstWebAppInDocker.Models;

namespace FirstWebAppInDocker.Services;

// Lagrer periode og sluttdato i det eksisterende tekstfeltet uten å endre databasen.
public static class ResourceAvailability
{
    /*
        Valgene i nedtrekkslisten «Tilgjengelig i» på skjemaet: antall måneder → tekst.
        IReadOnlyDictionary betyr at listen ikke kan endres utenfra.
    */
    public static IReadOnlyDictionary<int, string> Periods { get; } = new Dictionary<int, string>
    {
        [1] = "1 måned", [3] = "3 måneder", [6] = "6 måneder",
        [12] = "1 år", [24] = "2 år", [36] = "3 år"
    };

    // Lager teksten som lagres i Availability, for eksempel «6 måneder; til 2027-05-30».
    public static string CreatePeriod(int months, DateTime registeredAt)
    {
        // Ugyldig antall måneder er en programmeringsfeil, så vi kaster en feil.
        if (!Periods.ContainsKey(months)) throw new ArgumentOutOfRangeException(nameof(months));
        return $"{Periods[months]}; til {registeredAt.AddMonths(months):yyyy-MM-dd}";
    }

    /*
        Leser sluttdatoen ut av teksten igjen. null betyr at teksten ikke er i dette formatet (for
        eksempel eldre fritekst).
    */
    public static DateOnly? GetEndDate(string? availability)
    {
        // Deler teksten i periode og dato ved «; til ».
        string[]? parts = availability?.Split("; til ", StringSplitOptions.None);
        return parts?.Length == 2 && Periods.Values.Contains(parts[0])
            // Datoen må være på formen år-måned-dag. TryParseExact gir false i stedet for å krasje.
            && DateOnly.TryParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out var date) ? date : null;
    }

    // En utløpt periode er utilgjengelig; eldre fritekst tolkes ikke som en oppdiktet periode.
    public static ResourceStatus EffectiveStatus(ResourceStatus status, string? availability, DateTime now)
    {
        /*
            Er sluttdatoen passert, regnes ressursen som utilgjengelig, selv om status i databasen
            er Tilgjengelig.
        */
        DateOnly? end = GetEndDate(availability);
        return end.HasValue && end.Value < DateOnly.FromDateTime(now)
            ? ResourceStatus.Unavailable : status;
    }

    // Bevarer dashboardets gamle tekster og filtre når nye registreringer bruker periodefeltet.
    public static string? DashboardStatus(Resource resource)
    {
        // Eldre ressurser uten periode: vis teksten slik den er.
        if (!GetEndDate(resource.Availability).HasValue) return resource.Availability;

        // Nye ressurser: vis status som tekst på dashbordet.
        return EffectiveStatus(resource.Status, resource.Availability, DateTime.UtcNow) switch
        {
            ResourceStatus.Available => "Tilgjengelig",
            ResourceStatus.Unavailable => "Ikke tilgjengelig",
            _ => "Opptatt"
        };
    }
}
