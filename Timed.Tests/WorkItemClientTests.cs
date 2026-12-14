using System.Net;
using System.Text;
using Timed.Core;
using Timed.Core.DevOps;

namespace Timed.Tests;

public class WorkItemClientTests
{
    private sealed class Fake(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
    {
        private int next;
        public List<(string Url, string Body, string? Auth)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Requests.Add((request.RequestUri!.ToString(), await request.Content!.ReadAsStringAsync(cancel), request.Headers.Authorization?.ToString()));
            var (status, body) = replies[next++];
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static readonly WorkItemQuery Query = new("my org", "It's", ["User Story", "Bug"], OnlyMine: true);

    [Fact]
    public async Task Reads_open_items()
    {
        var fake = new Fake(
            (HttpStatusCode.OK, """{"workItems":[{"id":7,"url":"x"},{"id":8,"url":"x"}]}"""),
            (HttpStatusCode.OK, """
                {"count":2,"value":[
                  {"id":7,"fields":{"System.Title":"Chart","System.WorkItemType":"User Story","System.State":"Active"}},
                  {"id":8,"fields":{"System.Title":"Old","System.WorkItemType":"Bug","System.State":"Closed - As Designed"}}]}
                """));
        using var client = new WorkItemClient("secret", fake);
        var item = Assert.Single(await client.GetOpenItems(Query, TestContext.Current.CancellationToken));
        Assert.Equal((7, "Chart", "User Story", "Active"), (item.Id, item.Title, item.Type, item.State));
        Assert.StartsWith("https://dev.azure.com/my org/_apis/wit/wiql", fake.Requests[0].Url);
        Assert.Equal("Basic " + Convert.ToBase64String(":secret"u8), fake.Requests[0].Auth);
    }

    [Fact]
    public void Query_is_built_from_the_settings()
    {
        string wiql = WorkItemClient.Wiql(Query);
        Assert.Contains("[System.TeamProject] = 'It''s'", wiql);
        Assert.Contains("[System.WorkItemType] IN ('User Story', 'Bug')", wiql);
        Assert.Contains("@Me", wiql);
    }

    [Theory]
    [InlineData(HttpStatusCode.Redirect, "access token")]
    [InlineData(HttpStatusCode.Unauthorized, "access token")]
    [InlineData(HttpStatusCode.Forbidden, "Work Items (Read)")]
    [InlineData(HttpStatusCode.NotFound, "organisation")]
    [InlineData(HttpStatusCode.BadRequest, "Bad query")]
    [InlineData(HttpStatusCode.OK, "Couldn't reach")] // A web page instead of JSON
    public async Task Failures_are_explained(HttpStatusCode status, string expected)
    {
        using var client = new WorkItemClient("secret", new Fake((status, status == HttpStatusCode.OK ? "<html>" : """{"message":"Bad query"}""")));
        var error = await Assert.ThrowsAsync<TrackerException>(() => client.GetOpenItems(Query, TestContext.Current.CancellationToken));
        Assert.Contains(expected, error.Message);
    }
}
