/*
    NeedAssignment.cs – en forespørsel

    Hva filen gjør: Kobler et behov til en ressurs. Én rad betyr "dette behovet har spurt om
    denne ressursen". Den har egne opplysninger (status, melding, tidspunkt), derfor er den en
    egen tabell.
    Gangen: offentlig aktør sender forespørsel (Requested) → frivillig bekrefter (Confirmed)
    eller avslår (Declined) → eller forespørselen avbrytes (Cancelled).

    På nettsiden: Den frivillige ser forespørselen under «Forespørsler». Den offentlige aktøren
    ser den under «Tildelinger» og på «Finn ressurser».
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// En kobling mellom et behov og en ressurs.
///
/// Flyten er:
/// 1. En offentlig aktør (eventuelt etter forslag fra Sami)
///    sender en forespørsel → Status = Requested.
/// 2. Eieren av ressursen får varsel og bekrefter eller avslår.
/// 3. Ved bekreftelse blir behovet "Tildelt" og ressursen "Opptatt".
///
/// Sami kan aldri opprette en tildeling selv. Den kan bare foreslå, og et menneske må trykke "Send
/// forespørsel".
/// </summary>
public class NeedAssignment
{
    public int Id { get; set; }

    /// <summary>
    /// Fremmednøkkel til behovet. EF Core kobler NeedId og Need automatisk fordi navnene passer.
    /// </summary>
    public int NeedId { get; set; }

    public Need? Need { get; set; }

    /// <summary>Fremmednøkkel til ressursen.</summary>
    public int ResourceId { get; set; }

    public Resource? Resource { get; set; }

    /// <summary>
    /// Sendt → Bekreftet, Avslått eller Avbrutt. Status er også en samtidighetsnøkkel (se
    /// ApplicationDbContext), så to personer ikke kan endre den samtidig.
    /// </summary>
    public AssignmentStatus Status { get; set; }
        = AssignmentStatus.Requested;

    /// <summary>Hvorfor ressursen passer, vises for den frivillige.</summary>
    [StringLength(500)]
    public string? Message { get; set; }

    /// <summary>Identity-ID til den offentlige aktøren som sendte forespørselen.</summary>
    [StringLength(255)]
    public string RequestedByUserId { get; set; }
        = string.Empty;

    /// <summary>Viser om forespørselen kom fra et forslag fra Sami.</summary>
    public bool SuggestedByAssistant { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;

    /// <summary>Når den frivillige svarte. null til det er svart.</summary>
    public DateTime? RespondedAt { get; set; }
}

/// <summary>
/// Statusene en forespørsel kan ha, med norske navn til nettsiden.
/// Bare første verdi har et tall (= 0) for å vise at den er standardverdien med vilje.
/// De neste får 1, 2, 3 … automatisk i den rekkefølgen de står. Verdiene lagres som tall i
/// databasen, så nye verdier legges alltid til nederst, og rekkefølgen endres aldri.
/// </summary>
public enum AssignmentStatus
{
    /// <summary>Forespørselen er sendt og venter på svar. Standardverdien.</summary>
    [Display(Name = "Venter på svar")]
    Requested = 0,

    [Display(Name = "Bekreftet")]
    Confirmed,

    [Display(Name = "Avslått")]
    Declined,

    [Display(Name = "Avbrutt")]
    Cancelled
}
