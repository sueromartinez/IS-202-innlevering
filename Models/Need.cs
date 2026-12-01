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

/*
    Representerer et behov registrert av en offentlig aktør.
    Behovet kan matches med tilgjengelige ressurser basert
    på ressurstype, plassering og andre kriterier.

    Eierskap håndteres gjennom ASP.NET Core Identity.
    Eldre behov kan fremdeles være knyttet til e-postadresse.

    Hver property under blir en kolonne i tabellen Needs i MariaDB. EF Core lager tabellen ut fra
    klassen (se Migrations/).
*/
public class Need
{
    #region Identifikasjon

    /*
        Unik ID for behovet. init betyr at den bare kan settes når objektet lages. Databasen velger
        tallet.
    */
    public int Id { get; init; }

    #endregion

    #region Behovsinformasjon

    // Ressurstypen som kreves for å dekke behovet.
    public ResourceType ResourceType { get; set; }
        = ResourceType.Other;

    // Akutt eller Planlagt. På nettsiden vises akutte behov først og med rød merkelapp.
    public NeedPriority Priority { get; set; }
        = NeedPriority.Acute;

    // Antall ressurser som etterspørres, for eksempel 3 aggregater.
    public int Quantity { get; set; } = 1;

    // Beskrivelse av behovet og hva ressursen skal brukes til.
    [StringLength(500)]
    public string Description { get; set; } = string.Empty;

    #endregion

    #region Geografisk plassering

    /*
        Geografisk breddegrad for behovet.

        Beholdes som databasefelt for kompatibilitet med
        eksisterende migrasjoner og EF Core-spørringer.
    */
    public double Latitude { get; set; }

    /*
        Geografisk lengdegrad for behovet.

        Beholdes som databasefelt for kompatibilitet med
        eksisterende migrasjoner og EF Core-spørringer.
    */
    public double Longitude { get; set; }

    /*
        Samlet geografisk posisjon representert som Coordinate.

        Egenskapen er ikke kartlagt til en egen databasekolonne.
        Den leser og oppdaterer de eksisterende koordinatfeltene.

        Bruk Latitude og Longitude i databaseoversatte
        LINQ-spørringer inntil geografisk databasemapping
        er implementert.

        [NotMapped]: ikke en kolonne i databasen, bare en hjelpeproperty i koden.
    */
    [NotMapped]
    public Coordinate Position
    {
        // Når noen leser Position, lages en Coordinate av de to kolonnene.
        get => new Coordinate(Latitude, Longitude);

        // Når noen setter Position, fordeles verdien på de to kolonnene.
        set
        {
            Latitude = value.Latitude;
            Longitude = value.Longitude;
        }
    }

    #endregion

    #region Frist og kontaktinformasjon

    /*
        Datoen behovet senest bør være dekket.
        Null betyr at ingen frist er registrert.

        DateTime? med spørsmålstegn betyr at verdien kan være null (ingen frist).
    */
    public DateTime? Deadline { get; set; }

    // Navnet på kontaktpersonen for behovet.
    [StringLength(100)]
    public string? ContactName { get; set; }

    // Telefonnummeret til kontaktpersonen.
    [StringLength(30)]
    public string? ContactPhone { get; set; }

    #endregion

    #region Eierskap

    /*
        Hvilken offentlig aktør som eier behovet. Bare eieren (eller admin) kan endre eller
        slette det.
    */
    public string? OwnerUserId { get; set; }

    /*
        Navigasjon til Identity-brukeren som eier behovet.

        Begrep: en fremmednøkkel (foreign key) kobler en rad til en rad i en annen tabell, her til
        brukeren i AspNetUsers.
    */
    [ForeignKey(nameof(OwnerUserId))]
    public ApplicationUser? OwnerUser { get; set; }

    /*
        E-postadressen som ble registrert som behovets eier.

        Beholdes for bakoverkompatibilitet med eldre behov.
        Nye eierskapskontroller skal bruke OwnerUserId.
    */
    [StringLength(150)]
    public string OwnerEmail { get; init; } = string.Empty;

    #endregion

    #region Metadata og status

    // Tidspunktet behovet ble registrert, angitt i UTC.
    public DateTime CreatedAt { get; init; } = DateTime.UtcNow;

    // Gangen i et behov: Ny → Vurderes → Tildelt → Løst. Vises som kolonnene på Koordinering-siden.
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
    // Behov som krever rask oppfølging. Standardverdien.
    [Display(Name = "Akutt")]
    Acute = 0,

    // Behov som kan planlegges på forhånd.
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
    // Behovet er opprettet. Standardverdien.
    [Display(Name = "Ny")]
    New = 0,

    // Minst én ressurs er forespurt, og behovet vurderes.
    [Display(Name = "Vurderes")]
    UnderReview,

    // En ressurs har bekreftet en tildeling.
    [Display(Name = "Tildelt")]
    Assigned,

    // Behovet er ferdig behandlet og løst.
    [Display(Name = "Løst")]
    Resolved
}
