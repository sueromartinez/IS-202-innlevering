/*
    Notification.cs – et varsel

    Hva filen gjør: Et varsel til en bruker, lagret i databasen. Link sender brukeren rett til
    riktig side.

    På nettsiden: Tallet på varselklokka øverst og listen på siden «Varsler».
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Et varsel som vises under varselklokken i portalen. Det samme varselet sendes også på e-post (og
/// simulert SMS) av NotificationService.
/// </summary>
public class Notification
{
    /// <summary>Primærnøkkel. Databasen gir hvert varsel et nytt tall automatisk.</summary>
    public int Id { get; set; }

    /// <summary>Identity-ID til brukeren som skal få varselet.</summary>
    [Required]
    [StringLength(255)]
    public string UserId { get; set; }
        = string.Empty;

    /// <summary>Overskriften som vises i fet skrift i varsellisten.</summary>
    [Required]
    [StringLength(150)]
    public string Title { get; set; }
        = string.Empty;

    /// <summary>Selve meldingen under overskriften.</summary>
    [Required]
    [StringLength(500)]
    public string Message { get; set; }
        = string.Empty;

    /// <summary>Relativ lenke i portalen, f.eks. "/Request".</summary>
    [StringLength(300)]
    public string? Link { get; set; }

    /// <summary>
    /// false til brukeren har åpnet varsellisten. Uleste varsler gir det røde tallet på klokka.
    /// </summary>
    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;
}
