/*
    OllamaChatClient.cs – lokal AI-modell

    Hva filen gjør: Samme jobb som ClaudeChatClient, men mot Ollama som kjører på egen maskin
    (gratis, ingen data sendes ut). Var førstevalget vårt. Vi byttet til Claude fordi den lokale
    modellen var treg og gjorde flere feil, men beholdt den som alternativ.
*/

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace FirstWebAppInDocker.Services.Ai;

/*
    Snakker med en lokal språkmodell via Ollama (https://ollama.com).
    Gratis, ingen API-nøkkel, og ingen data forlater maskinen.

    Bruker Ollamas /api/chat med verktøy (tool calling).
*/
public class OllamaChatClient : IChatModelClient
{
    #region Felt og konstruktør

    // Begrep: HttpClient sender forespørsler til andre nettjenester, her til Ollama-containeren.
    private readonly HttpClient _httpClient;

    private readonly SamiOptions.OllamaSettings _settings;

    public OllamaChatClient(HttpClient httpClient, IOptions<SamiOptions> options)
    {
        _settings = options.Value.Ollama;

        _httpClient = httpClient;

        // Alle kall går til denne adressen, for eksempel http://ollama:11434/.
        _httpClient.BaseAddress = new Uri(_settings.BaseUrl.TrimEnd('/') + "/");
        _httpClient.Timeout = TimeSpan.FromSeconds(_settings.TimeoutSeconds);
    }

    #endregion

    #region Kall til Ollama

    public async Task<ChatModelResponse> CompleteAsync(
        string systemPrompt,
        IReadOnlyList<ChatMessage> messages,
        IReadOnlyList<ChatToolDefinition> tools,
        CancellationToken cancellationToken)
    {
        // Bygger JSON-en Ollama forventer: modell, meldinger og innstillinger.
        JsonObject body = new JsonObject
        {
            ["model"] = _settings.Model,
            // false betyr at vi vil ha hele svaret på én gang, ikke ord for ord.
            ["stream"] = false,
            ["messages"] = BuildMessages(systemPrompt, messages),
            // Lav temperatur gir mer forutsigbare svar og verktøykall.
            ["options"] = new JsonObject { ["temperature"] = 0.2 }
        };

        // Uten verktøy (f.eks. situasjonsrapporten) sendes feltet ikke med.
        if (tools.Count > 0)
        {
            body["tools"] = BuildTools(tools);
        }

        HttpResponseMessage response;

        try
        {
            // Sender forespørselen til Ollama og venter på svaret.
            response = await _httpClient.PostAsJsonAsync("api/chat", body, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException)
        {
            /*
                Ollama svarer ikke (container nede eller timeout). Vi kaster vår egen feiltype, så
                controlleren kan vise «Sami er ikke tilgjengelig».
            */
            throw new ChatModelUnavailableException(
                "Fikk ikke kontakt med den lokale språkmodellen (Ollama).", exception);
        }

        // Ollama svarte, men med en feilkode, for eksempel fordi modellen ikke er lastet ned ennå.
        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);

            throw new ChatModelUnavailableException(
                $"Ollama svarte med {(int)response.StatusCode}: {error}");
        }

        // Leser JSON-svaret fra Ollama.
        using JsonDocument document =
            await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);

        // Svaret ligger i feltet message.
        JsonElement message = document.RootElement.GetProperty("message");

        // Teksten til brukeren, hvis det finnes noen.
        string? text =
            message.TryGetProperty("content", out JsonElement content)
                ? content.GetString()
                : null;

        List<ChatToolCall> toolCalls = new List<ChatToolCall>();

        // Vil modellen bruke verktøy, ligger de i tool_calls.
        if (message.TryGetProperty("tool_calls", out JsonElement calls)
            && calls.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement call in calls.EnumerateArray())
            {
                JsonElement function = call.GetProperty("function");

                toolCalls.Add(new ChatToolCall
                {
                    // Ollama gir ikke alltid en ID, så vi lager en selv.
                    Id = "call_" + Guid.NewGuid().ToString("N")[..12],
                    // Navnet på verktøyet modellen vil bruke.
                    Name = function.GetProperty("name").GetString() ?? string.Empty,
                    Arguments = ReadArguments(function)
                });
            }
        }

        /*
            Oversetter Ollama-svaret til vår felles type, så resten av koden ikke trenger å vite at
            det var Ollama.
        */
        return new ChatModelResponse
        {
            Text = text,
            ToolCalls = toolCalls
        };
    }

    #endregion

    #region Hjelpemetoder

    private static JsonArray BuildMessages(string systemPrompt, IReadOnlyList<ChatMessage> messages)
    {
        JsonArray result = new JsonArray
        {
            // Ollama vil ha systemprompten som første melding, med rollen system.
            new JsonObject { ["role"] = "system", ["content"] = systemPrompt }
        };

        foreach (ChatMessage message in messages)
        {
            // Oversetter hver melding til Ollama sitt format, ut fra hvem som skrev den.
            switch (message.Role)
            {
                case ChatRole.User:
                    result.Add(new JsonObject
                    {
                        ["role"] = "user",
                        ["content"] = message.Text ?? string.Empty
                    });
                    break;

                case ChatRole.Assistant:
                    JsonObject assistant = new JsonObject
                    {
                        ["role"] = "assistant",
                        ["content"] = message.Text ?? string.Empty
                    };

                    if (message.ToolCalls.Count > 0)
                    {
                        JsonArray calls = new JsonArray();

                        foreach (ChatToolCall call in message.ToolCalls)
                        {
                            calls.Add(new JsonObject
                            {
                                ["function"] = new JsonObject
                                {
                                    ["name"] = call.Name,
                                    ["arguments"] = JsonNode.Parse(call.Arguments.GetRawText())
                                }
                            });
                        }

                        assistant["tool_calls"] = calls;
                    }

                    result.Add(assistant);
                    break;

                // Svaret fra et verktøy vi kjørte i C#.
                case ChatRole.Tool:
                    // Hvert verktøy beskrives med navn, beskrivelse og hvilke argumenter det tar.
                    result.Add(new JsonObject
                    {
                        ["role"] = "tool",
                        ["tool_name"] = message.ToolName,
                        ["content"] = message.Text ?? string.Empty
                    });
                    break;
            }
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
                ["type"] = "function",
                ["function"] = new JsonObject
                {
                    ["name"] = tool.Name,
                    ["description"] = tool.Description,
                    // DeepClone fordi en JsonNode bare kan ha én forelder.
                    ["parameters"] = tool.Parameters.DeepClone()
                }
            });
        }

        return result;
    }

    /*
        Ollama sender vanligvis argumentene som et objekt,
        men enkelte modeller sender dem som en JSON-tekst.
    */
    private static JsonElement ReadArguments(JsonElement function)
    {
        // Ingen argumenter: bruk et tomt JSON-objekt.
        if (!function.TryGetProperty("arguments", out JsonElement arguments))
        {
            return JsonDocument.Parse("{}").RootElement.Clone();
        }

        // Argumentene kom som tekst. Vi prøver å lese teksten som JSON.
        if (arguments.ValueKind == JsonValueKind.String)
        {
            try
            {
                return JsonDocument.Parse(arguments.GetString() ?? "{}").RootElement.Clone();
            }
            catch (JsonException)
            {
                return JsonDocument.Parse("{}").RootElement.Clone();
            }
        }

        // Clone tar en kopi, fordi originalen forsvinner når JsonDocument ryddes bort.
        return arguments.Clone();
    }

    #endregion
}
