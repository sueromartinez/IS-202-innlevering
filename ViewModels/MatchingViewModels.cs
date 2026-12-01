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

// Siden "Finn ressurser" for ett behov.
public class MatchNeedViewModel
{
    public Need Need { get; init; } = new();

    public double RadiusKm { get; init; }

    // Ressursene som passer, nærmest først. Vises som kort og som markører på kartet.
    public List<ResourceCandidate> Candidates { get; init; } = new();

    // Forespørslene som allerede er sendt, vist nederst på siden.
    public List<AssignmentRowViewModel> Assignments { get; init; } = new();
}

/*
    En forespørsel slik den offentlige aktøren ser den,
    med kontaktinformasjon til eieren.
*/
public class AssignmentRowViewModel
{
    public int Id { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public ResourceType ResourceType { get; init; }

    public AssignmentStatus Status { get; init; }

    public string? Message { get; init; }

    // true hvis forespørselen kom fra et forslag fra Sami. Vises med et lite merke.
    public bool SuggestedByAssistant { get; init; }

    // Kontaktinfo til eieren av ressursen.
    public string? ContactEmail { get; init; }

    public string? ContactPhone { get; init; }

    public DateTime CreatedAt { get; init; }

    public DateTime? RespondedAt { get; init; }
}

/*
    En forespørsel slik den frivillige ser den.
    Kontaktinfo til den offentlige aktøren vises først
    etter at den frivillige har bekreftet.
*/
public class VolunteerRequestViewModel
{
    public int Id { get; init; }

    public string ResourceName { get; init; } = string.Empty;

    public ResourceType NeedType { get; init; }

    public NeedPriority NeedPriority { get; init; }

    public string NeedDescription { get; init; } = string.Empty;

    public int NeedQuantity { get; init; }

    public DateTime? NeedDeadline { get; init; }

    // Avstand i luftlinje mellom behovet og ressursen.
    public double DistanceKm { get; init; }

    public AssignmentStatus Status { get; init; }

    public string? Message { get; init; }

    // Kontaktinfo til den som spurte. null til forespørselen er bekreftet.
    public string? RequesterContact { get; init; }

    public DateTime CreatedAt { get; init; }
}

// Siden "Behov jeg kan hjelpe med".
public class MatchingNeedsViewModel
{
    public double RadiusKm { get; init; }

    /*
        false hvis brukeren ikke har noen ledige ressurser. Da viser siden «Registrer en ressurs
        først».
    */
    public bool HasAvailableResources { get; init; }

    public List<NeedCandidate> Needs { get; init; } = new();
}
