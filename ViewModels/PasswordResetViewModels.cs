/*
    PasswordResetViewModels.cs

    Hva filen gjør: Skjemaene for glemt og nytt passord.
*/

using System.ComponentModel.DataAnnotations;

namespace FirstWebAppInDocker.ViewModels;

// --- Glemt passord ---

/// <summary>Skjemaet «Glemt passord»: bare e-post.</summary>
public class ForgotPasswordViewModel
{
    /// <summary>254 tegn er den lengste lovlige e-postadressen.</summary>
    [Required(ErrorMessage = "E-post er påkrevd.")]
    [EmailAddress(ErrorMessage = "Skriv inn en gyldig e-postadresse.")]
    [MaxLength(254)]
    [Display(Name = "E-post")]
    public string Email { get; set; } = string.Empty;
}

// --- Tilbakestill passord ---

/// <summary>Skjemaet man kommer til fra lenken i e-posten.</summary>
public class ResetPasswordViewModel
{
    /// <summary>UserId og Code kommer fra lenken og ligger i skjulte felt i skjemaet.</summary>
    [Required]
    public string UserId { get; set; } = string.Empty;

    [Required]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Nytt passord er påkrevd.")]
    [StringLength(200, MinimumLength = 8, ErrorMessage = "Passordet må inneholde minst 8 tegn.")]
    [DataType(DataType.Password)]
    [Display(Name = "Nytt passord")]
    public string NewPassword { get; set; } = string.Empty;

    /// <summary>Det nye passordet må skrives to ganger likt.</summary>
    [Required(ErrorMessage = "Bekreft passordet.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Passordene må være like.")]
    [Display(Name = "Bekreft nytt passord")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
