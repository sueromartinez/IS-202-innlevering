/*
    TestSupport.cs – felles hjelpere for testene

    Hva filen gjør: Samler oppsett som flere testfiler trenger: en database i minnet, en ekte
    UserManager mot den databasen, roller og brukere, en innlogget bruker med rolle, Session og
    TempData uten nettleser, og falske e-post- og SMS-tjenester. Da blir hver testfil kort, og
    alle testene settes opp på samme måte.
*/

using System.Security.Claims;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services.Notifications;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FirstWebAppInDocker.Tests;

internal static class TestSupport
{
    #region Database og brukere

    /// <summary>
    /// En ny, tom database i minnet for hver test, så testene ikke påvirker hverandre.
    /// </summary>
    public static ApplicationDbContext CreateDatabase()
    {
        var options =
            new DbContextOptionsBuilder<ApplicationDbContext>()
                .UseInMemoryDatabase(Guid.NewGuid().ToString())
                .Options;

        return new ApplicationDbContext(options);
    }

    /// <summary>En ekte UserManager som lagrer brukere og roller i testdatabasen.</summary>
    public static UserManager<ApplicationUser> CreateUserManager(ApplicationDbContext database)
    {
        return new UserManager<ApplicationUser>(
            new UserStore<ApplicationUser>(database),
            Options.Create(new IdentityOptions()),
            new PasswordHasher<ApplicationUser>(),
            Array.Empty<IUserValidator<ApplicationUser>>(),
            Array.Empty<IPasswordValidator<ApplicationUser>>(),
            new UpperInvariantLookupNormalizer(),
            new IdentityErrorDescriber(),
            new ServiceCollection().BuildServiceProvider(),
            NullLogger<UserManager<ApplicationUser>>.Instance);
    }

    /// <summary>Lager de tre rollene i portalen, slik IdentitySeeder gjør ved oppstart.</summary>
    public static async Task SeedRolesAsync(ApplicationDbContext database)
    {
        string[] roles =
        {
            IdentitySeeder.AdminRole,
            IdentitySeeder.PublicActorRole,
            IdentitySeeder.ResourceProviderRole
        };

        foreach (string role in roles)
        {
            database.Roles.Add(new IdentityRole(role)
            {
                NormalizedName = role.ToUpperInvariant()
            });
        }

        await database.SaveChangesAsync();
    }

    /// <summary>
    /// Lager en bekreftet bruker med e-post &lt;id&gt;@example.com og gir den rollene som
    /// sendes inn. Uten roller får brukeren ingen rolle.
    /// </summary>
    public static async Task<ApplicationUser> CreateUserAsync(
        UserManager<ApplicationUser> users,
        string id,
        string name,
        params string[] roles)
    {
        var user = new ApplicationUser
        {
            Id = id,
            UserName = $"{id}@example.com",
            Email = $"{id}@example.com",
            Name = name,
            EmailConfirmed = true
        };

        IdentityResult created = await users.CreateAsync(user);

        if (!created.Succeeded)
        {
            throw new InvalidOperationException("Testbrukeren kunne ikke lages.");
        }

        foreach (string role in roles)
        {
            await users.AddToRoleAsync(user, role);
        }

        return user;
    }

    #endregion

    #region Innlogget bruker

    /// <summary>
    /// Gir controlleren en innlogget bruker med ID og rolle, en Session og en TempData som virker
    /// uten nettleser. RouteData og ActionDescriptor gjør at RedirectToAction virker.
    /// </summary>
    public static DefaultHttpContext SignIn(Controller controller, string userId, string role)
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        };

        var identity = new ClaimsIdentity(claims, authenticationType: "TestAuthentication");

        return Attach(controller, new ClaimsPrincipal(identity));
    }

    /// <summary>Som SignIn, men uten innlogget bruker (for sider som er åpne for alle).</summary>
    public static DefaultHttpContext SignInAnonymous(Controller controller)
    {
        return Attach(controller, new ClaimsPrincipal(new ClaimsIdentity()));
    }

    private static DefaultHttpContext Attach(Controller controller, ClaimsPrincipal user)
    {
        var httpContext = new DefaultHttpContext
        {
            User = user,
            Session = new InMemorySession()
        };

        controller.ControllerContext = new ControllerContext
        {
            HttpContext = httpContext,
            RouteData = new RouteData(),
            ActionDescriptor = new ControllerActionDescriptor()
        };

        controller.TempData = new TempDataDictionary(httpContext, new InMemoryTempDataProvider());

        return httpContext;
    }

    #endregion

    #region Tjenester

    /// <summary>
    /// NotificationService med falsk e-post og SMS, så ingenting sendes på ordentlig.
    /// </summary>
    public static NotificationService CreateNotifications(
        ApplicationDbContext database,
        RecordingEmailSender? emailSender = null)
    {
        return new NotificationService(
            database,
            emailSender ?? new RecordingEmailSender(),
            new NullSmsSender(),
            new ConfigurationBuilder().Build(),
            NullLogger<NotificationService>.Instance);
    }

    #endregion
}

/// <summary>
/// Session som bare ligger i minnet, så testene ikke trenger cookies eller nettleser.
/// </summary>
internal sealed class InMemorySession : ISession
{
    private readonly Dictionary<string, byte[]> _values = new();

    public bool IsAvailable => true;

    public string Id => "test-session";

    public IEnumerable<string> Keys => _values.Keys;

    public void Clear()
    {
        _values.Clear();
    }

    public Task CommitAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public Task LoadAsync(CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public void Remove(string key)
    {
        _values.Remove(key);
    }

    public void Set(string key, byte[] value)
    {
        _values[key] = value;
    }

    public bool TryGetValue(string key, out byte[] value)
    {
        return _values.TryGetValue(key, out value!);
    }
}

/// <summary>TempData uten lagring, så vi kan lese meldingene direkte i testene.</summary>
internal sealed class InMemoryTempDataProvider : ITempDataProvider
{
    public IDictionary<string, object> LoadTempData(HttpContext context)
    {
        return new Dictionary<string, object>();
    }

    public void SaveTempData(HttpContext context, IDictionary<string, object> values)
    {
        // Ingen lagring i testene.
    }
}

/// <summary>Falsk e-posttjeneste som husker hvem som fikk e-post.</summary>
internal sealed class RecordingEmailSender : IPortalEmailSender
{
    public List<string> Recipients { get; } = new();

    public Task SendAsync(string toEmail, string subject, string body)
    {
        Recipients.Add(toEmail);

        return Task.CompletedTask;
    }
}

/// <summary>Falsk SMS-tjeneste som ikke gjør noe.</summary>
internal sealed class NullSmsSender : ISmsSender
{
    public Task SendAsync(string phoneNumber, string message)
    {
        return Task.CompletedTask;
    }
}
