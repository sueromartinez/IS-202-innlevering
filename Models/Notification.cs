/*
    Notification.cs – et varsel

    Hva filen gjør: Et varsel til en bruker, lagret i databasen. Link sender brukeren rett til
    riktig side.

    På nettsiden: Tallet på varselklokka øverst og listen på siden «Varsler».

    Oppgavekrav: 10, 19
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.Models;

/*
    Et varsel som vises under varselklokken i portalen.
    Det samme varselet sendes også på e-post (og simulert SMS)
    av NotificationService.
*/
public class Notification
{
    // Primærnøkkel. Databasen gir hvert varsel et nytt tall automatisk.
    public int Id { get; set; }

    // Identity-ID til brukeren som skal få varselet.
    [Required]
    [StringLength(255)]
    public string UserId { get; set; }
        = string.Empty;

    // Overskriften som vises i fet skrift i varsellisten.
    [Required]
    [StringLength(150)]
    public string Title { get; set; }
        = string.Empty;

    // Selve meldingen under overskriften.
    [Required]
    [StringLength(500)]
    public string Message { get; set; }
        = string.Empty;

    // Relativ lenke i portalen, f.eks. "/Request".
    [StringLength(300)]
    public string? Link { get; set; }

    // false til brukeren har åpnet varsellisten. Uleste varsler gir det røde tallet på klokka.
    public bool IsRead { get; set; }

    public DateTime CreatedAt { get; set; }
        = DateTime.UtcNow;
}
