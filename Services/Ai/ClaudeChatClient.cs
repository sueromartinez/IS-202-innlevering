/*
    ClaudeChatClient.cs – snakker med Claude API

    Hva filen gjør: Sender systemprompt, meldinger og verktøy til Claude API over HTTPS, og gjør
    svaret (tekst og verktøykall) om til vårt format. API-nøkkelen leses fra ANTHROPIC_API_KEY i
    .env og står aldri i koden eller i Git.
*/

using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace FirstWebAppInDocker.Services.Ai;

/*
    Snakker med Claude via Anthropics Messages API.
    Aktiveres med "Sami:Provider": "Claude" og en API-nøkkel i
    miljøvariabelen ANTHROPIC_API_KEY (eller Sami:Claude:ApiKey).

    API-nøkkelen ligger bare på serveren og sendes aldri til nettleseren.
*/
public class ClaudeChatClient : IChatModelClient
{
    #region Felt og konstruktør

    // Versjonen av Anthropics API vi bruker. Den sendes med i hver forespørsel.
    private const string ApiVersion = "2023-06-01";

    private readonly HttpClient _httpClient;

    private readonly SamiOptions.ClaudeSettings _settings;

    // API-nøkkelen. Den leses fra miljøvariabelen og står aldri i koden.
    private readonly string? _apiKey;

    public ClaudeChatClient(
        HttpClient httpClient,
        IOptions<SamiOptions> options,
        IConfiguration configuration)
    {
        _settings = options.Value.Claude;

        // Bruker nøkkelen fra Sami-innstillingene hvis den finnes, ellers ANTHROPIC_API_KEY.
        _apiKey =
            string.IsNullOrWhiteSpace(_settings.ApiKey)
                ? configuration["ANTHROPIC_API_KEY"]
                : _settings.ApiKey;

        _httpClient = httpClient;

        // Alle kall går til Anthropics servere.
        _httpClient.BaseAddress = new Uri("https://api.anthropic.com/");
        _httpClient.Timeout = TimeSpan.FromSeconds(_settings.TimeoutSeconds);
    }

    #endregion

    #region Kall til Claude

    public async Task<ChatModelResponse> CompleteAsync(
        string systemPrompt,
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ChatToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        /*
            Uten nøkkel: brukeren får "Sami er ikke tilgjengelig", og resten av portalen virker
            som vanlig.
        */
        if (string.IsNullOrWhiteSpace(_apiKey))
        {
            throw new ChatModelUnavailableException(
                "Claude er valgt, men ANTHROPIC_API_KEY er ikke satt.");
        }

        // JSON-en Claude forventer. Her står systemprompten i et eget felt, ikke som en melding.
        JsonObject body = new JsonObject
        {
            ["model"] = _settings.Model,
            ["max_tokens"] = _settings.MaxTokens,
            ["system"] = systemPrompt,
            ["messages"] = BuildMessages(messages)
        };

        // Uten verktøy (f.eks. situasjonsrapporten) sendes feltet ikke med.
        if (tools.Count > 0)
        {
            body["tools"] = BuildTools(tools);
        }

        // Bygger forespørselen for hånd, fordi vi må legge til egne headere.
        using HttpRequestMessage request = new HttpRequestMessage(HttpMethod.Post, "v1/messages")
        {
            Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json")
        };

        // API-nøkkelen sendes i en header.
        request.Headers.Add("x-api-key", _apiKey);
        request.Headers.Add("anthropic-version", ApiVersion);

        HttpResponseMessage response;

        try
        {
            // Sender til Claude og venter på svar.
            response = await _httpClient.SendAsync(request, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            throw new ChatModelUnavailableException("Fikk ikke kontakt med Claude API.", exception);
        }

        // Feilkode, for eksempel feil nøkkel (401) eller for mange kall (429).
        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);

            throw new ChatModelUnavailableException(
                $"Claude API svarte med {(int)response.StatusCode}: {error}");
        }

        using JsonDocument document =
            await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

        StringBuilder text = new StringBuilder();
        List<ChatToolCall> toolCalls = new List<ChatToolCall>();

        // Claude svarer med en liste av blokker. Hver blokk er enten tekst eller et verktøykall.
        foreach (JsonElement block in document.RootElement.GetProperty("content").EnumerateArray())
        {
            string? type = block.GetProperty("type").GetString();

            // Tekstblokker settes sammen til ett svar.
            if (type == "text")
            {
                text.Append(block.GetProperty("text").GetString());
            }
            // Modellen vil bruke et verktøy. Vi tar vare på navnet og hva det skal brukes med.
            else if (type == "tool_use")
            {
                toolCalls.Add(new ChatToolCall
                {
                    Id = block.GetProperty("id").GetString() ?? string.Empty,
                    Name = block.GetProperty("name").GetString() ?? string.Empty,
                    Arguments = block.GetProperty("input").Clone()
                });
            }
        }

        return new ChatModelResponse
        {
            // Oversetter til vår felles svartype.
            Text = text.Length > 0 ? text.ToString() : null,
            ToolCalls = toolCalls
        };
    }

    #endregion

    #region Hjelpemetoder

    /*
        Claude krever at verktøysvar sendes som "tool_result"-blokker
        i en brukermelding, rett etter meldingen med "tool_use".
    */
    private static JsonArray BuildMessages(IReadOnlyList<ChatMessage> messages)
    {
        JsonArray result = new JsonArray();

        // Verktøysvar samles her til de kan sendes samlet i én brukermelding.
        JsonArray? pendingToolResults = null;

        foreach (ChatMessage message in messages)
        {
            if (message.Role == ChatRole.Tool)
            {
                // ??= betyr: lag listen hvis den ikke finnes ennå.
                pendingToolResults ??= new JsonArray();

                pendingToolResults.Add(new JsonObject
                {
                    ["type"] = "tool_result",
                    ["tool_use_id"] = message.ToolCallId,
                    ["content"] = message.Text ?? string.Empty
                });

                continue;
            }

            // Neste melding er ikke et verktøysvar, så de samlede svarene sendes først.
            if (pendingToolResults is not null)
            {
                result.Add(new JsonObject { ["role"] = "user", ["content"] = pendingToolResults });
                pendingToolResults = null;
            }

            // Vanlig melding fra brukeren.
            if (message.Role == ChatRole.User)
            {
                result.Add(new JsonObject
                {
                    ["role"] = "user",
                    ["content"] = message.Text ?? string.Empty
                });
            }
            else
            {
                // Melding fra modellen: tekst og eventuelle verktøykall, som blokker.
                JsonArray content = new JsonArray();

                if (!string.IsNullOrWhiteSpace(message.Text))
                {
                    content.Add(new JsonObject { ["type"] = "text", ["text"] = message.Text });
                }

                foreach (ChatToolCall call in message.ToolCalls)
                {
                    content.Add(new JsonObject
                    {
                        ["type"] = "tool_use",
                        ["id"] = call.Id,
                        ["name"] = call.Name,
                        ["input"] = JsonNode.Parse(call.Arguments.GetRawText())
                    });
                }

                if (content.Count > 0)
                {
                    result.Add(new JsonObject { ["role"] = "assistant", ["content"] = content });
                }
            }
        }

        if (pendingToolResults is not null)
        {
            result.Add(new JsonObject { ["role"] = "user", ["content"] = pendingToolResults });
        }

        return result;
    }

    private static JsonArray BuildTools(IReadOnlyList<ChatToolDefinition> tools)
    {
        JsonArray result = new JsonArray();

        foreach (ChatToolDefinition tool in tools)
        {
            result.Add(new JsonObject
            {
                ["name"] = tool.Name,
                ["description"] = tool.Description,
                /*
                    Claude kaller argumentbeskrivelsen input_schema. DeepClone tar en kopi, fordi en
                    JsonNode bare kan ha én forelder.
                */
                ["input_schema"] = tool.Parameters.DeepClone()
            });
        }

        return result;
    }

    #endregion
}
