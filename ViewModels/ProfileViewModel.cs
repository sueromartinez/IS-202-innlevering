/*
    ProfileViewModel.cs – profilskjemaet

    Hva filen gjør: Feltene på «Profil», med egen Validate().

    Oppgavekrav: 18
*/

using System.ComponentModel.DataAnnotations;
using System.Text.RegularExpressions;

namespace FirstWebAppInDocker.ViewModels;

/*
    Representerer informasjonen som
    vises og redigeres på profilsiden.

    Validerer navn, e-post og telefonnummer.
*/
public class ProfileViewModel : IValidatableObject
{
    /*
        Begrep: IValidatableObject lar oss skrive egne regler i metoden Validate nederst. ASP.NET
        kjører den automatisk sammen med attributtene.
    */
    // --- Navn ---

    [Required(ErrorMessage = "Navn er påkrevd")]
    [StringLength(100, ErrorMessage = "Navnet kan maks være 100 tegn")]
    [Display(Name = "Navn")]
    public string Name { get; set; } = string.Empty;

    // --- E-post ---

    [Required(ErrorMessage = "E-post er påkrevd")]
    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse")]
    [StringLength(150, ErrorMessage = "E-postadressen er for lang")]
    [Display(Name = "E-post")]
    public string Email { get; set; } = string.Empty;

    // --- Telefon ---

    [Required(ErrorMessage = "Landskode er påkrevd")]
    [StringLength(5)]
    [Display(Name = "Landskode")]
    public string PhoneCountryCode { get; set; } = "+47";

    [StringLength(20, ErrorMessage = "Telefonnummeret er for langt")]
    [Display(Name = "Telefonnummer")]
    public string? PhoneNumber { get; set; }

    // --- Visningsdata ---

    // Disse feltene vises bare på siden. De sendes ikke inn med skjemaet.
    public DateTime CreatedAt { get; set; }

    public bool TwoFactorEnabled { get; set; }

    public string Role { get; set; } = string.Empty;

    // --- Validering av telefonnummer ---

    // Egne regler for telefonnummeret, som er for kompliserte for attributter.
    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (PhoneCountryCode != "+47" && PhoneCountryCode != "+45" && PhoneCountryCode != "+46")
        {
            /*
                Begrep: yield return gir én feil om gangen tilbake. Feilen vises ved feltet som står
                i listen (nameof(PhoneCountryCode)).
            */
            yield return new ValidationResult(
                "Velg en gyldig landskode.",
                new[] { nameof(PhoneCountryCode) });

            // yield break avslutter metoden. Ingen flere sjekker trengs.
            yield break;
        }

        // Telefonnummer er valgfritt.

        if (string.IsNullOrWhiteSpace(PhoneNumber))
        {
            yield break;
        }

        // Kun sifre, mellomrom og bindestreker.

        if (!Regex.IsMatch(PhoneNumber, @"^[0-9\s-]+$"))
        {
            yield return new ValidationResult(
                "Telefonnummeret kan bare inneholde sifre, mellomrom og bindestrek.",
                new[] { nameof(PhoneNumber) });

            yield break;
        }

        /*
            Fjern mellomrom og bindestreker
            før vi kontrollerer lengden.
        */

        string normalizedPhoneNumber = Regex.Replace(PhoneNumber, @"[\s-]", "");

        // Ulike regler for lengde, avhengig av land.
        switch (PhoneCountryCode)
        {
            case "+47":

                if (normalizedPhoneNumber.Length != 8)
                {
                    yield return new ValidationResult(
                        "Norske telefonnumre må inneholde nøyaktig 8 sifre.",
                        new[] { nameof(PhoneNumber) });
                }

                break;

            case "+45":

                if (normalizedPhoneNumber.Length != 8)
                {
                    yield return new ValidationResult(
                        "Danske telefonnumre må inneholde nøyaktig 8 sifre.",
                        new[] { nameof(PhoneNumber) });
                }

                break;

            case "+46":

                if (normalizedPhoneNumber.Length < 7 || normalizedPhoneNumber.Length > 10)
                {
                    yield return new ValidationResult(
                        "Svenske telefonnumre må inneholde mellom 7 og 10 sifre.",
                        new[] { nameof(PhoneNumber) });
                }

                break;
        }
    }
}
