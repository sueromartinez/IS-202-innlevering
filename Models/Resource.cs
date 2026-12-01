/*
    Resource.cs – en ressurs

    Hva filen gjør: Beskriver én ressurs en frivillig har registrert, for eksempel et aggregat,
    en båt eller en traktor. Blir tabellen Resources i databasen. Attributtene ([Required],
    [StringLength] ...) gir riktige kolonner i databasen og automatisk sjekk av skjemaet.

    På nettsiden: Det brukeren fyller ut i «Registrer ressurs» havner her. Det vises igjen i
    ressursoversikten («Ressurser» i menyen), på dashbordet og som markør på kartet.
*/

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Representerer en ressurs registrert av en ressursleverandør i Beredskapsportalen.
///
/// Ressursen inneholder informasjon om type, kapasitet, tilgjengelighet, geografisk plassering og
/// eierskap.
///
/// Hver property blir en kolonne i tabellen Resources. Attributtene ([Required], [StringLength])
/// blir regler i databasen.
/// </summary>
public class Resource
{
    #region Identifikasjon

    /// <summary>Unik identifikator for ressursen.</summary>
    public int Id { get; set; }

    #endregion

    #region Ressursinformasjon

    /// <summary>
    /// Kategorien (Transport, Drone, Aggregat ...) er en fast liste (enum). Da kan matchingen
    /// sammenligne type mot type i stedet for fritekst.
    /// På nettsiden: nedtrekkslisten «Type» i skjemaet og ikonet ved hver ressurs.
    /// </summary>
    [Required]
    public ResourceType ResourceType { get; set; }
        = ResourceType.Other;

    /// <summary>Navnet på ressursen.</summary>
    [Required]
    [StringLength(100)]
    public string ResourceName { get; set; } = string.Empty;

    /// <summary>Beskrivelse av ressursens egenskaper og bruksområder.</summary>
    [Required]
    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    /// <summary>
    /// Antall enheter som er registrert.
    ///
    /// [Range] krever at tallet er minst 1.
    /// </summary>
    [Range(1, int.MaxValue)]
    public int Quantity { get; set; } = 1;

    /// <summary>Ressursens kapasitet, beskrevet ut fra ressurstype.</summary>
    [StringLength(200)]
    public string? Capacity { get; set; }

    /// <summary>
    /// Teksten for perioden, for eksempel «6 måneder; til 2027-05-30» (se
    /// Services/ResourceAvailability.cs).
    /// </summary>
    [StringLength(200)]
    public string? Availability { get; set; }

    #endregion

    #region Geografisk plassering

    /// <summary>Ressursens registrerte adresse.</summary>
    [StringLength(200)]
    public string? Address { get; set; }

    /// <summary>
    /// Plasseringen fra kartet i skjemaet (breddegrad/lengdegrad).
    /// På nettsiden: brukes til markøren på kartene og til å regne ut avstand til behov.
    /// </summary>
    public double Latitude { get; set; }

    /// <summary>
    /// Geografisk lengdegrad for ressursen.
    ///
    /// Eksisterende databasefelt beholdes for kompatibilitet med EF Core, kartvisninger og
    /// matching.
    /// </summary>
    public double Longitude { get; set; }

    /// <summary>
    /// [NotMapped] betyr at dette ikke er en kolonne i databasen, bare en hjelpeegenskap i koden.
    ///
    /// Ressursens geografiske posisjon som Coordinate.
    ///
    /// Egenskapen bruker de eksisterende koordinatfeltene og oppretter ingen ekstra
    /// databasekolonner.
    ///
    /// Bruk de kartlagte koordinatfeltene i EF Core-spørringer inntil datamodellen støtter
    /// geografiske databasetyper.
    /// </summary>
    [NotMapped]
    public Coordinate Position
    {
        get => new Coordinate(Latitude, Longitude);

        set
        {
            Latitude = value.Latitude;
            Longitude = value.Longitude;
        }
    }

    #endregion

    #region Kontaktinformasjon

    /// <summary>
    /// E-postadressen til ressursens kontaktperson.
    ///
    /// [EmailAddress] sjekker at teksten ser ut som en e-postadresse.
    /// </summary>
    [EmailAddress]
    [StringLength(150)]
    public string? ContactEmail { get; set; }

    /// <summary>Landskoden til kontaktpersonens telefonnummer.</summary>
    [StringLength(5)]
    public string? ContactPhoneCountryCode { get; set; }

    /// <summary>Kontaktpersonens telefonnummer uten landskode.</summary>
    [StringLength(20)]
    public string? ContactPhoneNumber { get; set; }

    #endregion

    #region Eierskap

    /// <summary>
    /// Hvem som eier ressursen. Brukes til at en frivillig bare ser og kan endre sine egne
    /// ressurser.
    /// </summary>
    [StringLength(255)]
    public string? OwnerUserId { get; set; }

    /// <summary>
    /// Navigasjon til Identity-brukeren som eier ressursen.
    ///
    /// Fremmednøkkel til eieren i AspNetUsers. Owner fylles inn med Include(r =&gt; r.Owner).
    /// </summary>
    [ForeignKey(nameof(OwnerUserId))]
    public ApplicationUser? Owner { get; set; }

    /// <summary>
    /// E-postadressen som ble registrert som ressurseier.
    ///
    /// Beholdes av hensyn til eldre data og historikk. Permanent eierskap skal kontrolleres gjennom
    /// OwnerUserId.
    /// </summary>
    [Required]
    [StringLength(150)]
    public string OwnerEmail { get; set; } = string.Empty;

    #endregion

    #region Metadata og status

    /// <summary>Tidspunktet ressursen ble registrert, angitt i UTC.</summary>
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    /// <summary>
    /// Tilgjengelig, Opptatt eller Utilgjengelig.
    /// På nettsiden: den fargede statusmerkelappen. Bare tilgjengelige ressurser foreslås i
    /// matchingen.
    /// </summary>
    public ResourceStatus Status { get; set; }
        = ResourceStatus.Available;

    #endregion
}

/// <summary>
/// Om en ressurs kan forespørres.
/// Bare første verdi har et tall (= 0) for å vise at den er standardverdien med vilje.
/// De neste får 1, 2, 3 … automatisk i den rekkefølgen de står. Verdiene lagres som tall i
/// databasen, så nye verdier legges alltid til nederst, og rekkefølgen endres aldri.
/// </summary>
public enum ResourceStatus
{
    /// <summary>Ressursen er tilgjengelig. Standardverdien.</summary>
    [Display(Name = "Tilgjengelig")]
    Available = 0,

    /// <summary>Ressursen er opptatt av en tildeling.</summary>
    [Display(Name = "Opptatt")]
    Busy,

    /// <summary>Ressursen er ikke tilgjengelig.</summary>
    [Display(Name = "Utilgjengelig")]
    Unavailable
}
