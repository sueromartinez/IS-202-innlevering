/*
    EmailVerificationControllerTests.cs – automatiske tester

    Hva filen gjør: Tester lenkene fra e-post: at ødelagte eller manglende lenker avvises uten at
    noe endres, at en allerede bekreftet konto får riktig side, og at «Sjekk e-posten din»-siden
    får riktig svar fra serveren. Bruker en ekte UserManager mot en database i minnet.
*/

using FirstWebAppInDocker.Controllers;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class EmailVerificationControllerTests
{
    #region Testoppsett

    private sealed class TestEnvironment : IDisposable
    {
        public ApplicationDbContext Database { get; }

        public UserManager<ApplicationUser> Users { get; }

        public EmailVerificationController Controller { get; }

        public DefaultHttpContext HttpContext { get; }

        public TestEnvironment()
        {
            Database = TestSupport.CreateDatabase();

            Users = TestSupport.CreateUserManager(Database);

            // SignInManager brukes bare ved bytte av e-post for innlogget bruker, ikke her.
            Controller = new EmailVerificationController(Users, null!, Database);

            HttpContext = TestSupport.SignInAnonymous(Controller);
        }

        public void Dispose()
        {
            Users.Dispose();
            Database.Dispose();
        }
    }

    /// <summary>Leser verdien «confirmed» fra JSON-svaret til Status().</summary>
    private static bool ReadConfirmed(IActionResult result)
    {
        var json = Assert.IsType<JsonResult>(result);

        object? value = json.Value!.GetType().GetProperty("confirmed")!.GetValue(json.Value);

        return Assert.IsType<bool>(value);
    }

    #endregion

    #region Bekreftelseslenken

    [Theory]
    [InlineData(null, "kode")]
    [InlineData("user-1", null)]
    [InlineData("", "kode")]
    [InlineData("user-1", " ")]
    public async Task Confirm_MissingParts_ReturnsBadRequest(string? userId, string? code)
    {
        using var env = new TestEnvironment();

        IActionResult result = await env.Controller.Confirm(userId, code);

        Assert.IsType<BadRequestObjectResult>(result);
    }

    /// <summary>Unormalt lange verdier avvises før vi spør databasen.</summary>
    [Fact]
    public async Task Confirm_TooLongCode_ReturnsBadRequest()
    {
        using var env = new TestEnvironment();

        IActionResult result = await env.Controller.Confirm("user-1", new string('a', 4097));

        Assert.IsType<BadRequestObjectResult>(result);
    }

    [Fact]
    public async Task Confirm_UnknownUser_ReturnsBadRequest()
    {
        using var env = new TestEnvironment();

        IActionResult result = await env.Controller.Confirm("finnes-ikke", "kode");

        Assert.IsType<BadRequestObjectResult>(result);
    }

    /// <summary>
    /// En lenke som er klippet i stykker, gir feilmelding, og e-posten forblir ubekreftet.
    /// </summary>
    [Fact]
    public async Task Confirm_BrokenCode_ReturnsBadRequest_AndDoesNotConfirm()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Users.SetEmailAsync(user, "user-1@example.com");

        IActionResult result = await env.Controller.Confirm("user-1", "!!!ødelagt!!!");

        Assert.IsType<BadRequestObjectResult>(result);
        Assert.False(await env.Users.IsEmailConfirmedAsync(user));
    }

    /// <summary>
    /// Åpner man lenken på nytt etter at kontoen er ferdig bekreftet, vises «Registrering fullført»
    /// i stedet for en feil.
    /// </summary>
    [Fact]
    public async Task Confirm_AlreadyConfirmed_ShowsCompletedPage()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Users.SetTwoFactorEnabledAsync(user, true);

        IActionResult result = await env.Controller.Confirm("user-1", "kode");

        var view = Assert.IsType<ViewResult>(result);
        Assert.Equal("~/Views/Account/RegistrationPending.cshtml", view.ViewName);
        Assert.Equal(true, view.ViewData["RegistrationComplete"]);
    }

    /// <summary>
    /// Er det samme nettleser som registrerte seg, sendes brukeren tilbake til ventesiden.
    /// </summary>
    [Fact]
    public async Task Confirm_AlreadyConfirmed_SameBrowser_RedirectsToPendingPage()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Users.SetTwoFactorEnabledAsync(user, true);

        env.HttpContext.Session.SetString(SessionKeys.PendingRegistrationUserId, "user-1");

        IActionResult result = await env.Controller.Confirm("user-1", "kode");

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("RegistrationPending", redirect.ActionName);
        Assert.Equal("Account", redirect.ControllerName);
    }

    #endregion

    #region «Sjekk e-posten din»

    [Fact]
    public async Task Status_NoPendingRegistration_ReturnsFalse()
    {
        using var env = new TestEnvironment();

        Assert.False(ReadConfirmed(await env.Controller.Status()));
    }

    [Fact]
    public async Task Status_EmailNotConfirmedYet_ReturnsFalse()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Users.SetEmailAsync(user, "user-1@example.com");

        env.HttpContext.Session.SetString(SessionKeys.PendingRegistrationUserId, "user-1");

        Assert.False(ReadConfirmed(await env.Controller.Status()));
    }

    /// <summary>Ferdig først når e-posten er bekreftet OG tofaktor er slått på.</summary>
    [Fact]
    public async Task Status_ConfirmedWithTwoFactor_ReturnsTrue()
    {
        using var env = new TestEnvironment();
        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "user-1", "Kari");

        await env.Users.SetTwoFactorEnabledAsync(user, true);

        env.HttpContext.Session.SetString(SessionKeys.PendingRegistrationUserId, "user-1");

        Assert.True(ReadConfirmed(await env.Controller.Status()));
    }

    #endregion

    #region Bytte e-post

    [Theory]
    [InlineData("ikke-en-epost")]
    [InlineData("mangler@")]
    public async Task ConfirmChange_InvalidEmail_ReturnsBadRequest(string newEmail)
    {
        using var env = new TestEnvironment();

        IActionResult result = await env.Controller.ConfirmChange("user-1", newEmail, "kode");

        Assert.IsType<BadRequestObjectResult>(result);
    }

    #endregion
}
