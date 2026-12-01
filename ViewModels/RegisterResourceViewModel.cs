/*
    RegisterResourceViewModel.cs – skjemaet «Registrer ressurs»

    Hva filen gjør: Feltene i skjemaet, med regler som [Required] og [StringLength] og norske
    feilmeldinger. Validate() sjekker regler som gjelder flere felt samtidig (gyldig periode,
    adresselengde, koordinater).
    Hvorfor egen ViewModel: skjemaet har andre felt enn tabellen (adressen i tre deler, periode
    i måneder), og brukeren kan ikke sende inn felt som eieren.
*/

using System.ComponentModel.DataAnnotations;
using FirstWebAppInDocker.Models;

namespace FirstWebAppInDocker.ViewModels;

/*
    ViewModel for registrering av en ressurs.

    Inneholder kun data som brukeren selv
    skal kunne sende inn fra registreringsskjemaet.

    Eierskap som OwnerUserId og OwnerEmail
    settes på serversiden i ResourceController.
*/
public class RegisterResourceViewModel
    : IValidatableObject
{
    // --- Ressursinformasjon ---

    /*
        ? gjør at «Velg type» gir feilmeldingen fra [Required] i stedet for å bli første verdi i
        listen.
    */
    [Required(ErrorMessage = "Velg type ressurs.")]
    [Display(Name = "Ressurstype")]
    public ResourceType? ResourceType { get; set; }

    // Navnet må ha 3–100 tegn, så det blir forståelig i lister og på kartet.
    [Required(ErrorMessage = "Navn på ressursen er påkrevd.")]
    [StringLength(100, MinimumLength = 3,
        ErrorMessage = "Ressursnavnet må være mellom 3 og 100 tegn.")]
    [Display(Name = "Navn på ressurs")]
    public string ResourceName { get; set; }
        = string.Empty;

    // Beskrivelsen må ha 10–500 tegn, så den offentlige aktøren forstår hva ressursen er.
    [Required(ErrorMessage = "Beskrivelse er påkrevd.")]
    [StringLength(500, MinimumLength = 10,
        ErrorMessage = "Beskrivelsen må være mellom 10 og 500 tegn.")]
    [Display(Name = "Beskrivelse")]
    public string Description { get; set; }
        = string.Empty;

    // [Range] holder antallet mellom 1 og 100 000.
    [Range(1, 100000, ErrorMessage = "Antall må være minst 1.")]
    [Display(Name = "Antall")]
    public int Quantity { get; set; }
        = 1;

    [StringLength(200, ErrorMessage = "Kapasitet kan maksimalt være 200 tegn.")]
    [Display(Name = "Kapasitet")]
    public string? Capacity { get; set; }

    [StringLength(200, ErrorMessage = "Tilgjengelighet kan maksimalt være 200 tegn.")]
    [Display(Name = "Tilgjengelighet")]
    public string? Availability { get; set; }

    // Perioden må være ett av de eksisterende valgene og valideres også på serveren.
    [Required(ErrorMessage = "Velg hvor lenge ressursen skal være tilgjengelig.")]
    [Display(Name = "Hvor lenge skal ressursen være tilgjengelig?")]
    public int? AvailabilityMonths { get; set; }

    // --- Plassering ---

    [StringLength(200, ErrorMessage = "Adresse kan maksimalt være 200 tegn.")]
    [Display(Name = "Adresse / område")]
    public string? Address { get; set; }

    // Tre skjemafelt samles i det eksisterende adressefeltet ved lagring.
    [StringLength(200)]
    [Display(Name = "Adresse")]
    public string? StreetAddress { get; set; }

    [StringLength(100)]
    [Display(Name = "Postnummer og poststed")]
    public string? PostalLocation { get; set; }

    [StringLength(100)]
    [Display(Name = "Kommune")]
    public string? Municipality { get; set; }

    /*
        Setter sammen gate, postnummer og kommune til én tekst, for eksempel «Storgata 1, 4876
        Grimstad – Grimstad kommune». ResourceController lagrer den i Address.
    */
    public string? CombinedAddress()
    {
        // Ingen av de tre feltene er brukt: bruk det gamle adressefeltet.
        if (StreetAddress is null && PostalLocation is null && Municipality is null) return Address?.Trim();

        // Gate og postnummer med komma mellom. Tomme deler hoppes over.
        var streetAndPost = string.Join(", ", new[] { StreetAddress?.Trim(), PostalLocation?.Trim() }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
        return string.Join(" – ", new[] { streetAndPost,
            string.IsNullOrWhiteSpace(Municipality) ? null : $"{Municipality.Trim()} kommune" }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
    }

    /*
        Breddegrad valgt i Leaflet-kartet.

        Skjult felt som JavaScript fyller når brukeren klikker i kartet eller velger en adresse.
    */
    [Range(-90, 90, ErrorMessage = "Breddegrad må være mellom -90 og 90.")]
    public double Latitude { get; set; }

    // Lengdegrad valgt i Leaflet-kartet.
    [Range(-180, 180, ErrorMessage = "Lengdegrad må være mellom -180 og 180.")]
    public double Longitude { get; set; }

    // --- Kontaktinformasjon ---

    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse.")]
    [StringLength(150, ErrorMessage = "E-postadressen kan maksimalt være 150 tegn.")]
    [Display(Name = "Kontakt-e-post")]
    public string? ContactEmail { get; set; }

    [StringLength(5, ErrorMessage = "Landkoden kan maksimalt være 5 tegn.")]
    [Display(Name = "Landkode")]
    public string? ContactPhoneCountryCode { get; set; }
        = "+47";

    [StringLength(20, ErrorMessage = "Telefonnummeret kan maksimalt være 20 tegn.")]
    [Phone(ErrorMessage = "Skriv inn et gyldig telefonnummer.")]
    [Display(Name = "Telefonnummer")]
    public string? ContactPhoneNumber { get; set; }

    // --- Custom validation ---

    /*
        Utfører validering som avhenger av flere felt,
        blant annet kartplassering og telefonnummer.
    */
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        /*
            [StringLength] teller også mellomrom. Her sjekkes lengden etter at mellomrom før og
            etter teksten er fjernet, slik den faktisk lagres.
        */
        if (!string.IsNullOrWhiteSpace(ResourceName) && ResourceName.Trim().Length < 3)
        {
            yield return new ValidationResult(
                "Ressursnavnet må inneholde minst 3 tegn.",
                new[] { nameof(ResourceName) });
        }

        if (!string.IsNullOrWhiteSpace(Description) && Description.Trim().Length < 10)
        {
            yield return new ValidationResult(
                "Beskrivelsen må inneholde minst 10 tegn.",
                new[] { nameof(Description) });
        }

        // Perioden må være et av valgene i nedtrekkslisten.
        if (AvailabilityMonths.HasValue
            && !FirstWebAppInDocker.Services.ResourceAvailability.Periods.ContainsKey(AvailabilityMonths.Value))
        {
            yield return new ValidationResult("Velg en gyldig periode.", new[] { nameof(AvailabilityMonths) });
        }

        // Den samlede adressen må passe i kolonnen i databasen (200 tegn).
        if (CombinedAddress()?.Length > 200)
        {
            yield return new ValidationResult("Samlet adresse kan maksimalt være 200 tegn.", new[] { nameof(StreetAddress) });
        }
        // --- Kartposisjon ---

        if (
            // IsFinite er false for «ikke et tall» og uendelig. || betyr «eller»: én feil er nok.
            !double.IsFinite(Latitude)
            ||
            !double.IsFinite(Longitude)
            ||
            Latitude < -90
            ||
            Latitude > 90
            ||
            Longitude < -180
            ||
            Longitude > 180)
        {
            yield return new ValidationResult(
                "Velg en gyldig plassering i kartet.",
                new[]
                {
                    nameof(Latitude),
                    nameof(Longitude)
                });
        }

        /*
            0,0 brukes som standardverdi dersom
            brukeren ikke har klikket i kartet.

            Et punkt på 0,0 er teknisk gyldig geografisk,
            men er ikke en realistisk norsk ressursplassering
            i denne applikasjonen.
        */
        if (Latitude == 0 && Longitude == 0)
        {
            yield return new ValidationResult(
                "Velg plassering for ressursen i kartet.",
                new[]
                {
                    nameof(Latitude),
                    nameof(Longitude)
                });
        }

        // --- Telefonnummer ---

        if (string.IsNullOrWhiteSpace(ContactPhoneNumber))
        {
            yield break;
        }

        // Plukker ut bare sifrene, så «123 45 678» blir «12345678» før lengden sjekkes.
        string phoneNumber = new string(ContactPhoneNumber.Where(char.IsDigit).ToArray());

        switch (ContactPhoneCountryCode)
        {
            case "+47":

                if (phoneNumber.Length != 8)
                {
                    yield return new ValidationResult(
                        "Norske telefonnummer må inneholde 8 sifre.",
                        new[]
                        {
                            nameof(ContactPhoneNumber)
                        });
                }

                break;

            case "+45":

                if (phoneNumber.Length != 8)
                {
                    yield return new ValidationResult(
                        "Danske telefonnummer må inneholde 8 sifre.",
                        new[]
                        {
                            nameof(ContactPhoneNumber)
                        });
                }

                break;

            case "+46":

                if (phoneNumber.Length < 7 || phoneNumber.Length > 10)
                {
                    yield return new ValidationResult(
                        "Svenske telefonnummer må inneholde mellom 7 og 10 sifre.",
                        new[]
                        {
                            nameof(ContactPhoneNumber)
                        });
                }

                break;

            // Alle andre landkoder er ugyldige.
            default:

                yield return new ValidationResult(
                    "Ugyldig landskode.",
                    new[]
                    {
                        nameof(ContactPhoneCountryCode)
                    });

                break;
        }
    }
}
