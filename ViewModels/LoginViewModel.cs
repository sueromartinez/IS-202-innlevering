/*
    LoginViewModel.cs – innloggingsskjemaet

    Hva filen gjør: E-post, passord og «Husk meg».
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.ViewModels;

/// <summary>Representerer data som brukes ved innlogging.</summary>
public class LoginViewModel
{
    /// <summary>
    /// [Required] gir feilmeldingen hvis feltet er tomt. [EmailAddress] sjekker formatet. [Display]
    /// er teksten på etiketten over feltet.
    /// </summary>
    [Required(ErrorMessage = "E-post er påkrevd")]
    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse")]
    [Display(Name = "E-post")]
    public string Email { get; init; } = string.Empty;

    /// <summary>
    /// DataType.Password gjør at feltet vises med prikker i stedet for bokstaver.
    /// </summary>
    [Required(ErrorMessage = "Passord er påkrevd")]
    [DataType(DataType.Password)]
    [Display(Name = "Passord")]
    public string Password { get; init; } = string.Empty;

    // --- Husk meg ---

    /// <summary>
    /// Angir om brukeren ønsker å forbli
    /// innlogget etter at nettleseren lukkes.
    /// </summary>
    [Display(Name = "Husk meg")]
    public bool RememberMe { get; set; } = false;
}
