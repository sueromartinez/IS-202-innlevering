/*
    ErrorViewModel.cs – feilsiden

    Hva filen gjør: Standardfil fra ASP.NET-malen, brukt av feilsiden. Trenger ikke forklares.
*/

namespace FirstWebAppInDocker.Models;

// Modell for visning av feilinformasjon.
public class ErrorViewModel
{
    // ID-en til forespørselen som feilet. Vises på feilsiden, så feilen kan finnes i loggen.
    public string? RequestId { get; set; }

    /*
        Begrep: => her betyr en property som regnes ut hver gang den leses. true bare hvis det
        finnes en ID å vise.
    */
    public bool ShowRequestId => !string.IsNullOrEmpty(RequestId);
}
