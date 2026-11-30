/*
    ReportService.cs – tallene i rapporten

    Hva filen gjør: Regner ut nøkkeltallene (åpne behov, akutte, ledige ressurser per type ...),
    lager CSV og JSON til eksport, og teksten Sami får når han skal skrive oppsummeringen.

    På nettsiden: Tallene og listene på «Rapporter»-siden og filene man laster ned.

    Oppgavekrav: 10
*/

using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services.Matching;
using FirstWebAppInDocker.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Services.Reports;

/*
    Henter data til utskrift, eksport og situasjonsrapport.

    All utregning skjer her og ikke i språkmodellen, slik at tallene
    alltid stemmer og rapporten virker selv uten AI.
    Hjelpemetodene som ikke trenger database er statiske og testbare.
*/
public class ReportService
{
    #region Felt og konstruktør

    /*
        Begrep: en systemprompt er instruksen språkmodellen får før selve spørsmålet. Den bestemmer
        formen på svaret: tre overskrifter, kort og bare med tallene vi gir.
    */
    public const string AiSystemPrompt =
        "Du er Sami, assistenten i Beredskapsportalen for Heimevernet og offentlige aktører. "
        + "Du skal skrive en kort situasjonsrapport på norsk bokmål til en beredskapsleder. "
        + "Bruk KUN tallene og opplysningene du får. Ikke finn på tall, steder eller hendelser. "
        + "Skriv nøkternt og konkret, uten innledning og uten avslutningshilsen. "
        + "Bruk nøyaktig disse tre overskriftene, hver på egen linje: "
        + "«Situasjonsbilde» (2–3 setninger), «Viktigste risikoer» (2–4 punkter som starter med «- ») "
        + "og «Anbefalte tiltak» (3 punkter som starter med «- »). "
        + "Maks 180 ord totalt. Ikke bruk markdown som ** eller #.";

    /*
        Innstillinger for JSON-eksporten: pent innrykk, og feltnavn som starter med liten bokstav
        (camelCase).
    */
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Skriver æøå som vanlige tegn i stedet for æ.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.All)
    };

    private readonly ApplicationDbContext _context;

    // Teller ressurser i nærheten av hvert behov (Services/Matching/NeedCoverageService.cs).
    private readonly NeedCoverageService _coverage;

    public ReportService(ApplicationDbContext context, NeedCoverageService coverage)
    {
        _context = context;
        _coverage = coverage;
    }

    #endregion

    #region Ressursliste og eksport

    // RESSURSLISTE (utskrift og eksport)

    /*
        Alle ressurser, eventuelt filtrert på kommune, type og tilgjengelighet.
        Sortert på kommune og deretter navn.
    */
    public async Task<List<ResourceReportRow>> GetResourceRowsAsync(
        string? municipality,
        ResourceType? type,
        bool onlyAvailable)
    {
        DateTime now = DateTime.UtcNow;

        /*
            Starter spørringen. Include henter eieren (brukeren) i samme spørring, så vi har navn og
            telefon.
        */
        IQueryable<Resource> query =
            _context.Resources
                .AsNoTracking()
                .Include(resource => resource.Owner);

        // Type filtreres i databasen.
        if (type.HasValue)
        {
            query = query.Where(resource => resource.ResourceType == type.Value);
        }

        List<Resource> resources = await query.ToListAsync();

        // Gjør hver ressurs om til en rad i rapporten.
        IEnumerable<ResourceReportRow> rows = resources.Select(resource => ToRow(resource, now));

        // Kommune filtreres i minnet, fordi kommunen må leses ut av adresseteksten med C#-kode.
        if (!string.IsNullOrWhiteSpace(municipality))
        {
            rows = rows.Where(row =>
                string.Equals(row.Municipality, municipality.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        // Avkrysningen «Bare tilgjengelige».
        if (onlyAvailable)
        {
            rows = rows.Where(row => row.Status == ResourceStatus.Available);
        }

        return rows
            // Sorterer på kommune og så navn. true betyr at store og små bokstaver regnes som like.
            .OrderBy(row => row.Municipality, StringComparer.Create(CultureInfo.InvariantCulture, true))
            .ThenBy(row => row.Name, StringComparer.Create(CultureInfo.InvariantCulture, true))
            .ToList();
    }

    // Alle kommuner som har minst én ressurs (til nedtrekkslisten).
    public async Task<List<string>> GetMunicipalitiesAsync()
    {
        // Henter bare adressene, og finner kommunene i C#.
        List<string?> addresses =
            await _context.Resources
                .AsNoTracking()
                .Select(resource => resource.Address)
                .ToListAsync();

        return addresses
            .Select(ResourceDisplay.Municipality)
            // Hver kommune bare én gang, uansett store eller små bokstaver.
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.Create(CultureInfo.InvariantCulture, true))
            .ToList();
    }

    public static ResourceReportRow ToRow(Resource resource, DateTime nowUtc)
    {
        // Status der en utløpt periode regnes som utilgjengelig.
        ResourceStatus status =
            ResourceAvailability.EffectiveStatus(resource.Status, resource.Availability, nowUtc);

        // Kontakttelefon på ressursen, eller eierens telefon hvis den mangler.
        string? phone =
            string.IsNullOrWhiteSpace(resource.ContactPhoneNumber)
                ? resource.Owner?.PhoneNumber
                : $"{resource.ContactPhoneCountryCode} {resource.ContactPhoneNumber}".Trim();

        // Én rad med alt utskriften og eksporten trenger.
        return new ResourceReportRow
        {
            Id = resource.Id,
            Name = resource.ResourceName,
            Type = resource.ResourceType,
            TypeName = EnumDisplay.Name(resource.ResourceType),
            Quantity = resource.Quantity,
            Capacity = resource.Capacity,
            Description = resource.Description,
            Municipality = ResourceDisplay.Municipality(resource.Address),
            Address = ResourceDisplay.PrettyAddress(resource.Address),
            Status = status,
            StatusName = EnumDisplay.Name(status),
            AvailableUntil = ResourceAvailability.GetEndDate(resource.Availability),
            OwnerName = resource.Owner?.Name,
            ContactEmail = string.IsNullOrWhiteSpace(resource.ContactEmail) ? resource.OwnerEmail : resource.ContactEmail,
            ContactPhone = phone,
            Latitude = resource.Latitude,
            Longitude = resource.Longitude,
            RegisteredAt = resource.CreatedAt
        };
    }

    /*
        CSV med semikolon og UTF-8 BOM, slik at norsk Excel
        åpner filen med riktige kolonner og æøå.
    */
    public static byte[] ToCsv(IEnumerable<ResourceReportRow> rows)
    {
        /*
            Begrep: StringBuilder bygger en lang tekst bit for bit, mye raskere enn å legge sammen
            tekster med +.
        */
        StringBuilder builder = new StringBuilder();

        /*
            Første linje er kolonneoverskriftene. Semikolon skiller kolonnene, slik norsk Excel
            forventer.
        */
        builder.AppendLine(string.Join(';', new[]
        {
            "Id", "Navn", "Type", "Antall", "Kapasitet", "Status", "Tilgjengelig til",
            "Kommune", "Adresse", "Breddegrad", "Lengdegrad",
            "Eier", "E-post", "Telefon", "Registrert", "Beskrivelse"
        }));

        // Én linje per ressurs. Tekstfelt går gjennom Csv() for å gjøres trygge.
        foreach (ResourceReportRow row in rows)
        {
            builder.AppendLine(string.Join(';', new[]
            {
                row.Id.ToString(CultureInfo.InvariantCulture),
                Csv(row.Name),
                Csv(row.TypeName),
                row.Quantity.ToString(CultureInfo.InvariantCulture),
                Csv(row.Capacity),
                Csv(row.StatusName),
                row.AvailableUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                Csv(row.Municipality),
                Csv(row.Address),
                row.Latitude.ToString("0.000000", CultureInfo.InvariantCulture),
                row.Longitude.ToString("0.000000", CultureInfo.InvariantCulture),
                Csv(row.OwnerName),
                Csv(row.ContactEmail),
                Csv(row.ContactPhone),
                row.RegisteredAt.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
                Csv(row.Description)
            }));
        }

        /*
            Begrep: BOM er tre usynlige bytes først i filen som forteller Excel at teksten er UTF-8.
            Uten den blir æ, ø og å feil.
        */
        byte[] bom = Encoding.UTF8.GetPreamble();
        byte[] content = Encoding.UTF8.GetBytes(builder.ToString());

        return bom.Concat(content).ToArray();
    }

    /*
        Setter felt i anførselstegn når de inneholder skilletegn,
        og stopper formel-injeksjon i Excel (=, +, -, @).
    */
    public static string Csv(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        // Linjeskift inni en celle ville delt raden i to, så de byttes med mellomrom.
        string text = value.Replace("\r", " ").Replace("\n", " ");

        /*
            En celle som starter med = kunne blitt kjørt som en formel i Excel. Vi setter en
            apostrof foran, så den bare vises som tekst.
        */
        if (text[0] is '=' or '+' or '-' or '@')
        {
            text = "'" + text;
        }

        // Inneholder teksten skilletegn eller anførselstegn, må hele cellen stå i anførselstegn.
        bool needsQuotes = text.IndexOfAny(new[] { ';', '"', ',' }) >= 0;

        return needsQuotes
            // Anførselstegn inni teksten dobles (""), slik CSV-formatet krever.
            ? "\"" + text.Replace("\"", "\"\"") + "\""
            : text;
    }

    /*
        JSON for andre systemer (f.eks. Heimevernets egne verktøy).
        Enum-verdiene skrives som tekst, ikke tall.
    */
    public static byte[] ToJson(IEnumerable<ResourceReportRow> rows, DateTime generatedAtUtc)
    {
        // Hele JSON-filen: når den ble laget, hvor den kommer fra, antall og listen med ressurser.
        var document = new
        {
            generatedAt = generatedAtUtc.ToString("o", CultureInfo.InvariantCulture),
            source = "Beredskapsportalen",
            count = rows.Count(),
            resources = rows.Select(row => new
            {
                row.Id,
                row.Name,
                Type = row.Type.ToString(),
                row.TypeName,
                row.Quantity,
                row.Capacity,
                Status = row.Status.ToString(),
                row.StatusName,
                AvailableUntil = row.AvailableUntil?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                row.Municipality,
                row.Address,
                row.Latitude,
                row.Longitude,
                row.OwnerName,
                row.ContactEmail,
                row.ContactPhone,
                row.RegisteredAt,
                row.Description
            })
        };

        // Gjør objektet om til JSON-tekst som bytes, klar til nedlasting.
        return JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
    }

    #endregion

    #region Situasjonsrapport

    public async Task<SituationReportViewModel> BuildSituationAsync()
    {
        DateTime now = DateTime.UtcNow;

        // Henter alle behov og alle ressurser. Resten av tallene regnes ut i C#.
        List<Need> needs =
            await _context.Needs
                .AsNoTracking()
                .ToListAsync();

        List<Need> openNeeds = needs.Where(need => need.Status != NeedStatus.Resolved).ToList();

        // For hvert åpent behov: hvor mange passende ressurser finnes innen 50 km?
        Dictionary<int, int> nearby = await _coverage.CountNearbyResourcesAsync(openNeeds);

        List<Resource> resources =
            await _context.Resources
                .AsNoTracking()
                .ToListAsync();

        // Type, adresse og faktisk status for hver ressurs.
        var resourceStatuses =
            resources
                .Select(resource => new
                {
                    resource.ResourceType,
                    resource.Address,
                    Status = ResourceAvailability.EffectiveStatus(resource.Status, resource.Availability, now)
                })
                .ToList();

        DateTime dayAgo = now.AddHours(-24);

        // Forespørsler som venter på svar fra frivillige. CountAsync teller i databasen.
        int pendingRequests =
            await _context.NeedAssignments
                .CountAsync(assignment => assignment.Status == AssignmentStatus.Requested);

        // Forespørsler bekreftet det siste døgnet.
        int confirmedLast24h =
            await _context.NeedAssignments
                .CountAsync(assignment =>
                    assignment.Status == AssignmentStatus.Confirmed
                    && assignment.RespondedAt != null
                    && assignment.RespondedAt >= dayAgo);

        // Åpne behov som ikke er tildelt ennå: disse er det som faktisk mangler.
        List<Need> unassigned =
            openNeeds
                .Where(need => need.Status is NeedStatus.New or NeedStatus.UnderReview)
                .ToList();

        /*
            Én rad per ressurstype: åpne behov mot ledige ressurser. På nettsiden: tabellen «Dekning
            per type», der manglene står øverst.
        */
        List<TypeCoverageRow> coverage =
            Enum.GetValues<ResourceType>()
                .Select(type => new TypeCoverageRow
                {
                    Type = type,
                    TypeName = EnumDisplay.Name(type),
                    OpenNeeds = unassigned.Count(need => need.ResourceType == type),
                    AvailableResources = resourceStatuses.Count(resource =>
                        resource.ResourceType == type && resource.Status == ResourceStatus.Available)
                })
                .Where(row => row.OpenNeeds > 0 || row.AvailableResources > 0)
                .OrderByDescending(row => row.IsGap)
                .ThenByDescending(row => row.IsTight)
                .ThenByDescending(row => row.OpenNeeds)
                .ToList();

        /*
            Ikke tildelte først, så akutte, så nærmeste frist, så de som har ventet lengst.

            Liste over åpne behov til tabellen «Prioriterte behov».
        */
        List<OpenNeedRow> openRows =
            openNeeds
                .Select(need => new OpenNeedRow
                {
                    Id = need.Id,
                    Description = need.Description,
                    TypeName = EnumDisplay.Name(need.ResourceType),
                    PriorityName = EnumDisplay.Name(need.Priority),
                    StatusName = EnumDisplay.Name(need.Status),
                    IsAcute = need.Priority == NeedPriority.Acute,
                    IsAssigned = need.Status == NeedStatus.Assigned,
                    IsOverdue = IsOverdue(need, now),
                    Quantity = need.Quantity,
                    Deadline = need.Deadline,
                    CreatedAt = need.CreatedAt,
                    NearbyResources = nearby.GetValueOrDefault(need.Id)
                })
                .OrderBy(row => row.IsAssigned)
                .ThenByDescending(row => row.IsAcute)
                .ThenBy(row => row.Deadline ?? DateTime.MaxValue)
                .ThenBy(row => row.CreatedAt)
                .ToList();

        // Behov uten noen passende ressurs i nærheten, og som ikke er tildelt.
        List<OpenNeedRow> uncovered =
            openRows
                .Where(row => row.NearbyResources == 0 && !row.IsAssigned)
                .ToList();

        // Samler alle tallene. Nøkkeltallene vises i boksene øverst på rapportsiden.
        SituationReportViewModel model = new SituationReportViewModel
        {
            GeneratedAt = now,
            OpenNeeds = openNeeds.Count,
            AcuteOpenNeeds = openNeeds.Count(need => need.Priority == NeedPriority.Acute),
            OverdueNeeds = openNeeds.Count(need => IsOverdue(need, now)),
            AssignedNeeds = openNeeds.Count(need => need.Status == NeedStatus.Assigned),
            ResolvedNeeds = needs.Count(need => need.Status == NeedStatus.Resolved),
            UncoveredNeeds = uncovered.Count,
            AvailableResources = resourceStatuses.Count(resource => resource.Status == ResourceStatus.Available),
            BusyResources = resourceStatuses.Count(resource => resource.Status == ResourceStatus.Busy),
            TotalResources = resourceStatuses.Count,
            PendingRequests = pendingRequests,
            ConfirmedLast24h = confirmedLast24h,
            Coverage = coverage,
            PriorityNeeds = openRows.Take(8).ToList(),
            Uncovered = uncovered.Take(10).ToList(),
            // Antall ressurser per kommune, de 12 største.
            Municipalities = resourceStatuses
                .GroupBy(resource => ResourceDisplay.Municipality(resource.Address), StringComparer.OrdinalIgnoreCase)
                .Select(group => new MunicipalityRow
                {
                    Municipality = group.Key,
                    Available = group.Count(resource => resource.Status == ResourceStatus.Available),
                    Total = group.Count()
                })
                .OrderByDescending(row => row.Total)
                .Take(12)
                .ToList()
        };

        // Lager den automatiske oppsummeringen med faste regler, uten AI.
        model.AutomaticSummary = Summarize(model);

        return model;
    }

    /*
        Regelbasert oppsummering, brukt når AI ikke er tilgjengelig
        og som fasit Sami skal holde seg til.
    */
    public static List<string> Summarize(SituationReportViewModel report)
    {
        List<string> lines = new List<string>();

        // Hver if under legger til én setning i oppsummeringen hvis noe er verdt å nevne.
        if (report.OpenNeeds == 0)
        {
            lines.Add("Ingen åpne behov akkurat nå. Situasjonen er rolig.");
        }
        else
        {
            lines.Add(
                $"{ResourceDisplay.CountText(report.OpenNeeds, "åpent behov", "åpne behov")}, "
                + $"hvorav {report.AcuteOpenNeeds} akutt{(report.AcuteOpenNeeds == 1 ? "" : "e")} "
                + $"og {report.AssignedNeeds} allerede tildelt.");
        }

        int acuteUnassigned = report.PriorityNeeds.Count(row => row.IsAcute && !row.IsAssigned);

        if (acuteUnassigned > 0)
        {
            lines.Add($"{ResourceDisplay.CountText(acuteUnassigned, "akutt behov er", "akutte behov er")} ikke tildelt ennå og bør følges opp først.");
        }

        if (report.OverdueNeeds > 0)
        {
            lines.Add($"{ResourceDisplay.CountText(report.OverdueNeeds, "behov har", "behov har")} passert fristen.");
        }

        List<string> gaps =
            report.Coverage.Where(row => row.IsGap).Select(row => row.TypeName.ToLowerInvariant()).ToList();

        if (gaps.Count > 0)
        {
            lines.Add($"Mangler tilgjengelige ressurser av typen {JoinNorwegian(gaps)}. Vurder å be om hjelp utenfra.");
        }

        List<string> tight =
            report.Coverage.Where(row => row.IsTight).Select(row => row.TypeName.ToLowerInvariant()).ToList();

        if (tight.Count > 0)
        {
            lines.Add($"Knapp dekning for {JoinNorwegian(tight)}: færre tilgjengelige ressurser enn åpne behov.");
        }

        if (report.Uncovered.Count > 0)
        {
            lines.Add($"{ResourceDisplay.CountText(report.UncoveredNeeds, "behov har", "behov har")} ingen passende ressurs innen {NeedCoverageService.CoverageRadiusKm:0} km.");
        }

        if (report.PendingRequests > 0)
        {
            lines.Add($"{ResourceDisplay.CountText(report.PendingRequests, "forespørsel venter", "forespørsler venter")} på svar fra frivillige.");
        }

        lines.Add(
            $"{report.AvailableResources} av {report.TotalResources} registrerte ressurser er tilgjengelige nå"
            + (report.BusyResources > 0 ? $", {report.BusyResources} er opptatt." : "."));

        return lines;
    }

    // Fristen gjelder hele dagen, så behovet er passert først dagen etter.
    public static bool IsOverdue(Need need, DateTime nowUtc)
    {
        // Behovet har frist, er ikke løst, og fristen var i går eller tidligere.
        return need.Deadline.HasValue
               && need.Status != NeedStatus.Resolved
               && need.Deadline.Value.Date.AddDays(1) < nowUtc;
    }

    // «a», «a og b», «a, b og c».
    public static string JoinNorwegian(IReadOnlyList<string> items)
    {
        // Setter sammen en liste på norsk med komma og «og» før siste ord.
        return items.Count switch
        {
            0 => "",
            1 => items[0],
            _ => string.Join(", ", items.Take(items.Count - 1)) + " og " + items[^1]
        };
    }

    /*
        Tallgrunnlaget Sami får. Bare tall og korte tekster,
        ingen navn, e-poster eller telefonnumre (personvern).
    */
    public static string BuildAiFacts(SituationReportViewModel report)
    {
        StringBuilder builder = new StringBuilder();

        /*
            Teksten Sami får. Den inneholder bare tall og korte beskrivelser, aldri navn eller
            kontaktinfo.
        */
        builder.AppendLine($"Tidspunkt (UTC): {report.GeneratedAt:yyyy-MM-dd HH:mm}");
        builder.AppendLine($"Åpne behov: {report.OpenNeeds} (akutte: {report.AcuteOpenNeeds}, tildelt: {report.AssignedNeeds}, passert frist: {report.OverdueNeeds})");
        builder.AppendLine($"Behov uten passende ressurs innen {NeedCoverageService.CoverageRadiusKm:0} km: {report.UncoveredNeeds}");
        builder.AppendLine($"Løste behov totalt: {report.ResolvedNeeds}");
        builder.AppendLine($"Ressurser: {report.AvailableResources} tilgjengelige, {report.BusyResources} opptatt, {report.TotalResources} totalt");
        builder.AppendLine($"Forespørsler som venter på svar: {report.PendingRequests}. Bekreftet siste døgn: {report.ConfirmedLast24h}");

        builder.AppendLine("Dekning per ressurstype (åpne, ikke tildelte behov / tilgjengelige ressurser):");
        foreach (TypeCoverageRow row in report.Coverage)
        {
            string flag = row.IsGap ? " MANGLER" : row.IsTight ? " KNAPP" : "";
            builder.AppendLine($"- {row.TypeName}: {row.OpenNeeds} / {row.AvailableResources}{flag}");
        }

        builder.AppendLine("Åpne behov (ikke tildelte og akutte først):");
        foreach (OpenNeedRow row in report.PriorityNeeds.Take(5))
        {
            string deadline = row.Deadline.HasValue ? $", frist {row.Deadline.Value:dd.MM}" + (row.IsOverdue ? " (passert)" : "") : "";
            string description = row.Description.Length > 120 ? row.Description[..120] + "…" : row.Description;
            builder.AppendLine(
                $"- {row.TypeName}, {row.Quantity} stk, {row.PriorityName}, {row.StatusName}{deadline}: {description} "
                + $"({row.NearbyResources} passende ressurser innen {NeedCoverageService.CoverageRadiusKm:0} km)");
        }

        builder.AppendLine("Ressurser per kommune (tilgjengelige / totalt):");
        foreach (MunicipalityRow row in report.Municipalities)
        {
            builder.AppendLine($"- {row.Municipality}: {row.Available} / {row.Total}");
        }

        return builder.ToString();
    }

    #endregion
}
