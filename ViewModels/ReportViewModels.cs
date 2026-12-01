/*
    ReportViewModels.cs

    Hva filen gjør: Det rapportsidene viser.
*/

using FirstWebAppInDocker.Models;

namespace FirstWebAppInDocker.ViewModels;

/// <summary>
/// Én ressurs i utskrift og eksport.
/// Feltene er flate og ferdig oversatt, slik at CSV og JSON blir lette å lese for andre systemer og
/// i Excel.
/// </summary>
public class ResourceReportRow
{
    public int Id { get; init; }

    public string Name { get; init; } = string.Empty;

    public ResourceType Type { get; init; }

    /// <summary>
    /// Typen og statusen står både som verdi og som norsk tekst, så eksporten kan leses av både
    /// mennesker og andre systemer.
    /// </summary>
    public string TypeName { get; init; } = string.Empty;

    public int Quantity { get; init; }

    public string? Capacity { get; init; }

    public string Description { get; init; } = string.Empty;

    public string Municipality { get; init; } = string.Empty;

    public string? Address { get; init; }

    public ResourceStatus Status { get; init; }

    public string StatusName { get; init; } = string.Empty;

    public DateOnly? AvailableUntil { get; init; }

    public string? OwnerName { get; init; }

    public string? ContactEmail { get; init; }

    public string? ContactPhone { get; init; }

    public double Latitude { get; init; }

    public double Longitude { get; init; }

    public DateTime RegisteredAt { get; init; }
}

/// <summary>Utskriftsvennlig ressursliste per kommune.</summary>
public class ResourceReportViewModel
{
    public string? Municipality { get; init; }

    public ResourceType? Type { get; init; }

    public bool OnlyAvailable { get; init; }

    public List<string> Municipalities { get; init; } = new();

    public List<ResourceReportGroup> Groups { get; init; } = new();

    /// <summary>Summen av ressursene i alle kommunene. Vises øverst på utskriften.</summary>
    public int TotalCount => Groups.Sum(group => group.Resources.Count);

    public DateTime GeneratedAt { get; init; }
}

public class ResourceReportGroup
{
    public string Municipality { get; init; } = string.Empty;

    public List<ResourceReportRow> Resources { get; init; } = new();
}

/// <summary>
/// Dekning per ressurstype: hvor mange åpne behov, og hvor mange tilgjengelige ressurser som
/// finnes.
/// </summary>
public class TypeCoverageRow
{
    public ResourceType Type { get; init; }

    public string TypeName { get; init; } = string.Empty;

    public int OpenNeeds { get; init; }

    public int AvailableResources { get; init; }

    /// <summary>
    /// Mangel: det finnes åpne behov, men ingen ledige ressurser av typen. Vises med rødt i
    /// rapporten.
    /// </summary>
    public bool IsGap => OpenNeeds > 0 && AvailableResources == 0;

    /// <summary>Knapp dekning: noen ledige ressurser, men færre enn behovene.</summary>
    public bool IsTight => OpenNeeds > 0 && AvailableResources > 0 && AvailableResources < OpenNeeds;
}

/// <summary>Et åpent behov i situasjonsrapporten.</summary>
public class OpenNeedRow
{
    public int Id { get; init; }

    public string Description { get; init; } = string.Empty;

    public string TypeName { get; init; } = string.Empty;

    public string PriorityName { get; init; } = string.Empty;

    public string StatusName { get; init; } = string.Empty;

    public bool IsAcute { get; init; }

    public bool IsAssigned { get; init; }

    /// <summary>Fristen er passert. Vises med rød tekst.</summary>
    public bool IsOverdue { get; init; }

    public int Quantity { get; init; }

    public DateTime? Deadline { get; init; }

    public DateTime CreatedAt { get; init; }

    /// <summary>Tilgjengelige ressurser av riktig type innen 50 km.</summary>
    public int NearbyResources { get; init; }
}

public class MunicipalityRow
{
    public string Municipality { get; init; } = string.Empty;

    public int Available { get; init; }

    public int Total { get; init; }
}

/// <summary>
/// Situasjonsrapporten. Tallene regnes ut direkte fra databasen, så rapporten virker også når
/// språkmodellen er nede.
/// </summary>
public class SituationReportViewModel
{
    public DateTime GeneratedAt { get; init; }

    public int OpenNeeds { get; init; }

    public int AcuteOpenNeeds { get; init; }

    public int OverdueNeeds { get; init; }

    public int AssignedNeeds { get; init; }

    public int ResolvedNeeds { get; init; }

    /// <summary>Åpne, ikke tildelte behov uten passende ressurs innen 50 km.</summary>
    public int UncoveredNeeds { get; init; }

    public int AvailableResources { get; init; }

    public int BusyResources { get; init; }

    public int TotalResources { get; init; }

    /// <summary>Forespørsler som venter på svar fra frivillige.</summary>
    public int PendingRequests { get; init; }

    public int ConfirmedLast24h { get; init; }

    /// <summary>Tabellen «Dekning per type».</summary>
    public List<TypeCoverageRow> Coverage { get; init; } = new();

    /// <summary>Åpne behov sortert: ikke tildelte først, så akutte, så frist, så eldste.</summary>
    public List<OpenNeedRow> PriorityNeeds { get; init; } = new();

    public List<OpenNeedRow> Uncovered { get; init; } = new();

    public List<MunicipalityRow> Municipalities { get; init; } = new();

    /// <summary>Kort oppsummering laget uten AI (regelbasert).</summary>
    public List<string> AutomaticSummary { get; set; } = new();
}
