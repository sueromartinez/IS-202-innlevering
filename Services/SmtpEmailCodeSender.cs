/*
    SmtpEmailCodeSender.cs – e-postene i innloggingen

    Hva filen gjør: Sender den 6-sifrede tofaktorkoden, bekreftelseslenken etter registrering og
    lenken for nytt passord. Sjekker at lenkene er gyldige http/https-adresser før de sendes.

    På nettsiden: E-postene brukeren får når hen registrerer seg, logger inn med tofaktor eller
    har glemt passordet.

    Oppgavekrav: 8, 14
*/

using System.Net;
using System.Net.Mail;
using System.Text.RegularExpressions;

namespace FirstWebAppInDocker.Services;

// --- Grensesnitt for e-postutsending ---

/*
    Begrep: et interface er en kontrakt som sier hvilke metoder som finnes, men ikke hvordan de
    virker. Controllerne bruker bare interfacet, så testene kan bytte inn en falsk e-posttjeneste.
*/
public interface IEmailCodeSender
{
    Task SendCodeAsync(string email, string code, CancellationToken cancellationToken = default);

    Task SendConfirmationAsync(
        string email,
        string confirmationUrl,
        CancellationToken cancellationToken = default);

    // NYTT: Tilbakestilling av passord.
    Task SendPasswordResetAsync(
        string email,
        string resetUrl,
        CancellationToken cancellationToken = default);
}

// --- SMTP e-posttjeneste ---

/*
    Den ekte e-posttjenesten. Begrep: SMTP er standarden for å sende e-post. Lokalt sendes alt til
    Mailpit. sealed betyr at ingen kan arve fra klassen.
*/
public sealed class SmtpEmailCodeSender : IEmailCodeSender
{
    #region Felt og konstruktør

    /*
        Begrep: IConfiguration leser innstillinger fra appsettings.json og miljøvariabler (satt i
        docker-compose.yml).
    */
    private readonly IConfiguration _configuration;

    public SmtpEmailCodeSender(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    #endregion

    #region Send e-post

    public async Task SendCodeAsync(
        string email,
        string code,
        CancellationToken cancellationToken = default)
    {
        // Begrep: Regex er et tekstmønster. ^[0-9]{6}$ betyr nøyaktig seks sifre, ingenting annet.
        if (!Regex.IsMatch(code, @"^[0-9]{6}$"))
        {
            throw new ArgumentException("Sikkerhetskoden må inneholde seks sifre.", nameof(code));
        }

        string subject = "Din sikkerhetskode - Beredskapsportalen";

        // Teksten i e-posten. \n\n gir en tom linje mellom avsnittene.
        string body =
            "Hei!\n\n" +
            "Du forsøker å logge inn på Beredskapsportalen.\n\n" +
            "Din sikkerhetskode er:\n\n" +
            code + "\n\n" +
            "Skriv inn koden på nettsiden for å " +
            "fullføre innloggingen.\n\n" +
            "Ikke del koden med andre.\n\n" +
            "Hvis du ikke forsøker å logge inn, " +
            "kan du ignorere denne meldingen.\n\n" +
            "Hilsen Beredskapsportalen";

        // Selve sendingen skjer i hjelpemetoden nederst.
        await SendEmailAsync(email, subject, body, cancellationToken);
    }

    public async Task SendConfirmationAsync(
        string email,
        string confirmationUrl,
        CancellationToken cancellationToken = default)
    {
        // Sjekker at lenken er en ekte http- eller https-adresse før den sendes.
        ValidateWebUrl(confirmationUrl, nameof(confirmationUrl));

        string subject = "Bekreft e-postadressen din - Beredskapsportalen";

        string body =
            "Hei!\n\n" +
            "Velkommen til Beredskapsportalen!\n\n" +
            "For å aktivere brukerkontoen din må du " +
            "bekrefte e-postadressen din.\n\n" +
            "Åpne denne lenken:\n\n" +
            confirmationUrl + "\n\n" +
            "Hvis du ikke har registrert en konto, " +
            "kan du ignorere denne e-posten.\n\n" +
            "Hilsen Beredskapsportalen";

        await SendEmailAsync(email, subject, body, cancellationToken);
    }

    public async Task SendPasswordResetAsync(
        string email,
        string resetUrl,
        CancellationToken cancellationToken = default)
    {
        // Samme sjekk for passordlenken.
        ValidateWebUrl(resetUrl, nameof(resetUrl));

        string subject = "Tilbakestill passordet ditt - Beredskapsportalen";

        string body =
            "Hei!\n\n" +
            "Vi har mottatt en forespørsel om å " +
            "tilbakestille passordet til kontoen din " +
            "på Beredskapsportalen.\n\n" +
            "For å opprette et nytt passord, " +
            "åpne følgende lenke:\n\n" +
            resetUrl + "\n\n" +
            "Lenken er personlig og kan bare brukes " +
            "så lenge sikkerhetstokenet er gyldig.\n\n" +
            "Hvis du ikke har bedt om å tilbakestille " +
            "passordet ditt, kan du ignorere denne e-posten.\n\n" +
            "Ikke del denne lenken med andre.\n\n" +
            "Hilsen Beredskapsportalen";

        await SendEmailAsync(email, subject, body, cancellationToken);
    }

    #endregion

    #region Hjelpemetoder

    private static void ValidateWebUrl(string url, string parameterName)
    {
        /*
            TryCreate prøver å lese teksten som en nettadresse. Absolute betyr at den må ha http://
            og domene.
        */
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri)
            ||
            (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
        {
            throw new ArgumentException("Ugyldig lenke.", parameterName);
        }
    }

    private async Task SendEmailAsync(
        string email,
        string subject,
        string body,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            throw new ArgumentException("E-postadresse mangler.", nameof(email));
        }

        string host =
            /*
                Adressen til e-postserveren (lokalt «mailpit»). ?? throw betyr: mangler den, kast en
                feil.
            */
            _configuration["Email:Smtp:Host"]
            ?? throw new InvalidOperationException("SMTP-server er ikke konfigurert.");

        string from =
            _configuration["Email:Smtp:From"]
            ?? throw new InvalidOperationException("Avsenderadresse er ikke konfigurert.");

        // Porten til e-postserveren. 587 er standard hvis ingenting er satt.
        int port = _configuration.GetValue<int?>("Email:Smtp:Port") ?? 587;

        // SSL krypterer forbindelsen. Mailpit lokalt bruker det ikke, ekte e-posttjenester gjør.
        bool enableSsl = _configuration.GetValue<bool?>("Email:Smtp:EnableSsl") ?? true;

        string? username = _configuration["Email:Smtp:Username"];

        string? password = _configuration["Email:Smtp:Password"];

        // Selve e-posten. Begrep: using betyr at den ryddes bort automatisk når metoden er ferdig.
        using MailMessage message = new MailMessage
        {
            From = new MailAddress(from, "Beredskapsportalen"),

            Subject = subject,

            Body = body,

            // Ren tekst, ikke HTML. Det er enklere og tryggere.
            IsBodyHtml = false
        };

        message.To.Add(new MailAddress(email));

        // Forbindelsen til e-postserveren.
        using SmtpClient smtp = new SmtpClient(host, port)
        {
            DeliveryMethod = SmtpDeliveryMethod.Network,

            EnableSsl = enableSsl,

            UseDefaultCredentials = false
        };

        // Brukernavn og passord brukes bare hvis e-postserveren krever det.
        if (!string.IsNullOrWhiteSpace(username))
        {
            smtp.Credentials = new NetworkCredential(username, password ?? string.Empty);
        }

        // Sender e-posten. Lokalt dukker den opp i Mailpit på http://localhost:8025.
        await smtp.SendMailAsync(message, cancellationToken);
    }

    #endregion
}
