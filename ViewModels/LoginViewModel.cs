/*
    LoginViewModel.cs – innloggingsskjemaet

    Hva filen gjør: E-post, passord og «Husk meg».

    Oppgavekrav: 9, 18
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.ViewModels;

/*
    Representerer data som brukes ved innlogging.

    Begrep: en ViewModel er det et skjema sender inn. ASP.NET fyller feltene automatisk fra skjemaet
    (model binding), og attributtene under er reglene som sjekkes. Brukt i AccountController.Login.
*/
public class LoginViewModel
{
    /*
        [Required] gir feilmeldingen hvis feltet er tomt. [EmailAddress] sjekker formatet. [Display]
        er teksten på etiketten over feltet.
    */
    [Required(ErrorMessage = "E-post er påkrevd")]
    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse")]
    [Display(Name = "E-post")]
    public string Email { get; init; } = string.Empty;

    // DataType.Password gjør at feltet vises med prikker i stedet for bokstaver.
    [Required(ErrorMessage = "Passord er påkrevd")]
    [DataType(DataType.Password)]
    [Display(Name = "Passord")]
    public string Password { get; init; } = string.Empty;

    // --- Husk meg ---

    /*
        Angir om brukeren ønsker å forbli
        innlogget etter at nettleseren lukkes.
    */
    [Display(Name = "Husk meg")]
    public bool RememberMe { get; set; } = false;
}
