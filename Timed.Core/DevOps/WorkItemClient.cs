using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Timed.Core.Data;

namespace Timed.Core.DevOps;

public record WorkItemQuery(string Organisation, string Project, IReadOnlyList<string> Types, bool OnlyMine);

/// <summary>Reads open work items from Azure DevOps. It only ever reads, so the token needs just Work Items (Read).</summary>
public sealed class WorkItemClient : IDisposable
{
    private const int MaxItems = 1000;
    private const int BatchSize = 200; // The most Azure DevOps returns at once.
    private static readonly string[] FinishedStates = ["Closed", "Done", "Completed", "Removed"];

    private readonly HttpClient http;

    public WorkItemClient(string token, HttpMessageHandler? handler = null)
    {
        // A bad token gets redirected to a sign-in page, so don't follow redirects.
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri("https://dev.azure.com/"),
            Timeout = TimeSpan.FromSeconds(30),
        };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.ASCII.GetBytes($":{token}")));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
    }

    public async Task<List<WorkItem>> GetOpenItems(WorkItemQuery query, CancellationToken cancel = default)
    {
        string api = $"{Uri.EscapeDataString(query.Organisation.Trim())}/_apis/wit";
        var found = await Post<QueryResult>($"{api}/wiql?$top={MaxItems}&api-version=7.1", new { query = Wiql(query) }, cancel);

        var items = new List<WorkItem>();
        foreach (int[] ids in found.WorkItems.Select(w => w.Id).Chunk(BatchSize))
        {
            var batch = await Post<BatchResult>($"{api}/workitemsbatch?api-version=7.1", new
            {
                ids,
                fields = new[] { "System.Title", "System.WorkItemType", "System.State" },
                errorPolicy = "omit",
            }, cancel);
            items.AddRange(batch.Value.OfType<ItemResult>().Select(i => new WorkItem
            {
                Id = i.Id,
                Title = i.Fields.Title,
                Type = i.Fields.Type,
                State = i.Fields.State,
            }));
        }

        // Teams add their own variations, such as "Closed - As Designed".
        return items.FindAll(i => !FinishedStates.Any(s => i.State.StartsWith(s, StringComparison.OrdinalIgnoreCase)));
    }

    internal static string Wiql(WorkItemQuery query)
    {
        var where = new List<string> { $"[System.State] NOT IN ({List(FinishedStates)})" };
        if (query.Types.Count > 0)
        {
            where.Add($"[System.WorkItemType] IN ({List(query.Types)})");
        }
        if (!string.IsNullOrWhiteSpace(query.Project))
        {
            where.Add($"[System.TeamProject] = {Quote(query.Project.Trim())}");
        }
        if (query.OnlyMine)
        {
            where.Add("[System.AssignedTo] = @Me");
        }
        return $"SELECT [System.Id] FROM WorkItems WHERE {string.Join(" AND ", where)} ORDER BY [System.ChangedDate] DESC";
    }

    private static string List(IEnumerable<string> values) => string.Join(", ", values.Select(Quote));
    private static string Quote(string value) => $"'{value.Replace("'", "''")}'";

    private async Task<T> Post<T>(string url, object body, CancellationToken cancel)
    {
        try
        {
            using var response = await http.PostAsJsonAsync(url, body, cancel);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Redirect or HttpStatusCode.NonAuthoritativeInformation)
            {
                throw new TrackerException("Azure DevOps didn't accept the access token. It may have expired, or be for another organisation.");
            }
            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                throw new TrackerException("The access token isn't allowed to read work items. It needs the Work Items (Read) scope.");
            }
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                throw new TrackerException("Azure DevOps can't find that organisation.");
            }
            if (!response.IsSuccessStatusCode)
            {
                string? message = (await response.Content.ReadFromJsonAsync<ErrorResult>(cancel))?.Message;
                throw new TrackerException($"Azure DevOps returned an error: {message ?? response.ReasonPhrase}");
            }
            return await response.Content.ReadFromJsonAsync<T>(cancel)
                ?? throw new TrackerException("Azure DevOps returned an empty reply.");
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException || ex is TaskCanceledException && !cancel.IsCancellationRequested)
        {
            throw new TrackerException($"Couldn't reach Azure DevOps: {ex.Message}");
        }
    }

    public void Dispose() => http.Dispose();

    private record QueryResult(List<IdResult> WorkItems);
    private record IdResult(int Id);
    private record BatchResult(List<ItemResult?> Value);
    private record ItemResult(int Id, ItemFields Fields);
    private record ItemFields(
        [property: JsonPropertyName("System.Title")] string Title,
        [property: JsonPropertyName("System.WorkItemType")] string Type,
        [property: JsonPropertyName("System.State")] string State);
    private record ErrorResult(string? Message);
}
