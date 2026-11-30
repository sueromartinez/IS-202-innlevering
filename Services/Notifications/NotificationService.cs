/*
    NotificationService.cs – sender varsler

    Hva filen gjør: Ett kall gjør tre ting: lagrer varselet i databasen (varselklokka), sender
    e-post, og sender SMS hvis brukeren har telefonnummer (SMS er foreløpig simulert).

    På nettsiden: Tallet på varselklokka, listen under «Varsler», og e-posten brukeren får.

    Oppgavekrav: 10, 19
*/

using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using Microsoft.EntityFrameworkCore;

namespace FirstWebAppInDocker.Services.Notifications;

/*
    Varsler en bruker på tre måter:
    1. Varsel i portalen (varselklokken) – fungerer alltid.
    2. E-post – via SMTP/Mailpit.
    3. SMS – simulert i prototypen.

    Feil ved e-post eller SMS stopper ikke resten av flyten;
    varselet i portalen er det som alltid lagres.
*/
public class NotificationService
{
    #region Felt og konstruktør

    private readonly ApplicationDbContext _context;

    private readonly IPortalEmailSender _emailSender;

    private readonly ISmsSender _smsSender;

    // Brukes til å lese App:BaseUrl, adressen til nettsiden som lenkene i e-posten skal peke på.
    private readonly IConfiguration _configuration;

    private readonly ILogger<NotificationService> _logger;

    public NotificationService(
        ApplicationDbContext context,
        IPortalEmailSender emailSender,
        ISmsSender smsSender,
        IConfiguration configuration,
        ILogger<NotificationService> logger)
    {
        _context = context;
        _emailSender = emailSender;
        _smsSender = smsSender;
        _configuration = configuration;
        _logger = logger;
    }

    #endregion

    #region Send varsel

    /*
        Lagrer et varsel og sender det på e-post (og SMS hvis
        telefonnummer er oppgitt).

        link: Relativ lenke i portalen, f.eks. "/Request".
        phoneNumber: Telefonnummer med landkode, eller null.
    */
    public async Task NotifyAsync(
        string userId,
        string title,
        string message,
        string? link = null,
        string? phoneNumber = null)
    {
        // Først lagres varselet i portalen. Det er den sikreste kanalen.
        _context.Notifications.Add(new Notification
        {
            // Hvem varselet er til. Varselklokka viser bare varslene til den innloggede brukeren.
            UserId = userId,
            // Tittel og melding klippes så de passer i kolonnene i databasen.
            Title = Truncate(title, 150),
            Message = Truncate(message, 500),
            // Lenken varselet åpner når man klikker på det, for eksempel /Request.
            Link = link,
            CreatedAt = DateTime.UtcNow
        });

        // Lagrer varselet. Fra nå av vises det i varselklokka i menyen.
        await _context.SaveChangesAsync();

        // Henter bare e-posten til mottakeren, ikke hele brukeren.
        string? email =
            await _context.Users
                .Where(user => user.Id == userId)
                .Select(user => user.Email)
                .FirstOrDefaultAsync();

        // Adressen til nettsiden. TrimEnd('/') fjerner en eventuell skråstrek på slutten.
        string baseUrl =
            (_configuration["App:BaseUrl"] ?? "http://localhost:8080")
                .TrimEnd('/');

        // Full lenke til e-posten, for eksempel http://localhost:8080/Request.
        string fullLink = link is null ? baseUrl : baseUrl + link;

        /*
            Er e-postserveren nede, skal ikke hele handlingen feile. Feilen logges, og varselet
            finnes uansett i portalen.
        */
        if (!string.IsNullOrWhiteSpace(email))
        {
            try
            {
                // Sender e-posten med tittel, melding og lenke.
                await _emailSender.SendAsync(
                    email,
                    $"Beredskapsportal: {title}",
                    $"{message}\n\nSe mer og svar her: {fullLink}\n\n"
                    + "Denne e-posten er sendt automatisk fra Beredskapsportalen.");
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Kunne ikke sende e-post til {Email}", email);
            }
        }

        // SMS sendes bare hvis et telefonnummer ble sendt med.
        if (!string.IsNullOrWhiteSpace(phoneNumber))
        {
            try
            {
                await _smsSender.SendAsync(
                    phoneNumber,
                    $"Beredskapsportal: {title}. Logg inn for å svare: {fullLink}");
            }
            catch (Exception exception)
            {
                _logger.LogWarning(exception, "Kunne ikke sende SMS");
            }
        }
    }

    #endregion

    #region Hjelpemetoder

    private static string Truncate(string value, int maxLength)
    {
        return value.Length <= maxLength
            ? value
            // Lang tekst klippes og får … på slutten, så man ser at den er forkortet.
            : value[..(maxLength - 1)] + "…";
    }

    #endregion
}
