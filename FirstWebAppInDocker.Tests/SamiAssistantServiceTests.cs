/*
    SamiAssistantServiceTests.cs – automatiske tester

    Hva filen gjør: Tester agent-løkka til Sami med en falsk AI-modell. Vi bestemmer selv hva
    «modellen» svarer, og sjekker at verktøy kjøres og svaret sendes tilbake, at løkka stopper
    etter maks antall runder, og at hver rolle bare får sine egne verktøy. Ingen nettverk og
    ingen ekte AI.

    Oppgavekrav: 6, 10, 15
*/

using System.Text.Json;
using FirstWebAppInDocker.Data;
using FirstWebAppInDocker.Services.Ai;
using FirstWebAppInDocker.Services.Matching;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FirstWebAppInDocker.Tests;

public class SamiAssistantServiceTests
{
    #region Testoppsett

    /*
        Falsk språkmodell. Den gir svarene fra køen i rekkefølge, og husker hva den fikk se
        hver gang, så testene kan sjekke samtalen.
    */
    private sealed class FakeChatModel : IChatModelClient
    {
        private readonly Queue<ChatModelResponse> _responses;

        private readonly ChatModelResponse? _repeat;

        public List<List<ChatMessage>> ReceivedMessages { get; } = new();

        public List<List<string>> ReceivedToolNames { get; } = new();

        public FakeChatModel(params ChatModelResponse[] responses)
        {
            _responses = new Queue<ChatModelResponse>(responses);
        }

        // Modell som svarer det samme hver gang (for å teste taket på antall runder).
        public FakeChatModel(ChatModelResponse repeat, bool alwaysRepeat)
        {
            _responses = new Queue<ChatModelResponse>();
            _repeat = alwaysRepeat ? repeat : null;
        }

        public Task<ChatModelResponse> CompleteAsync(
            string systemPrompt,
            IReadOnlyList<ChatMessage> messages,
            IReadOnlyList<ChatToolDefinition> tools,
            CancellationToken cancellationToken)
        {
            ReceivedMessages.Add(messages.ToList());
            ReceivedToolNames.Add(tools.Select(tool => tool.Name).ToList());

            ChatModelResponse response =
                _responses.Count > 0
                    ? _responses.Dequeue()
                    : _repeat ?? new ChatModelResponse { Text = "Ferdig." };

            return Task.FromResult(response);
        }
    }

    // Falskt adresseoppslag, så testene ikke trenger nettverk.
    private sealed class NoAddressLookup : IAddressLookup
    {
        public Task<AddressResult?> LookupAsync(string text, CancellationToken cancellationToken)
        {
            return Task.FromResult<AddressResult?>(null);
        }
    }

    private static SamiTools CreateTools(ApplicationDbContext database)
    {
        // Geokoderen brukes ikke i disse testene.
        var geocoder = new NominatimGeocoder(new HttpClient(), NullLogger<NominatimGeocoder>.Instance);

        return new SamiTools(
            database,
            new ResourceMatchingService(new EfResourceMatchingRepository(database)),
            geocoder,
            new NoAddressLookup());
    }

    private static SamiAssistantService CreateService(
        ApplicationDbContext database,
        IChatModelClient model,
        int maxToolRounds = 6)
    {
        return new SamiAssistantService(
            model,
            CreateTools(database),
            Options.Create(new SamiOptions { MaxToolRounds = maxToolRounds }),
            NullLogger<SamiAssistantService>.Instance);
    }

    private static SamiContext Context(SamiRole role)
    {
        return new SamiContext
        {
            UserId = "user-1",
            UserName = "Kari",
            Role = role
        };
    }

    private static List<ChatMessage> Question(string text)
    {
        return new List<ChatMessage>
        {
            new ChatMessage { Role = ChatRole.User, Text = text }
        };
    }

    private static ChatModelResponse ToolCall(string name)
    {
        return new ChatModelResponse
        {
            ToolCalls = new List<ChatToolCall>
            {
                new ChatToolCall
                {
                    Id = "call-1",
                    Name = name,
                    Arguments = JsonDocument.Parse("{}").RootElement.Clone()
                }
            }
        };
    }

    #endregion

    #region Agent-løkka

    // Uten verktøyønske går svaret rett til brukeren.
    [Fact]
    public async Task Run_TextAnswer_IsReturnedDirectly()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();
        var model = new FakeChatModel(new ChatModelResponse { Text = "  Hei, Kari!  " });

        SamiReply reply = await CreateService(database, model)
            .RunAsync(Context(SamiRole.Volunteer), Question("Hei"), CancellationToken.None);

        Assert.Equal("Hei, Kari!", reply.Text);
        Assert.Single(model.ReceivedMessages);
    }

    /*
        Modellen ber om et verktøy. Vi kjører det, legger svaret inn i samtalen som en
        verktøymelding, og spør modellen igjen. Andre gang svarer den med tekst.
    */
    [Fact]
    public async Task Run_ToolCall_RunsToolAndSendsResultBack()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();
        var model = new FakeChatModel(
            ToolCall("get_portal_pages"),
            new ChatModelResponse { Text = "Her er sidene." });

        SamiReply reply = await CreateService(database, model).RunAsync(
            Context(SamiRole.Volunteer),
            Question("Hvilke sider finnes?"),
            CancellationToken.None);

        Assert.Equal("Her er sidene.", reply.Text);
        Assert.Equal(2, model.ReceivedMessages.Count);

        List<ChatMessage> secondRound = model.ReceivedMessages[1];
        ChatMessage toolResult = secondRound.Last();

        Assert.Equal(ChatRole.Tool, toolResult.Role);
        Assert.Equal("get_portal_pages", toolResult.ToolName);
        Assert.False(string.IsNullOrWhiteSpace(toolResult.Text));
    }

    // En modell som aldri blir ferdig, stoppes etter maks antall runder.
    [Fact]
    public async Task Run_ModelNeverFinishes_StopsAfterMaxRounds()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();
        var model = new FakeChatModel(ToolCall("get_portal_pages"), alwaysRepeat: true);

        SamiReply reply = await CreateService(database, model, maxToolRounds: 3)
            .RunAsync(Context(SamiRole.Volunteer), Question("Hei"), CancellationToken.None);

        Assert.Equal(3, model.ReceivedMessages.Count);
        Assert.Contains("for mange steg", reply.Text);
    }

    // Tomt svar fra modellen gir en vennlig standardtekst, ikke en tom boble i chatten.
    [Fact]
    public async Task Run_EmptyAnswer_GivesFriendlyText()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();
        var model = new FakeChatModel(new ChatModelResponse { Text = "   " });

        SamiReply reply = await CreateService(database, model)
            .RunAsync(Context(SamiRole.Volunteer), Question("Hei"), CancellationToken.None);

        Assert.StartsWith("Beklager", reply.Text);
    }

    #endregion

    #region Verktøy per rolle

    // Modellen får bare se verktøyene rollen har lov til.
    [Fact]
    public async Task Run_Volunteer_DoesNotSeeAdminOrPublicActorTools()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();
        var model = new FakeChatModel(new ChatModelResponse { Text = "Ok." });

        await CreateService(database, model)
            .RunAsync(Context(SamiRole.Volunteer), Question("Hei"), CancellationToken.None);

        List<string> tools = model.ReceivedToolNames.Single();

        Assert.DoesNotContain("get_statistics", tools);
        Assert.DoesNotContain("find_nearby_resources", tools);
    }

    [Fact]
    public void GetDefinitions_Admin_IncludesStatistics()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();

        List<string> names =
            CreateTools(database).GetDefinitions(SamiRole.Admin).Select(tool => tool.Name).ToList();

        Assert.Contains("get_statistics", names);
    }

    // En rolle vi ikke kjenner, får ingen verktøy (trygg standard).
    [Fact]
    public void GetDefinitions_UnknownRole_GivesNoTools()
    {
        using ApplicationDbContext database = TestSupport.CreateDatabase();

        Assert.Empty(CreateTools(database).GetDefinitions((SamiRole)99));
    }

    #endregion
}
