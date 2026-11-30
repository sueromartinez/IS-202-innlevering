using System.ComponentModel.DataAnnotations;
/*
    Resource.cs – en ressurs

    Hva filen gjør: Beskriver én ressurs en frivillig har registrert, for eksempel et aggregat,
    en båt eller en traktor. Blir tabellen Resources i databasen. Attributtene ([Required],
    [StringLength] ...) gir riktige kolonner i databasen og automatisk sjekk av skjemaet.

    På nettsiden: Det brukeren fyller ut i «Registrer ressurs» havner her. Det vises igjen i
    ressursoversikten («Ressurser» i menyen), på dashbordet og som markør på kartet.

    Oppgavekrav: 9, 13, 21, 22
*/

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FirstWebAppInDocker.Models;

/*
    Representerer en ressurs registrert av en ressursleverandør
    i Beredskapsportalen.

    Ressursen inneholder informasjon om type, kapasitet,
    tilgjengelighet, geografisk plassering og eierskap.

    Hver property blir en kolonne i tabellen Resources. Attributtene ([Required], [StringLength])
    blir regler i databasen.
*/
public class Resource
{
    #region Identifikasjon

    // Unik identifikator for ressursen.
    public int Id { get; set; }

    [Required]
    [StringLength(150)]
    public string Name { get; set; } = string.Empty;

    #endregion

    #region Ressursinformasjon

    /// <summary>
    /// Kategorien ressursen tilhører.
    /// </summary>
    [EnumDataType(typeof(ResourceType),
        ErrorMessage = "Velg en gyldig ressurskategori.")]
    public ResourceType ResourceType { get; set; }
        = ResourceType.Other;

    /// <summary>
    /// Navnet på ressursen.
    /// </summary>
    [Required(ErrorMessage = "Du må oppgi et ressursnavn.")]
    [StringLength(100, MinimumLength = 3,
        ErrorMessage = "Ressursnavnet må være mellom 3 og 100 tegn.")]
    public string ResourceName { get; set; } = string.Empty;

    /// <summary>
    /// Beskrivelse av ressursens egenskaper og bruksområder.
    /// </summary>
    [Required(ErrorMessage = "Du må skrive en beskrivelse.")]
    [StringLength(500, MinimumLength = 10,
        ErrorMessage = "Beskrivelsen må være mellom 10 og 500 tegn.")]
    public string Description { get; set; } = string.Empty;

<<<<<<< HEAD
     /// <summary>
    /// Antall enheter som er registrert.
    /// </summary>
    [Range(1, int.MaxValue,
        ErrorMessage = "Antallet må være minst 1.")]
=======
    /*
        Antall enheter som er registrert.

        [Range] krever at tallet er minst 1.
    */
    [Range(1, int.MaxValue)]
>>>>>>> origin/main
    public int Quantity { get; set; } = 1;

    // Ressursens kapasitet, beskrevet ut fra ressurstype.
    [StringLength(200)]
    public string? Capacity { get; set; }

    /*
        Teksten for perioden, for eksempel «6 måneder; til 2027-05-30» (se
        Services/ResourceAvailability.cs).
    */
    [StringLength(200)]
    public string? Availability { get; set; }

    #endregion

    #region Geografisk plassering

    // Ressursens registrerte adresse.
    [StringLength(200)]
    public string? Address { get; set; }

    /*
        Plasseringen fra kartet i skjemaet (breddegrad/lengdegrad).
        På nettsiden: brukes til markøren på kartene og til å regne ut avstand til behov.
    */
    public double Latitude { get; set; }

    /*
        Geografisk lengdegrad for ressursen.

        Eksisterende databasefelt beholdes for kompatibilitet
        med EF Core, kartvisninger og matching.
    */
    public double Longitude { get; set; }

    /*
        [NotMapped] betyr at dette ikke er en kolonne i databasen, bare en hjelpeegenskap i
        koden.

        Ressursens geografiske posisjon som Coordinate.

        Egenskapen bruker de eksisterende koordinatfeltene
        og oppretter ingen ekstra databasekolonner.

        Bruk de kartlagte koordinatfeltene i EF Core-spørringer
        inntil datamodellen støtter geografiske databasetyper.
    */
    [NotMapped]
    public Coordinate Position
    {
        // Leser de to kolonnene som én Coordinate.
        get => new Coordinate(Latitude, Longitude);

        set
        {
            Latitude = value.Latitude;
            Longitude = value.Longitude;
        }
    }

    #endregion

    #region Kontaktinformasjon

    /*
        E-postadressen til ressursens kontaktperson.

        [EmailAddress] sjekker at teksten ser ut som en e-postadresse.
    */
    [EmailAddress]
    [StringLength(150)]
    public string? ContactEmail { get; set; }

    // Landskoden til kontaktpersonens telefonnummer.
    [StringLength(5)]
    public string? ContactPhoneCountryCode { get; set; }

    // Kontaktpersonens telefonnummer uten landskode.
    [StringLength(20)]
    public string? ContactPhoneNumber { get; set; }

    #endregion

    #region Eierskap

    /// <summary>
    /// Permanent Identity-ID til brukeren som eier ressursen.
    /// Nullable fordi eldre ressurser kan mangle Identity-ID.
    /// Brukes til at en frivillig bare ser og kan endre sine egne ressurser.
    /// </summary>
    
    [StringLength(255)]
    public string? OwnerUserId { get; set; }

    /*
        Navigasjon til Identity-brukeren som eier ressursen.

        Fremmednøkkel til eieren i AspNetUsers. Owner fylles inn med Include(r => r.Owner).
    */
    [ForeignKey(nameof(OwnerUserId))]
    public ApplicationUser? Owner { get; set; }

    /// <summary>
    /// E-postadressen som ble registrert som ressurseier.
    /// Beholdes av hensyn til eldre data og historikk.
    /// Permanent eierskap skal kontrolleres gjennom OwnerUserId.
    /// </summary>
    
    [Required]
    [StringLength(150)]
    public string OwnerEmail { get; set; } = string.Empty;

    #endregion

    #region Metadata og status

    // Tidspunktet ressursen ble registrert, angitt i UTC.
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Angir om ressursen er tilgjengelig.
    /// Ressursen blir opptatt ved bekreftet tildeling
    /// og kan bli tilgjengelig igjen når tildelingen avsluttes.
    /// På nettsiden vises dette som en statusmerkelapp.
    /// Bare tilgjengelige ressurser foreslås i matchingen.
    /// </summary>
    public bool IsAvailable { get; set; } = true;
    public ResourceStatus Status { get; set; }
        = ResourceStatus.Available;

    #endregion
}

/*
    Angir om en ressurs er tilgjengelig for forespørsler.

    Tallverdiene beholdes av hensyn til eksisterende data.
*/
public enum ResourceStatus
{
    /*
        Ressursen er tilgjengelig.

        Tallene lagres i databasen. Endres de, blir gamle data feil, så de står fast.
    */
    [Display(Name = "Tilgjengelig")]
    Available = 0,

    // Ressursen er opptatt av en tildeling.
    [Display(Name = "Opptatt")]
    Busy = 1,

    // Ressursen er ikke tilgjengelig.
    [Display(Name = "Utilgjengelig")]
    Unavailable = 2
}