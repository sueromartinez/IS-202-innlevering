/*
    RegisterViewModel.cs – registreringsskjemaet

    Hva filen gjør: Navn, e-post, telefon og passord to ganger. RegularExpression sjekker
    telefonnummeret, Compare sjekker at passordene er like.

    Oppgavekrav: 8, 18
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.ViewModels;

/*
    Data som brukes når en ny ressursleverandør
    registrerer bruker i Beredskapsportalen.

    Feltene i registreringsskjemaet på forsiden. Reglene sjekkes både i nettleseren og på serveren
    (ModelState i AccountController.Register).
*/
public class RegisterViewModel
{
    // --- Navn ---

    [Required(ErrorMessage = "Navn er påkrevd.")]
    [StringLength(100, ErrorMessage = "Navnet kan maksimalt være 100 tegn.")]
    public string Name { get; set; } = string.Empty;

    // --- E-post ---

    [Required(ErrorMessage = "E-post er påkrevd.")]
    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse.")]
    public string Email { get; set; } = string.Empty;

    // --- Landskode ---

    /*
        Begrep: [RegularExpression] sjekker teksten mot et mønster. Her må det være +47, +46 eller
        +45.
    */
    [Required(ErrorMessage = "Velg landskode.")]
    [RegularExpression(@"^\+(47|46|45)$", ErrorMessage = "Velg en gyldig landskode.")]
    [Display(Name = "Landskode")]
    public string PhoneCountryCode { get; set; } = "+47";

    // --- Telefonnummer ---

    /*
        Telefonnummer er valgfritt.
        Brukeren kan skrive nummeret
        med eller uten mellomrom.
    */

    [Display(Name = "Telefonnummer")]
    [StringLength(20, ErrorMessage = "Telefonnummeret er for langt.")]
    [RegularExpression(
        // Mønsteret betyr: 5–20 tegn, bare sifre og mellomrom.
        @"^[0-9 ]{5,20}$",
        ErrorMessage =
            "Telefonnummeret må inneholde " +
            "5–20 tegn og bare tall eller mellomrom.")]
    [DataType(DataType.PhoneNumber)]
    public string? PhoneNumber { get; set; }

    // --- Passord ---

    /*
        Minst 8 tegn her. Identity krever i tillegg stor og liten bokstav, tall og spesialtegn (se
        Program.cs).
    */
    [Required(ErrorMessage = "Passord er påkrevd.")]
    [DataType(DataType.Password)]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Passordet må være minst 8 tegn.")]
    public string Password { get; set; } = string.Empty;

    // --- Bekreft passord ---

    // [Compare] sjekker at dette feltet er likt Password.
    [Required(ErrorMessage = "Bekreft passordet.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Passordene er ikke like.")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
