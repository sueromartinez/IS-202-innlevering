/*
    MatchingViewModels.cs

    Hva filen gjør: Det matchingsidene viser: behovet, ressursene og forespørslene.
*/

using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services.Matching;

namespace FirstWebAppInDocker.ViewModels;

/// <summary>
/// Det koordineringstavla (GET /Match) viser: aktive behov, løste behov og hvor mange
/// forespørsler hvert behov har. Erstatter ViewBag, slik at viewet får sjekkede typer.
/// </summary>
public class MatchIndexViewModel
{
    /// <summary>Behov som ikke er løst. Fordeles på de tre kolonnene på tavla.</summary>
    public List<Need> ActiveNeeds { get; init; } = new();

    /// <summary>Løste behov. Vises i en egen liste under tavla.</summary>
    public List<Need> ResolvedNeeds { get; init; } = new();

    /// <summary>Behov-ID → antall forespørsler som venter på svar.</summary>
    public Dictionary<int, int> PendingByNeed { get; init; } = new();

    /// <summary>Behov-ID → antall bekreftede forespørsler.</summary>
    public Dictionary<int, int> ConfirmedByNeed { get; init; } = new();

    /// <summary>Behov-ID → venter + bekreftet.</summary>
    public Dictionary<int, int> TotalByNeed { get; init; } = new();

    /// <summary>Antall forespørsler som venter på svar for behovet, eller 0.</summary>
    public int PendingFor(int needId) => PendingByNeed.GetValueOrDefault(needId);

    /// <summary>Antall bekreftede forespørsler for behovet, eller 0.</summary>
    public int ConfirmedFor(int needId) => ConfirmedByNeed.GetValueOrDefault(needId);

    /// <summary>Antall aktive forespørsler totalt for behovet, eller 0.</summary>
    public int TotalFor(int needId) => TotalByNeed.GetValueOrDefault(needId);
}

/// <summary>Siden "Finn ressurser" for ett behov.</summary>
public class MatchNeedViewModel
{
    public Need Need { get; init; } = new();

    public double RadiusKm { get; init; }

    /// <summary>
    /// Ressursene som passer, nærmest først. Vises som kort og som markører på kartet.
    /// </summary>
    public List<ResourceCandidate> Candidates { get; init; } = new();

    /// <summary>Forespørslene som allerede er sendt, vist nederst på siden.</summary>
    public List<AssignmentRowViewModel> Assignments { get; init; } = new();
}

/// <summary>
/// En forespørsel slik den offentlige aktøren ser den, med kontaktinformasjon til eieren.
/// </summary>
public class AssignmentRowViewModel
{
    public int Id { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public ResourceType ResourceType { get; init; }

    public AssignmentStatus Status { get; init; }

    public string? Message { get; init; }

    /// <summary>
    /// true hvis forespørselen kom fra et forslag fra Sami. Vises med et lite merke.
    /// </summary>
    public bool SuggestedByAssistant { get; init; }

    /// <summary>Kontaktinfo til eieren av ressursen.</summary>
    public string? ContactEmail { get; init; }

    public string? ContactPhone { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime? RespondedAt { get; init; }
}

/// <summary>
/// En forespørsel slik den frivillige ser den. Kontaktinfo til den offentlige aktøren vises først
/// etter at den frivillige har bekreftet.
/// </summary>
public class VolunteerRequestViewModel
{
    public int Id { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public ResourceType NeedType { get; init; }

    public NeedPriority NeedPriority { get; init; }

    public string NeedDescription { get; init; } = string.Empty;

    public int NeedQuantity { get; init; }

    public DateTime? NeedDeadline { get; init; }

    /// <summary>Avstand i luftlinje mellom behovet og ressursen.</summary>
    public double DistanceKm { get; init; }

    public AssignmentStatus Status { get; init; }

    public string? Message { get; init; }

    /// <summary>Kontaktinfo til den som spurte. null til forespørselen er bekreftet.</summary>
    public string? RequesterContact { get; init; }

    public DateTime CreatedAt { get; init; }
}

/// <summary>Siden "Behov jeg kan hjelpe med".</summary>
public class MatchingNeedsViewModel
{
    public double RadiusKm { get; init; }

    /// <summary>
    /// false hvis brukeren ikke har noen ledige ressurser. Da viser siden «Registrer en ressurs
    /// først».
    /// </summary>
    public bool HasAvailableResources { get; init; }

    public List<NeedCandidate> Needs { get; init; } = new();
}
