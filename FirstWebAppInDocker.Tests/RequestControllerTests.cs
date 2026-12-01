/*
    RequestControllerTests.cs – automatiske tester

    Hva filen gjør: Tester sidene for frivillige: lista over forespørsler (bare egne, og
    kontaktinfo først etter bekreftelse), «Bekreft»/«Avslå», og alle sjekkene i «Tilby hjelp».
    Bruker xUnit, ekte services og en database i minnet (EF Core InMemory), så testene kjører
    raskt uten Docker.
*/

using System.Reflection;
using FirstWebAppInDocker.Controllers;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Models;
using FirstWebAppInDocker.Services.Matching;
using FirstWebAppInDocker.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class RequestControllerTests
{
    #region Testoppsett

    private const string ProviderId = "provider-1";

    private const string OtherProviderId = "provider-2";

    private const string ActorId = "actor-1";

    private sealed class TestEnvironment : IDisposable
    {
        public ApplicationDbContext Database { get; }

        public UserManager<ApplicationUser> Users { get; }

        public RecordingEmailSender Emails { get; } = new();

        public RequestController Controller { get; }

        public TestEnvironment()
        {
            Database = TestSupport.CreateDatabase();

            Users = TestSupport.CreateUserManager(Database);

            var notifications = TestSupport.CreateNotifications(Database, Emails);

            Controller = new RequestController(
                Database,
                new AssignmentService(Database, notifications),
                new ResourceMatchingService(new EfResourceMatchingRepository(Database)),
                notifications,
                Users);

            TestSupport.SignIn(Controller, ProviderId, IdentitySeeder.ResourceProviderRole);
        }

        public void Dispose()
        {
            Users.Dispose();
            Database.Dispose();
        }
    }

    /// <summary>Lager den offentlige aktøren som eier behovene, så hen kan få varsler.</summary>
    private static async Task<TestEnvironment> CreateEnvironmentAsync()
    {
        var env = new TestEnvironment();

        await TestSupport.CreateUserAsync(env.Users, ActorId, "Kari Kommune");

        return env;
    }

    private static Resource AddResource(
        ApplicationDbContext database,
        string ownerUserId = ProviderId,
        ResourceType type = ResourceType.Boat,
        ResourceStatus status = ResourceStatus.Available)
    {
        var resource = new Resource
        {
            ResourceName = "Båt",
            Description = "Båt for beredskap",
            ResourceType = type,
            Quantity = 1,
            Position = new Coordinate(58.1467, 7.9956),
            OwnerUserId = ownerUserId,
            OwnerEmail = $"{ownerUserId}@example.com",
            Status = status
        };

        database.Resources.Add(resource);
        database.SaveChanges();

        return resource;
    }

    private static Need AddNeed(
        ApplicationDbContext database,
        string ownerUserId = ActorId,
        NeedStatus status = NeedStatus.New)
    {
        var need = new Need
        {
            OwnerUserId = ownerUserId,
            OwnerEmail = $"{ownerUserId}@example.com",
            ResourceType = ResourceType.Boat,
            Priority = NeedPriority.Acute,
            Description = "Evakuering over fjorden",
            Quantity = 1,
            Position = new Coordinate(58.1500, 8.0000),
            Status = status
        };

        database.Needs.Add(need);
        database.SaveChanges();

        return need;
    }

    private static NeedAssignment AddAssignment(
        ApplicationDbContext database,
        Need need,
        Resource resource,
        AssignmentStatus status = AssignmentStatus.Requested)
    {
        var assignment = new NeedAssignment
        {
            NeedId = need.Id,
            ResourceId = resource.Id,
            RequestedByUserId = need.OwnerUserId!,
            Status = status,
            CreatedAt = DateTime.UtcNow
        };

        database.NeedAssignments.Add(assignment);
        database.SaveChanges();

        return assignment;
    }

    /// <summary>
    /// Felles sjekk: «Tilby hjelp» ble stoppet med en rød melding, og ingen fikk varsel.
    /// </summary>
    private static void AssertOfferRejected(TestEnvironment env, IActionResult result, string text)
    {
        var redirect = Assert.IsType<RedirectToActionResult>(result);

        Assert.Equal(nameof(RequestController.MatchingNeeds), redirect.ActionName);
        Assert.Contains(text, env.Controller.TempData["RequestError"] as string);
        Assert.Empty(env.Database.Notifications);
    }

    #endregion

    #region Tilgang

    [Fact]
    public void Controller_RequiresResourceProviderRole()
    {
        AuthorizeAttribute? attribute =
            typeof(RequestController).GetCustomAttribute<AuthorizeAttribute>();

        Assert.NotNull(attribute);
        Assert.Equal(IdentitySeeder.ResourceProviderRole, attribute!.Roles);
    }

    [Theory]
    [InlineData(nameof(RequestController.Respond))]
    [InlineData(nameof(RequestController.OfferHelp))]
    public void ChangingActions_ArePostWithAntiForgery(string actionName)
    {
        MethodInfo method = typeof(RequestController).GetMethod(actionName)!;

        Assert.NotNull(method.GetCustomAttribute<HttpPostAttribute>());
        Assert.NotNull(method.GetCustomAttribute<ValidateAntiForgeryTokenAttribute>());
    }

    #endregion

    #region Mine forespørsler

    /// <summary>
    /// Den frivillige ser bare forespørsler til sine egne ressurser, ikke avbrutte, og ubesvarte
    /// står øverst. Kontaktinfo vises bare for bekreftede forespørsler (personvern).
    /// </summary>
    [Fact]
    public async Task Index_ShowsOwnRequests_AndContactOnlyWhenConfirmed()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database);

        Resource first = AddResource(env.Database);
        Resource second = AddResource(env.Database);
        Resource cancelled = AddResource(env.Database);
        Resource otherProvider = AddResource(env.Database, OtherProviderId);

        AddAssignment(env.Database, need, first, AssignmentStatus.Confirmed);
        AddAssignment(env.Database, need, second, AssignmentStatus.Requested);
        AddAssignment(env.Database, need, cancelled, AssignmentStatus.Cancelled);
        AddAssignment(env.Database, need, otherProvider, AssignmentStatus.Requested);

        IActionResult result = await env.Controller.Index();

        var view = Assert.IsType<ViewResult>(result);
        var model = Assert.IsType<List<VolunteerRequestViewModel>>(view.Model);

        Assert.Equal(2, model.Count);

        // Ubesvart først, uten kontaktinfo.
        Assert.Equal(AssignmentStatus.Requested, model[0].Status);
        Assert.Null(model[0].RequesterContact);

        // Bekreftet etterpå, med navn og e-post til den som spurte.
        Assert.Equal(AssignmentStatus.Confirmed, model[1].Status);
        Assert.Contains("Kari Kommune", model[1].RequesterContact);
    }

    #endregion

    #region Bekreft og avslå

    [Fact]
    public async Task Respond_Accept_ConfirmsRequestAndMarksResourceBusy()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database, status: NeedStatus.UnderReview);
        Resource resource = AddResource(env.Database);
        NeedAssignment assignment = AddAssignment(env.Database, need, resource);

        IActionResult result = await env.Controller.Respond(assignment.Id, accept: true);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(RequestController.Index), redirect.ActionName);
        Assert.NotNull(env.Controller.TempData["RequestSuccess"]);

        Assert.Equal(AssignmentStatus.Confirmed, env.Database.NeedAssignments.Single().Status);
        Assert.Equal(ResourceStatus.Busy, env.Database.Resources.Single().Status);
        Assert.Equal(NeedStatus.Assigned, env.Database.Needs.Single().Status);
    }

    /// <summary>
    /// En frivillig kan ikke svare på en forespørsel til en annen frivillig sin ressurs.
    /// </summary>
    [Fact]
    public async Task Respond_OtherProvidersRequest_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database, status: NeedStatus.UnderReview);
        Resource resource = AddResource(env.Database, OtherProviderId);
        NeedAssignment assignment = AddAssignment(env.Database, need, resource);

        IActionResult result = await env.Controller.Respond(assignment.Id, accept: true);

        Assert.IsType<RedirectToActionResult>(result);
        Assert.NotNull(env.Controller.TempData["RequestError"]);
        Assert.Equal(AssignmentStatus.Requested, env.Database.NeedAssignments.Single().Status);
        Assert.Equal(ResourceStatus.Available, env.Database.Resources.Single().Status);
    }

    #endregion

    #region Tilby hjelp – sjekkene

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1, 0)]
    [InlineData(-5, -5)]
    public async Task OfferHelp_InvalidIds_IsRejected(int needId, int resourceId)
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        IActionResult result = await env.Controller.OfferHelp(needId, resourceId);

        AssertOfferRejected(env, result, "Kunne ikke melde interesse");
    }

    /// <summary>Man kan bare tilby sine egne ressurser.</summary>
    [Fact]
    public async Task OfferHelp_OtherProvidersResource_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database);
        Resource resource = AddResource(env.Database, OtherProviderId);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "Kunne ikke melde interesse");
    }

    [Fact]
    public async Task OfferHelp_UnavailableResource_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database);
        Resource resource = AddResource(env.Database, status: ResourceStatus.Unavailable);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "ikke tilgjengelig");
    }

    [Fact]
    public async Task OfferHelp_WrongResourceType_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database);
        Resource resource = AddResource(env.Database, type: ResourceType.Drone);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "Ressurstypen passer ikke");
    }

    [Theory]
    [InlineData(NeedStatus.Assigned)]
    [InlineData(NeedStatus.Resolved)]
    public async Task OfferHelp_ClosedNeed_IsRejected(NeedStatus status)
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database, status: status);
        Resource resource = AddResource(env.Database);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "ikke lenger åpent");
    }

    [Fact]
    public async Task OfferHelp_ExistingActiveRequest_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database, status: NeedStatus.UnderReview);
        Resource resource = AddResource(env.Database);
        AddAssignment(env.Database, need, resource);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "allerede en aktiv forespørsel");
    }

    /// <summary>Ressursen er bekreftet til et annet behov som ikke er løst.</summary>
    [Fact]
    public async Task OfferHelp_ResourceBookedElsewhere_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need otherNeed = AddNeed(env.Database, status: NeedStatus.Assigned);
        Need need = AddNeed(env.Database);
        Resource resource = AddResource(env.Database);
        AddAssignment(env.Database, otherNeed, resource, AssignmentStatus.Confirmed);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "allerede tildelt");
    }

    [Fact]
    public async Task OfferHelp_NeedOwnerMissing_IsRejected()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database, ownerUserId: "slettet-bruker");
        Resource resource = AddResource(env.Database);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        AssertOfferRejected(env, result, "Kunne ikke varsle");
    }

    /// <summary>
    /// Alt er i orden: den offentlige aktøren får varsel i portalen og på e-post, og den frivillige
    /// får grønn melding. Det lages ingen forespørsel – den sender den offentlige aktøren selv.
    /// </summary>
    [Fact]
    public async Task OfferHelp_Valid_NotifiesNeedOwner()
    {
        using TestEnvironment env = await CreateEnvironmentAsync();

        Need need = AddNeed(env.Database);
        Resource resource = AddResource(env.Database);

        IActionResult result = await env.Controller.OfferHelp(need.Id, resource.Id);

        var redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal(nameof(RequestController.MatchingNeeds), redirect.ActionName);
        Assert.NotNull(env.Controller.TempData["RequestSuccess"]);

        Notification notification = Assert.Single(env.Database.Notifications);
        Assert.Equal(ActorId, notification.UserId);
        Assert.Contains("Båt", notification.Title);

        Assert.Equal(new[] { $"{ActorId}@example.com" }, env.Emails.Recipients);
        Assert.Empty(env.Database.NeedAssignments);
    }

    #endregion
}
