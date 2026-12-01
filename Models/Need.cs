/*
    Need.cs – et behov

    Hva filen gjør: Beskriver et behov en offentlig aktør har registrert, for eksempel "3
    aggregater i Vennesla, akutt". Ligner Resource med vilje (type, antall, plassering), slik at
    et behov kan sammenlignes med ressurser av samme type i nærheten.

    På nettsiden: Det som fylles ut i «Registrer behov», og som vises i behovsoversikten
    («Behov» i menyen) og på Koordinering.
*/

using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace FirstWebAppInDocker.Models;

/// <summary>
/// Representerer et behov registrert av en offentlig aktør. Behovet kan matches med tilgjengelige
/// ressurser basert på ressurstype, plassering og andre kriterier.
///
/// Eierskap håndteres gjennom ASP.NET Core Identity. Eldre behov kan fremdeles være knyttet til
/// e-postadresse.
///
/// Hver property under blir en kolonne i tabellen Needs i MariaDB. EF Core lager tabellen ut fra
/// klassen (se Migrations/).
/// </summary>
public class Need
{
    #region Identifikasjon

    /// <summary>Unik ID for behovet. Databasen velger tallet.</summary>
    public int Id { get; init; }

    #endregion

    #region Behovsinformasjon

    /// <summary>Ressurstypen som kreves for å dekke behovet.</summary>
    public ResourceType ResourceType { get; set; }
        = ResourceType.Other;

    /// <summary>
    /// Akutt eller Planlagt. På nettsiden vises akutte behov først og med rød merkelapp.
    /// </summary>
    public NeedPriority Priority { get; set; }
        = NeedPriority.Acute;

    /// <summary>Antall ressurser som etterspørres, for eksempel 3 aggregater.</summary>
    public int Quantity { get; set; } = 1;

    /// <summary>Beskrivelse av behovet og hva ressursen skal brukes til.</summary>
    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    #endregion

    #region Geografisk plassering

    /// <summary>
    /// Geografisk breddegrad for behovet.
    ///
    /// Beholdes som databasefelt for kompatibilitet med eksisterende migrasjoner og EF
    /// Core-spørringer.
    /// </summary>
    public double Latitude { get; set; }

    /// <summary>
    /// Geografisk lengdegrad for behovet.
    ///
    /// Beholdes som databasefelt for kompatibilitet med eksisterende migrasjoner og EF
    /// Core-spørringer.
    /// </summary>
    public double Longitude { get; set; }

    /// <summary>
    /// Samlet geografisk posisjon representert som Coordinate.
    ///
    /// Egenskapen er ikke kartlagt til en egen databasekolonne. Den leser og oppdaterer de
    /// eksisterende koordinatfeltene.
    ///
    /// Bruk Latitude og Longitude i databaseoversatte LINQ-spørringer inntil geografisk
    /// databasemapping er implementert.
    ///
    /// [NotMapped]: ikke en kolonne i databasen, bare en hjelpeproperty i koden.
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

    #region Frist og kontaktinformasjon

    /// <summary>
    /// Datoen behovet senest bør være dekket.
    /// Null betyr at ingen frist er registrert.
    /// </summary>
    public DateTime? Deadline { get; set; }

    /// <summary>Navnet på kontaktpersonen for behovet.</summary>
    [StringLength(100)]
    public string? ContactName { get; set; }

    /// <summary>Telefonnummeret til kontaktpersonen.</summary>
    [StringLength(30)]
    public string? ContactPhone { get; set; }

    #endregion

    #region Eierskap

    /// <summary>
    /// Hvilken offentlig aktør som eier behovet. Bare eieren (eller admin) kan endre eller slette
    /// det.
    /// </summary>
    public string? OwnerUserId { get; set; }

    /// <summary>Navigasjon til Identity-brukeren som eier behovet.</summary>
    [ForeignKey(nameof(OwnerUserId))]
    public ApplicationUser? OwnerUser { get; set; }

    /// <summary>
    /// E-postadressen som ble registrert som behovets eier.
    ///
    /// Beholdes for bakoverkompatibilitet med eldre behov. Nye eierskapskontroller skal bruke
    /// OwnerUserId.
    /// </summary>
    [StringLength(150)]
    public string OwnerEmail { get; init; } = string.Empty;

    #endregion

    #region Metadata og status

    /// <summary>Tidspunktet behovet ble registrert, angitt i UTC.</summary>
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    /// <summary>
    /// Gangen i et behov: Ny → Vurderes → Tildelt → Løst. Vises som kolonnene på
    /// Koordinering-siden.
    /// </summary>
    public NeedStatus Status { get; set; } = NeedStatus.New;

    #endregion
}

/// <summary>
/// Hvor raskt et behov må dekkes. [Display(Name = ...)] gir norske navn på nettsiden, mens
/// koden bruker engelske navn.
/// Bare første verdi har et tall (= 0) for å vise at den er standardverdien med vilje.
/// De neste får 1, 2, 3 … automatisk i den rekkefølgen de står. Verdiene lagres som tall i
/// databasen, så nye verdier legges alltid til nederst, og rekkefølgen endres aldri.
/// </summary>
public enum NeedPriority
{
    /// <summary>Behov som krever rask oppfølging. Standardverdien.</summary>
    [Display(Name = "Akutt")]
    Acute = 0,

    /// <summary>Behov som kan planlegges på forhånd.</summary>
    [Display(Name = "Planlagt")]
    Planned
}

/// <summary>
/// Statusflyten for et registrert behov: Ny → Vurderes → Tildelt → Løst.
/// Bare første verdi har et tall (= 0) for å vise at den er standardverdien med vilje.
/// De neste får 1, 2, 3 … automatisk i den rekkefølgen de står. Verdiene lagres som tall i
/// databasen, så nye verdier legges alltid til nederst, og rekkefølgen endres aldri.
/// </summary>
public enum NeedStatus
{
    /// <summary>Behovet er opprettet. Standardverdien.</summary>
    [Display(Name = "Ny")]
    New = 0,

    /// <summary>Minst én ressurs er forespurt, og behovet vurderes.</summary>
    [Display(Name = "Vurderes")]
    UnderReview,

    /// <summary>En ressurs har bekreftet en tildeling.</summary>
    [Display(Name = "Tildelt")]
    Assigned,

    /// <summary>Behovet er ferdig behandlet og løst.</summary>
    [Display(Name = "Løst")]
    Resolved
}
