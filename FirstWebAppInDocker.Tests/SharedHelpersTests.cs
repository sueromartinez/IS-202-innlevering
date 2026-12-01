/*
    SharedHelpersTests.cs – automatiske tester

    Hva filen gjør: Tester de felles hjelpeklassene som flere controllere bruker: hovedrollen til
    en bruker (UserRoles), utfylling av Session etter innlogging (UserSession) og kodingen av
    engangskoder i e-postlenker (EmailTokenEncoding). Ren logikk, ingen database.
*/

using System.Security.Claims;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class SharedHelpersTests
{
    #region Hovedrolle

    /// <summary>
    /// Fast prioritet: administrator, så offentlig aktør, ellers ressursleverandør.
    /// </summary>
    [Theory]
    [InlineData(new[] { IdentitySeeder.AdminRole }, IdentitySeeder.AdminRole)]
    [InlineData(
        new[] { IdentitySeeder.ResourceProviderRole, IdentitySeeder.AdminRole },
        IdentitySeeder.AdminRole)]
    [InlineData(
        new[] { IdentitySeeder.ResourceProviderRole, IdentitySeeder.PublicActorRole },
        IdentitySeeder.PublicActorRole)]
    [InlineData(new[] { IdentitySeeder.ResourceProviderRole }, IdentitySeeder.ResourceProviderRole)]
    [InlineData(new string[0], IdentitySeeder.ResourceProviderRole)]
    public void PrimaryRole_FollowsPriority(string[] roles, string expected)
    {
        Assert.Equal(expected, UserRoles.PrimaryRole(roles));
    }

    /// <summary>Samme regel når rollene leses fra innloggings-cookien (ClaimsPrincipal).</summary>
    [Theory]
    [InlineData(IdentitySeeder.AdminRole, IdentitySeeder.AdminRole)]
    [InlineData(IdentitySeeder.PublicActorRole, IdentitySeeder.PublicActorRole)]
    [InlineData(IdentitySeeder.ResourceProviderRole, IdentitySeeder.ResourceProviderRole)]
    public void GetPrimaryRole_ReadsRoleFromClaims(string role, string expected)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[] { new Claim(ClaimTypes.Role, role) },
            authenticationType: "TestAuthentication"));

        Assert.Equal(expected, user.GetPrimaryRole());
    }

    [Fact]
    public void GetPrimaryRole_AdminAndPublicActor_GivesAdmin()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
            new[]
            {
                new Claim(ClaimTypes.Role, IdentitySeeder.PublicActorRole),
                new Claim(ClaimTypes.Role, IdentitySeeder.AdminRole)
            },
            authenticationType: "TestAuthentication"));

        Assert.Equal(IdentitySeeder.AdminRole, user.GetPrimaryRole());
    }

    [Theory]
    [InlineData(IdentitySeeder.AdminRole, "Administrator")]
    [InlineData(IdentitySeeder.PublicActorRole, "Offentlig aktør")]
    [InlineData(IdentitySeeder.ResourceProviderRole, "Ressursleverandør")]
    public void DisplayName_GivesNorwegianName(string role, string expected)
    {
        Assert.Equal(expected, UserRoles.DisplayName(role));
    }

    #endregion

    #region Session

    [Theory]
    [InlineData("+4712345678", "+47", "12345678")]
    [InlineData("+4612345678", "+46", "12345678")]
    [InlineData("+4512345678", "+45", "12345678")]
    [InlineData("12345678", "+47", "12345678")]
    [InlineData(null, "+47", null)]
    [InlineData("", "+47", null)]
    public void SplitPhoneNumber_FindsCountryCode(
        string? phoneNumber,
        string expectedCountryCode,
        string? expectedNumber)
    {
        (string countryCode, string? number) = UserSession.SplitPhoneNumber(phoneNumber);

        Assert.Equal(expectedCountryCode, countryCode);
        Assert.Equal(expectedNumber, number);
    }

    /// <summary>
    /// Etter innlogging står navn, rolle, e-post og telefon i Session, og gamle verdier er borte.
    /// </summary>
    [Fact]
    public void Fill_StoresUserValues_AndClearsTemporaryValues()
    {
        var session = new InMemorySession();
        session.SetString(SessionKeys.PendingTwoFactorRememberMe, "true");

        var user = new ApplicationUser
        {
            Email = "kari@example.com",
            Name = "Kari",
            PhoneNumber = "+4712345678"
        };

        UserSession.Fill(session, user, IdentitySeeder.PublicActorRole);

        Assert.Equal("kari@example.com", session.GetString(SessionKeys.UserEmail));
        Assert.Equal("Kari", session.GetString(SessionKeys.UserName));
        Assert.Equal(IdentitySeeder.PublicActorRole, session.GetString(SessionKeys.UserRole));
        Assert.Equal("kari@example.com", session.GetString(SessionKeys.ContactEmail));
        Assert.Equal("+47", session.GetString(SessionKeys.PhoneCountryCode));
        Assert.Equal("12345678", session.GetString(SessionKeys.PhoneNumber));
        Assert.Null(session.GetString(SessionKeys.PendingTwoFactorRememberMe));
    }

    /// <summary>Uten navn brukes e-posten, og uten telefon lagres ikke noe nummer.</summary>
    [Fact]
    public void Fill_WithoutNameAndPhone_UsesEmailAndNoPhone()
    {
        var session = new InMemorySession();

        var user = new ApplicationUser
        {
            Email = "ola@example.com",
            Name = string.Empty
        };

        UserSession.Fill(session, user, IdentitySeeder.ResourceProviderRole);

        Assert.Equal("ola@example.com", session.GetString(SessionKeys.UserName));
        Assert.Null(session.GetString(SessionKeys.PhoneNumber));
    }

    #endregion

    #region Engangskoder i lenker

    /// <summary>
    /// Koden tåler å gå gjennom en lenke og kommer helt lik tilbake, også med + / og =.
    /// </summary>
    [Theory]
    [InlineData("CfDJ8+abc/def==")]
    [InlineData("vanlig-tekst")]
    [InlineData("æøå og mellomrom")]
    public void Encode_ThenDecode_GivesSameToken(string token)
    {
        string encoded = EmailTokenEncoding.Encode(token);

        Assert.DoesNotContain("+", encoded);
        Assert.DoesNotContain("/", encoded);
        Assert.Equal(token, EmailTokenEncoding.Decode(encoded));
    }

    /// <summary>En ødelagt eller tom lenke gir null i stedet for en exception.</summary>
    [Theory]
    [InlineData("!!!ødelagt!!!")]
    [InlineData("")]
    [InlineData(null)]
    public void Decode_InvalidValue_ReturnsNull(string? encoded)
    {
        Assert.Null(EmailTokenEncoding.Decode(encoded));
    }

    #endregion
}
