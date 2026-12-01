/*
    AdminControllerTests.cs – automatiske tester

    Hva filen gjør: Tester administratorsidene: brukerlisten med riktig rolle og status, bytte av
    rolle, deaktivering og aktivering av kontoer, og filtrering i aktivitetsloggen. Bruker xUnit
    og en ekte UserManager mot en database i minnet (EF Core InMemory), så testene kjører raskt
    uten Docker.
*/

using System.Reflection;
using FirstWebAppInDocker.Controllers;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services;
using FirstWebAppInDocker.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FirstWebAppInDocker.Tests;

/// <summary>
/// Testene kontrollerer reglene inne i AdminController. Selve [Authorize]-sjekken gjøres av ASP.NET
/// Core, så den testes ved å se at attributtet står på klassen.
/// </summary>
public class AdminControllerTests
{
    #region Testoppsett

    private const string AdminId = "admin-1";

    private sealed class TestEnvironment : IDisposable
    {
        public ApplicationDbContext Database { get; }

        public UserManager<ApplicationUser> Users { get; }

        public AdminController Controller { get; }

        public TestEnvironment()
        {
            Database = TestSupport.CreateDatabase();

            Users = TestSupport.CreateUserManager(Database);

            Controller = new AdminController(Users, Database);

            TestSupport.SignIn(Controller, AdminId, IdentitySeeder.AdminRole);
        }

        public void Dispose()
        {
            Users.Dispose();
            Database.Dispose();
        }
    }

    /// <summary>Lager rollene og administratoren som er logget inn.</summary>
    private static async Task<TestEnvironment> CreateEnvironmentAsync()
    {
        var env = new TestEnvironment();

        await TestSupport.SeedRolesAsync(env.Database);

        await TestSupport.CreateUserAsync(env.Users, AdminId, "Admin", IdentitySeeder.AdminRole);

        return env;
    }

    #endregion

    #region Tilgang

    /// <summary>Hele controlleren skal bare være for administratorer.</summary>
    [Fact]
    public void Controller_RequiresAdminRole()
    {
        AuthorizeAttribute? attribute =
            typeof(AdminController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(IdentitySeeder.AdminRole, attribute!.Roles);
    }

    /// <summary>Alle handlinger som endrer noe, skal være POST med CSRF-beskyttelse.</summary>
    [Theory]
    [InlineData(nameof(AdminController.ChangeRole))]
    [InlineData(nameof(AdminController.Deactivate))]
    [InlineData(nameof(AdminController.Reactivate))]
    [InlineData(nameof(AdminController.DeleteUserResource))]
    public void ChangingActions_ArePostWithAntiForgery(string actionName)
    {
        MethodInfo method = typeof(AdminController).GetMethod(actionName)!;

        Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    #endregion

    #region Brukerlisten

    /// <summary>
    /// Hver bruker vises med hovedrollen sin. Har noen flere roller, gjelder samme prioritet som i
    /// resten av portalen. Uten rolle står det «Ingen rolle».
    /// </summary>
    [Fact]
    public async Task Users_ShowsPrimaryRoleForEachUser()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        await TestSupport.CreateUserAsync(
            env.Users,
            "actor-1",
            "Kommune",
            IdentitySeeder.PublicActorRole,
            IdentitySeeder.ResourceProviderRole);

        await TestSupport.CreateUserAsync(
            env.Users,
            "provider-1",
            "Frivillig",
            IdentitySeeder.ResourceProviderRole);

        await TestSupport.CreateUserAsync(env.Users, "norole-1", "Uten rolle");

        IActionResult result = await env.Controller.Users();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<List<AdminUserViewModel>>(view.Model);

        Assert.Equal(4, model.Count);
        Assert.Equal(IdentitySeeder.AdminRole, model.Single(user => user.Id == AdminId).Role);
        Assert.Equal(IdentitySeeder.PublicActorRole, model.Single(user => user.Id == "actor-1").Role);
        Assert.Equal(
            IdentitySeeder.ResourceProviderRole,
            model.Single(user => user.Id == "provider-1").Role);
        Assert.Equal("Ingen rolle", model.Single(user => user.Id == "norole-1").Role);
    }

    /// <summary>
    /// Den innloggede administratoren og deaktiverte/låste kontoer merkes riktig.
    /// </summary>
    [Fact]
    public async Task Users_MarksCurrentUserDeactivatedAndLockedAccounts()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        ApplicationUser deactivated =
            await TestSupport.CreateUserAsync(env.Users, "off-1", "Deaktivert");

        ApplicationUser locked =
            await TestSupport.CreateUserAsync(env.Users, "locked-1", "Låst");

        await env.Users.SetLockoutEndDateAsync(deactivated, DateTimeOffset.MaxValue);
        await env.Users.SetLockoutEndDateAsync(locked, DateTimeOffset.UtcNow.AddMinutes(10));

        var view = Assert.IsType<ViewResult>(await env.Controller.Users());
        var model = Assert.IsType<List<AdminUserViewModel>>(view.Model);

        AdminUserViewModel me = model.Single(user => user.Id == AdminId);
        AdminUserViewModel off = model.Single(user => user.Id == "off-1");
        AdminUserViewModel temporary = model.Single(user => user.Id == "locked-1");

        Assert.True(me.IsCurrentUser);
        Assert.True(off.IsDeactivated);
        Assert.False(off.IsTemporarilyLocked);
        Assert.False(temporary.IsDeactivated);
        Assert.True(temporary.IsTemporarilyLocked);
    }

    #endregion

    #region Bytte rolle

    /// <summary>En rolle som ikke står på hvitelisten, avvises før noe endres.</summary>
    [Fact]
    public async Task ChangeRole_UnknownRole_ReturnsBadRequest()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        await TestSupport.CreateUserAsync(
            env.Users,
            "provider-1",
            "Frivillig",
            IdentitySeeder.ResourceProviderRole);

        IActionResult result = await env.Controller.ChangeRole("provider-1", "SuperAdmin");

        Assert.IsType<BadRequestResult>(result);
    }

    /// <summary>
    /// Admin kan ikke endre sin egen rolle, ellers kunne siste admin låst alle ute.
    /// </summary>
    [Fact]
    public async Task ChangeRole_OwnAccount_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result =
            await env.Controller.ChangeRole(AdminId, IdentitySeeder.ResourceProviderRole);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(AdminController.Users), redirect.ActionName);
        Assert.NotNull(env.Controller.TempData["AdminError"]);

        ApplicationUser admin = (await env.Users.FindByIdAsync(AdminId))!;
        Assert.Equal(new[] { IdentitySeeder.AdminRole }, await env.Users.GetRolesAsync(admin));
    }

    [Fact]
    public async Task ChangeRole_UnknownUser_ReturnsNotFound()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result =
            await env.Controller.ChangeRole("finnes-ikke", IdentitySeeder.PublicActorRole);

        Assert.IsType<NotFoundResult>(result);
    }

    /// <summary>
    /// Den gamle rollen fjernes, den nye legges til, og sikkerhetsstempelet endres, slik at
    /// brukeren må logge inn på nytt før den nye rollen gjelder.
    /// </summary>
    [Fact]
    public async Task ChangeRole_ValidRole_ReplacesRoleAndChangesSecurityStamp()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        ApplicationUser user = await TestSupport.CreateUserAsync(
            env.Users,
            "provider-1",
            "Frivillig",
            IdentitySeeder.ResourceProviderRole);

        string? stampBefore = user.SecurityStamp;

        IActionResult result =
            await env.Controller.ChangeRole("provider-1", IdentitySeeder.PublicActorRole);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(env.Controller.TempData["AdminSuccess"]);

        ApplicationUser updated = (await env.Users.FindByIdAsync("provider-1"))!;

        Assert.Equal(
            new[] { IdentitySeeder.PublicActorRole },
            await env.Users.GetRolesAsync(updated));
        Assert.NotEqual(stampBefore, updated.SecurityStamp);
    }

    #endregion

    #region Deaktivere og aktivere

    [Fact]
    public async Task Deactivate_OwnAccount_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result = await env.Controller.Deactivate(AdminId);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(env.Controller.TempData["AdminError"]);

        ApplicationUser admin = (await env.Users.FindByIdAsync(AdminId))!;
        Assert.False(await env.Users.IsLockedOutAsync(admin));
    }

    /// <summary>Deaktivering låser kontoen «for alltid», men sletter ingenting.</summary>
    [Fact]
    public async Task Deactivate_LocksAccountPermanentlyAndKeepsUser()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        ApplicationUser user = await TestSupport.CreateUserAsync(
            env.Users,
            "provider-1",
            "Frivillig",
            IdentitySeeder.ResourceProviderRole);

        string? stampBefore = user.SecurityStamp;

        IActionResult result = await env.Controller.Deactivate("provider-1");

        Assert.IsType<RedirectToActionResult>(result);

        ApplicationUser updated = (await env.Users.FindByIdAsync("provider-1"))!;

        Assert.True(await env.Users.IsLockedOutAsync(updated));
        Assert.True(updated.LockoutEnd > DateTimeOffset.UtcNow.AddYears(50));
        Assert.NotEqual(stampBefore, updated.SecurityStamp);
    }

    [Fact]
    public async Task Reactivate_RemovesLockout()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        ApplicationUser user = await TestSupport.CreateUserAsync(env.Users, "off-1", "Deaktivert");

        await env.Users.SetLockoutEnabledAsync(user, true);
        await env.Users.SetLockoutEndDateAsync(user, DateTimeOffset.MaxValue);

        IActionResult result = await env.Controller.Reactivate("off-1");

        Assert.IsType<RedirectToActionResult>(result);

        ApplicationUser updated = (await env.Users.FindByIdAsync("off-1"))!;
        Assert.False(await env.Users.IsLockedOutAsync(updated));
    }

    [Fact]
    public async Task Deactivate_UnknownUser_ReturnsNotFound()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result = await env.Controller.Deactivate("finnes-ikke");

        Assert.IsType<NotFoundResult>(result);
    }

    #endregion

    #region Aktivitetslogg

    /// <summary>Ugyldig periode gir standard 7 dager, og side 0 blir side 1.</summary>
    [Fact]
    public async Task AuditLog_InvalidDaysAndPage_FallBackToDefaults()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result = await env.Controller.AuditLog(null, null, days: 3, page: 0);

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<AuditLogViewModel>(view.Model);

        Assert.Equal(7, model.Days);
        Assert.Equal(1, model.Page);
    }

    /// <summary>
    /// Filteret på handling virker, og tellerne viser alle handlinger i perioden.
    /// </summary>
    [Fact]
    public async Task AuditLog_FiltersByActionAndCountsEachAction()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        env.Database.AuditLog.AddRange(
            CreateEntry(AuditActions.Login, DateTime.UtcNow.AddHours(-1)),
            CreateEntry(AuditActions.Login, DateTime.UtcNow.AddHours(-2)),
            CreateEntry(AuditActions.RoleChanged, DateTime.UtcNow.AddHours(-3)),
            CreateEntry(AuditActions.Login, DateTime.UtcNow.AddDays(-40)));

        await env.Database.SaveChangesAsync();

        IActionResult result =
            await env.Controller.AuditLog(AuditActions.Login, null, days: 30, page: 1);

        var model = Assert.IsType<AuditLogViewModel>(Assert.IsType<ViewResult>(result).Model);

        Assert.Equal(2, model.TotalCount);
        Assert.All(model.Entries, entry => Assert.Equal(AuditActions.Login, entry.Action));
        Assert.Equal(2, model.ActionCounts[AuditActions.Login]);
        Assert.Equal(1, model.ActionCounts[AuditActions.RoleChanged]);
    }

    private static AuditLogEntry CreateEntry(string action, DateTime timestamp)
    {
        return new AuditLogEntry
        {
            Action = action,
            Details = "Test",
            Timestamp = timestamp,
            UserEmail = "admin-1@example.com"
        };
    }

    #endregion
}
