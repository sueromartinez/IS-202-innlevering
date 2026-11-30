/*
    UniqueEmailTokenProvider.cs – engangskodene på e-post

    Hva filen gjør: Lager tofaktorkodene. Hvorfor vår egen: standardversjonen kan gi samme kode
    to ganger på rad.
    Vår versjon:
    - lager koden med en sikker tilfeldighetsgenerator
    - lagrer den kryptert på serveren i 5 minutter, aldri i nettleseren
    - gjør gamle koder ugyldige hvis passordet byttes
    - sletter koden når den er brukt.

    På nettsiden: Den 6-sifrede koden i e-posten ved innlogging.

    Oppgavekrav: 14
*/

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FirstWebAppInDocker.Models;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Distributed;

namespace FirstWebAppInDocker.Services;

/*
    Genererer tilfeldige, sekssifrede
    engangskoder for e-postbasert tofaktor.

    I motsetning til Identity sin standard
    EmailTokenProvider brukes ikke tidsbasert
    kodegenerering.

    Hver ny kode erstatter den gamle.
    Koden utløper etter fem minutter.
    Riktig kode fjernes etter verifisering.

    Begrep: IUserTwoFactorTokenProvider er et interface fra Identity. Ved å lage vår egen versjon
    bestemmer vi selv hvordan tofaktorkodene lages og sjekkes. Den registreres i Program.cs.
*/
public class UniqueEmailTokenProvider
    : IUserTwoFactorTokenProvider<ApplicationUser>
{
    #region Felt og konstruktør

    // En kode virker i 5 minutter. TimeSpan er en tidslengde.
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    // Forrige kode huskes i 24 timer, bare for å sikre at neste kode blir en annen.
    private static readonly TimeSpan PreviousCodeLifetime = TimeSpan.FromHours(24);

    /*
        Begrep: en cache er et midlertidig lager på serveren. Kodene lagres her, ikke i databasen,
        og forsvinner av seg selv når de utløper.
    */
    private readonly IDistributedCache _cache;

    // Krypterer kodene før de lagres, så de ikke kan leses selv om noen ser inn i cachen.
    private readonly IDataProtector _protector;

    public UniqueEmailTokenProvider(
        IDistributedCache cache,
        IDataProtectionProvider dataProtectionProvider)
    {
        _cache = cache;

        // Navnet gjør at denne krypteringen ikke kan brukes til å lese andre data i appen.
        _protector = dataProtectionProvider.CreateProtector("Beredskapsportalen.EmailTwoFactor.v1");
    }

    #endregion

    #region Lag og sjekk koder

    // Identity spør: kan denne brukeren få en kode? Bare hvis hen har en bekreftet e-post.
    public async Task<bool> CanGenerateTwoFactorTokenAsync(
        UserManager<ApplicationUser> manager,
        ApplicationUser user)
    {
        string? email = await manager.GetEmailAsync(user);

        if (string.IsNullOrWhiteSpace(email))
        {
            return false;
        }

        return await manager.IsEmailConfirmedAsync(user);
    }

    public async Task<string> GenerateAsync(
        string purpose,
        UserManager<ApplicationUser> manager,
        ApplicationUser user)
    {
        // purpose er hva koden skal brukes til, for eksempel «TwoFactor». Den må være satt.
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);

        string userId = await manager.GetUserIdAsync(user);

        // Lager en nøkkel ut fra bruker og formål, så hver bruker har sin egen plass i cachen.
        string keySuffix = CreateKeySuffix(userId, purpose);

        // Nøkkelen der den gjeldende koden ligger.
        string activeKey = $"TwoFactor:Active:{keySuffix}";

        // Nøkkelen der forrige kode ligger.
        string previousKey = $"TwoFactor:Previous:{keySuffix}";

        /*
            FINN SISTE GENERERTE KODE

            Sist brukte kode beholdes midlertidig
            også etter at brukeren har logget ut.

            Dermed unngår vi å sende samme kode
            ved to innlogginger rett etter hverandre.
        */

        string? previousProtected = await _cache.GetStringAsync(previousKey);

        string? previousCode = null;

        if (!string.IsNullOrWhiteSpace(previousProtected))
        {
            try
            {
                // Dekrypterer forrige kode.
                previousCode = _protector.Unprotect(previousProtected);
            }
            catch (CryptographicException)
            {
                /*
                    Tidligere kode kan ikke leses.
                    Vi genererer en ny tilfeldig kode.
                */
            }
        }

        /*
            GENERER KRYPTOGRAFISK TILFELDIG KODE

            RandomNumberGenerator bruker en
            kryptografisk sikker tilfeldig generator.

            Koden kan være fra 000000 til 999999.

            Vi sammenligner med den forrige koden
            og genererer på nytt ved likhet.
        */

        string code;

        do
        {
            /*
                Et tilfeldig tall fra 0 til 999 999. D6 fyller på med nuller foran, så 42 blir
                000042.
            */
            code = RandomNumberGenerator.GetInt32(0, 1_000_000)
                .ToString("D6", CultureInfo.InvariantCulture);
        }

        /*
            Lik forrige kode? Trekk på nytt. Begrep: do/while kjører minst én gang og gjentar så
            lenge betingelsen er sann.
        */
        while (code == previousCode);

        /*
            KNYTT KODEN TIL BRUKERENS SECURITY STAMP

            Dersom sikkerhetsstempelet endres,
            eksempelvis ved tilbakestilling av
            passord, skal koden ikke lenger
            være gyldig.
        */

        string securityStamp =
            manager.SupportsUserSecurityStamp
                ? await manager.GetSecurityStampAsync(user)
                : string.Empty;

        /*
            BESKYTT KODEN FØR LAGRING

            Koden lagres kryptert i serverens
            distribuerte cache.

            Den ligger ikke i brukerens
            nettleser eller vanlig Session.
        */

        /*
            Lagrer sikkerhetsstempel og kode sammen, kryptert. Endres stempelet (for eksempel ved
            passordbytte), virker ikke koden lenger.
        */
        string protectedCode = _protector.Protect($"{securityStamp}\n{code}");

        /*
            LAGRE AKTIV KODE I FEM MINUTTER

            En ny utsending erstatter den
            tidligere aktive koden.
        */

        // Lagrer den nye koden og overskriver en eventuell gammel.
        await _cache.SetStringAsync(
            activeKey,
            protectedCode,
            new DistributedCacheEntryOptions
            {
                // Cachen sletter koden automatisk etter 5 minutter.
                AbsoluteExpirationRelativeToNow =
                    CodeLifetime
            });

        /*
            HUSK SISTE KODE FOR Å UNNGÅ GJENTAKELSE

            Denne verdien brukes bare til å sikre
            at neste genererte kode blir forskjellig.

            Den gir IKKE tilgang til innlogging.
        */

        await _cache.SetStringAsync(
            previousKey,
            _protector.Protect(code),
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow =
                    PreviousCodeLifetime
            });

        // Koden i klartekst går tilbake til TwoFactorController, som sender den på e-post.
        return code;
    }

    public async Task<bool> ValidateAsync(
        string purpose,
        string token,
        UserManager<ApplicationUser> manager,
        ApplicationUser user)
    {
        /*
            Identity kaller denne når brukeren skriver inn koden. Først enkle sjekker: koden må ha
            nøyaktig 6 tegn.
        */
        if (string.IsNullOrWhiteSpace(purpose) ||
            string.IsNullOrWhiteSpace(token) ||
            token.Length != 6)
        {
            return false;
        }

        // Godta bare seks vanlige siffer.

        // Hvert tegn må være et siffer fra 0 til 9.
        foreach (char digit in token)
        {
            if (digit < '0' || digit > '9')
            {
                return false;
            }
        }

        string userId = await manager.GetUserIdAsync(user);

        string keySuffix = CreateKeySuffix(userId, purpose);

        string activeKey = $"TwoFactor:Active:{keySuffix}";

        // --- Hent aktiv kode ---

        // Henter den lagrede koden for brukeren.
        string? protectedCode = await _cache.GetStringAsync(activeKey);

        if (string.IsNullOrWhiteSpace(protectedCode))
        {
            // Ingen aktiv kode, eller koden er utløpt.
            return false;
        }

        string storedValue;

        try
        {
            // Dekrypterer den. Feiler det, er verdien ødelagt eller fra en annen nøkkel.
            storedValue = _protector.Unprotect(protectedCode);
        }
        catch (CryptographicException)
        {
            return false;
        }

        // --- Les security stamp og kode ---

        // Stempel og kode er skilt med linjeskift (\n). Her finner vi hvor.
        int separatorIndex = storedValue.LastIndexOf('\n');

        if (separatorIndex < 0)
        {
            return false;
        }

        // Alt før linjeskiftet er stempelet...
        string storedSecurityStamp = storedValue[..separatorIndex];

        // ...og alt etter er koden.
        string expectedCode = storedValue[(separatorIndex + 1)..];

        // --- Kontroller security stamp ---

        string currentSecurityStamp =
            manager.SupportsUserSecurityStamp
                ? await manager.GetSecurityStampAsync(user)
                : string.Empty;

        // Har stempelet endret seg siden koden ble laget, avvises koden.
        if (!string.Equals(storedSecurityStamp, currentSecurityStamp, StringComparison.Ordinal))
        {
            return false;
        }

        if (expectedCode.Length != 6)
        {
            return false;
        }

        /*
            SAMMENLIGN KODENE

            FixedTimeEquals brukes for å unngå
            at sammenligningstiden avslører
            hvor mange tegn som er riktige.
        */

        // Gjør begge kodene om til bytes, så de kan sammenlignes trygt.
        byte[] submittedBytes = Encoding.ASCII.GetBytes(token);

        byte[] expectedBytes = Encoding.ASCII.GetBytes(expectedCode);

        /*
            FixedTimeEquals bruker alltid like lang tid, uansett hvor mange sifre som er riktige. Da
            kan ingen gjette koden ved å måle svartiden.
        */
        bool valid = CryptographicOperations.FixedTimeEquals(submittedBytes, expectedBytes);

        if (!valid)
        {
            return false;
        }

        /*
            KODEN ER BRUKT - FJERN DEN

            Ved neste innlogging må Identity
            generere en helt ny kode.

            Forrige kode beholdes bare i
            PreviousKey for å hindre gjentakelse.
        */

        // Riktig kode: slett den, så den bare kan brukes én gang.
        await _cache.RemoveAsync(activeKey);

        return true;
    }

    #endregion

    #region Hjelpemetoder

    /*
        HJELPEMETODE - CACHE-NØKKEL

        Bruker-ID og formål hashes slik at
        personidentifikatorer ikke inngår
        direkte i cache-nøkkelen.
    */

    private static string CreateKeySuffix(string userId, string purpose)
    {
        // Setter sammen bruker-ID og formål...
        byte[] input = Encoding.UTF8.GetBytes($"{userId}:{purpose}");

        /*
            ...og lager en hash av det. Begrep: en hash er et fingeravtrykk av teksten. Man kan ikke
            regne seg tilbake til bruker-ID-en fra den.
        */
        byte[] hash = SHA256.HashData(input);

        // Fingeravtrykket som tekst med tall og bokstaver A–F.
        return Convert.ToHexString(hash);
    }

    #endregion
}
