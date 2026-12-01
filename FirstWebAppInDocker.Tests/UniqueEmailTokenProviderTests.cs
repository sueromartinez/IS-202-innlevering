/*
    UniqueEmailTokenProviderTests.cs – automatiske tester

    Hva filen gjør: Tester de sekssifrede tofaktorkodene: riktig format, at en kode bare virker
    én gang, at feil kode, gammel kode eller kode for en annen bruker avvises, og at koden slutter
    å virke når sikkerhetsstempelet endres (for eksempel ved nytt passord). Bruker en ekte
    UserManager mot en database i minnet og en cache i minnet.
*/

using System.Text.RegularExpressions;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class UniqueEmailTokenProviderTests
{
    #region Testoppsett

    private const string Purpose = "TwoFactor";

    private sealed class TestEnvironment : IDisposable
    {
        public ApplicationDbContext Database { get; }

        public UserManager<ApplicationUser> Users { get; }

        public UniqueEmailTokenProvider Provider { get; }

        public TestEnvironment()
        {
            Database = TestSupport.CreateDatabase();

            Users = TestSupport.CreateUserManager(Database);

            var cache = new MemoryDistributedCache(
                Options.Create(new MemoryDistributedCacheOptions()));

            Provider = new UniqueEmailTokenProvider(cache, new EphemeralDataProtectionProvider());
        }

        public void Dispose()
        {
            Users.Dispose();
            Database.Dispose();
        }
    }

    #endregion

    #region Lage kode

    [Fact]
    public async Task Generate_ReturnsSixDigits()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        Assert.Matches(new Regex("^[0-9]{6}$"), code);
    }

    /// <summary>
    /// To koder på rad skal aldri være like, så brukeren ikke tror den gamle e-posten er ny.
    /// </summary>
    [Fact]
    public async Task Generate_NewCodeIsAlwaysDifferentFromPrevious()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string previous = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        for (int i = 0; i < 25; i++)
        {
            string next = await env.Provider.GenerateAsync(Purpose, env.Users, user);

            Assert.NotEqual(previous, next);

            previous = next;
        }
    }

    /// <summary>Kode kan bare sendes til en bekreftet e-postadresse.</summary>
    [Fact]
    public async Task CanGenerate_RequiresConfirmedEmail()
    {
        using var env = new TestEnvironment();
        ApplicationUser confirmed = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");
        ApplicationUser unconfirmed = await TestSupport.CreateUserAsync(env.Users, "user-2", "Ola");

        await env.Users.SetEmailAsync(unconfirmed, "user-2@example.com");

        Assert.True(await env.Provider.CanGenerateTwoFactorTokenAsync(env.Users, confirmed));
        Assert.False(await env.Provider.CanGenerateTwoFactorTokenAsync(env.Users, unconfirmed));
    }

    #endregion

    #region Sjekke kode

    /// <summary>Riktig kode virker – men bare én gang.</summary>
    [Fact]
    public async Task Validate_CorrectCode_WorksOnlyOnce()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        Assert.True(await env.Provider.ValidateAsync(Purpose, code, env.Users, user));
        Assert.False(await env.Provider.ValidateAsync(Purpose, code, env.Users, user));
    }

    /// <summary>Feil kode avvises, men den riktige koden virker fortsatt etterpå.</summary>
    [Fact]
    public async Task Validate_WrongCode_IsRejected_AndCorrectCodeStillWorks()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, user);
        string wrong = code == "000000" ? "111111" : "000000";

        Assert.False(await env.Provider.ValidateAsync(Purpose, wrong, env.Users, user));
        Assert.True(await env.Provider.ValidateAsync(Purpose, code, env.Users, user));
    }

    [Theory]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("1234567")]
    [InlineData("12a456")]
    [InlineData("12 456")]
    public async Task Validate_InvalidFormat_IsRejected(string token)
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Provider.GenerateAsync(Purpose, env.Users, user);

        Assert.False(await env.Provider.ValidateAsync(Purpose, token, env.Users, user));
    }

    /// <summary>Når en ny kode er sendt, virker ikke den gamle lenger.</summary>
    [Fact]
    public async Task Validate_OldCodeAfterNewCode_IsRejected()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string oldCode = await env.Provider.GenerateAsync(Purpose, env.Users, user);
        string newCode = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        Assert.False(await env.Provider.ValidateAsync(Purpose, oldCode, env.Users, user));
        Assert.True(await env.Provider.ValidateAsync(Purpose, newCode, env.Users, user));
    }

    /// <summary>En kode laget for én bruker virker ikke for en annen.</summary>
    [Fact]
    public async Task Validate_CodeForOtherUser_IsRejected()
    {
        using var env = new TestEnvironment();
        ApplicationUser kari = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");
        ApplicationUser ola = await TestSupport.CreateUserAsync(env.Users, "user-2", "Ola");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, kari);

        Assert.False(await env.Provider.ValidateAsync(Purpose, code, env.Users, ola));
    }

    /// <summary>En kode laget til ett formål kan ikke brukes til et annet.</summary>
    [Fact]
    public async Task Validate_CodeForOtherPurpose_IsRejected()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        Assert.False(await env.Provider.ValidateAsync("ResetPassword", code, env.Users, user));
    }

    /// <summary>
    /// Bytter brukeren passord (nytt sikkerhetsstempel), slutter gamle koder å virke.
    /// </summary>
    [Fact]
    public async Task Validate_AfterSecurityStampChange_IsRejected()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        string code = await env.Provider.GenerateAsync(Purpose, env.Users, user);

        await env.Users.UpdateSecurityStampAsync(user);

        Assert.False(await env.Provider.ValidateAsync(Purpose, code, env.Users, user));
    }

    #endregion
}
