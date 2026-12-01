/*
    ErrorViewModel.cs – feilsiden

    Hva filen gjør: Standardfil fra ASP.NET-malen, brukt av feilsiden. Trenger ikke forklares.
*/

namespace FirstWebAppInDocker.Models;

/// <summary>Modell for visning av feilinformasjon.</summary>
public class ErrorViewModel
{
    /// <summary>
    /// ID-en til forespørselen som feilet. Vises på feilsiden, så feilen kan finnes i loggen.
    /// </summary>
    public string? RequestId { get; set; }

    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}
