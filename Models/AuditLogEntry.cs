/*
    AuditLogEntry.cs – en rad i aktivitetsloggen

    Hva filen gjør: Hvem gjorde hva, når og fra hvilken IP-adresse. Lagrer også e-posten, slik
    at loggen er lesbar selv om brukeren slettes senere.

    På nettsiden: Siden «Aktivitetslogg» som bare admin har tilgang til.
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Én linje i audit-loggen: hvem gjorde hva, og når.
///
/// Loggen gjør det mulig å etterprøve viktige handlinger i en krise, f.eks. hvem som sendte en
/// forespørsel, endret en rolle eller slettet en ressurs. Linjene endres eller slettes aldri fra
/// portalen.
/// </summary>
public class AuditLogEntry
{
    /// <summary>
    /// Primærnøkkel. long i stedet for int, fordi loggen kan bli veldig lang over tid. EF Core gjør
    /// en property som heter Id til primærnøkkel automatisk.
    /// </summary>
    public long Id { get; set; }

    /// <summary>
    /// Når handlingen skjedde, i UTC. Admin ser den i norsk tid i aktivitetsloggen.
    /// </summary>
    public DateTime Timestamp { get; set; }
        = DateTime.UtcNow;

    /// <summary>Identity-ID til brukeren som utførte handlingen (null hvis ukjent).</summary>
    [StringLength(255)]
    public string? UserId { get; set; }

    /// <summary>
    /// E-posten på handlingstidspunktet, så loggen kan leses selv om brukeren senere endrer e-post.
    /// </summary>
    [StringLength(150)]
    public string? UserEmail { get; set; }

    /// <summary>
    /// Kort kode for handlingen, f.eks. "ResourceDeleted". Se AuditActions.
    ///
    /// [Required] betyr at kolonnen ikke kan være tom (NOT NULL i databasen).
    /// </summary>
    [Required]
    [StringLength(60)]
    public string Action { get; set; }
        = string.Empty;

    /// <summary>Lesbar beskrivelse, f.eks. «Slettet ressursen «Sjark» (#12)».</summary>
    [Required]
    [StringLength(500)]
    public string Details { get; set; }
        = string.Empty;

    /// <summary>
    /// IP-adressen handlingen kom fra. 45 tegn holder også for lange IPv6-adresser.
    /// </summary>
    [StringLength(45)]
    public string? IpAddress { get; set; }
}
