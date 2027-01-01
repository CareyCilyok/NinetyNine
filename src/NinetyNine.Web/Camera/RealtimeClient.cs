using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Options;

namespace NinetyNine.Web.Camera;

/// <summary>Cloudflare Realtime's SFU and TURN calls, and nothing else. See <see cref="HttpRealtimeClient"/>.</summary>
public interface IRealtimeClient
{
    Task<string> NewSessionAsync(CancellationToken ct = default);

    /// <summary>Sends the camera's offer for its tracks (mid and name each); returns Cloudflare's answer.</summary>
    Task<string> PublishAsync(string sessionId, string offerSdp, IReadOnlyList<(string Mid, string TrackName)> tracks, CancellationToken ct = default);

    /// <summary>Asks for another session's tracks; returns Cloudflare's offer and the tracks' mids in this session.</summary>
    Task<(string OfferSdp, IReadOnlyList<string> Mids)> PullAsync(string sessionId, string remoteSessionId, IReadOnlyList<string> trackNames, CancellationToken ct = default);

    Task RenegotiateAsync(string sessionId, string answerSdp, CancellationToken ct = default);

    /// <summary>Stops tracks at Cloudflare. A session Cloudflare no longer knows counts as stopped.</summary>
    Task CloseAsync(string sessionId, IReadOnlyList<string> mids, CancellationToken ct = default);

    /// <summary>Short-lived TURN credentials for one browser, as the <c>iceServers</c> of an RTCPeerConnection.</summary>
    Task<JsonElement> IceServersAsync(CancellationToken ct = default);
}

/// <summary>
/// Calls Cloudflare Realtime over HTTPS with the keys from <see cref="RealtimeOptions"/>. Cloudflare's answers are
/// trusted only as far as their shape: a track carrying an error code is a failure even when the status is 200.
/// Keys and session descriptions are never logged.
/// </summary>
public sealed class HttpRealtimeClient(HttpClient http, IOptions<RealtimeOptions> options) : IRealtimeClient
{
    private const string Api = "https://rtc.live.cloudflare.com/v1";
    private static readonly TimeSpan CredentialsLast = TimeSpan.FromHours(4);   // longer than a game stays live

    private RealtimeOptions O => options.Value;

    public async Task<string> NewSessionAsync(CancellationToken ct = default)
    {
        var json = await SfuAsync(HttpMethod.Post, "/sessions/new", null, ct);
        return json["sessionId"]?.GetValue<string>() ?? throw Fail("gave no session");
    }

    public async Task<string> PublishAsync(string sessionId, string offerSdp, IReadOnlyList<(string Mid, string TrackName)> tracks, CancellationToken ct = default)
    {
        var json = await SfuAsync(HttpMethod.Post, $"/sessions/{Id(sessionId)}/tracks/new", new JsonObject
        {
            ["sessionDescription"] = new JsonObject { ["type"] = "offer", ["sdp"] = offerSdp },
            ["tracks"] = new JsonArray([.. tracks.Select(t =>
                (JsonNode)new JsonObject { ["location"] = "local", ["mid"] = t.Mid, ["trackName"] = t.TrackName })]),
        }, ct);
        TrackOk(json);
        return json["sessionDescription"]?["sdp"]?.GetValue<string>() ?? throw Fail("gave no answer");
    }

    public async Task<(string OfferSdp, IReadOnlyList<string> Mids)> PullAsync(string sessionId, string remoteSessionId, IReadOnlyList<string> trackNames, CancellationToken ct = default)
    {
        var json = await SfuAsync(HttpMethod.Post, $"/sessions/{Id(sessionId)}/tracks/new", new JsonObject
        {
            ["tracks"] = new JsonArray([.. trackNames.Select(name => (JsonNode)new JsonObject
            {
                ["location"] = "remote",
                ["sessionId"] = remoteSessionId,
                ["trackName"] = name,
            })]),
        }, ct);
        TrackOk(json);
        var offer = json["sessionDescription"]?["sdp"]?.GetValue<string>() ?? throw Fail("gave no offer");
        var mids = (json["tracks"] as JsonArray)?.Select(t => t?["mid"]?.ToString()).OfType<string>().ToList() ?? [];
        if (mids.Count != trackNames.Count) throw Fail("gave too few tracks");
        return (offer, mids);
    }

    public async Task RenegotiateAsync(string sessionId, string answerSdp, CancellationToken ct = default) =>
        await SfuAsync(HttpMethod.Put, $"/sessions/{Id(sessionId)}/renegotiate", new JsonObject
        {
            ["sessionDescription"] = new JsonObject { ["type"] = "answer", ["sdp"] = answerSdp },
        }, ct);

    public async Task CloseAsync(string sessionId, IReadOnlyList<string> mids, CancellationToken ct = default)
    {
        try
        {
            var json = await SfuAsync(HttpMethod.Put, $"/sessions/{Id(sessionId)}/tracks/close", new JsonObject
            {
                ["tracks"] = new JsonArray([.. mids.Select(mid => (JsonNode)new JsonObject { ["mid"] = mid })]),
                ["force"] = true,
            }, ct);
            TrackOk(json);
        }
        catch (RealtimeException e) when (e.Status == HttpStatusCode.NotFound) { /* already gone */ }
    }

    public async Task<JsonElement> IceServersAsync(CancellationToken ct = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post,
            $"{Api}/turn/keys/{Id(O.TurnKeyId)}/credentials/generate-ice-servers")
        {
            Content = JsonContent(new JsonObject { ["ttl"] = (int)CredentialsLast.TotalSeconds }),
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", O.TurnToken);
        var json = await SendAsync(request, ct);
        var servers = json["iceServers"] as JsonArray ?? throw Fail("gave no ICE servers");
        // Cloudflare's own advice: browsers time out on port 53, so leave those addresses out.
        foreach (var server in servers.OfType<JsonObject>())
        {
            if (server["urls"] is JsonArray urls)
            {
                foreach (var url in urls.Where(u => u?.GetValue<string>().Contains(":53") == true).ToList()) urls.Remove(url);
            }
        }
        return JsonSerializer.SerializeToElement(servers);
    }

    private async Task<JsonNode> SfuAsync(HttpMethod method, string path, JsonObject? body, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(method, $"{Api}/apps/{Id(O.AppId)}{path}");
        if (body is not null) request.Content = JsonContent(body);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", O.AppToken);
        return await SendAsync(request, ct);
    }

    private async Task<JsonNode> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        using var response = await http.SendAsync(request, ct);
        var text = await response.Content.ReadAsStringAsync(ct);
        JsonNode? json = null;
        try { json = text.Length > 0 ? JsonNode.Parse(text) : null; } catch (JsonException) { }
        if (!response.IsSuccessStatusCode)
        {
            throw new RealtimeException(response.StatusCode,
                $"Cloudflare answered {(int)response.StatusCode} {json?["errorCode"]} {json?["errorDescription"]}".Trim());
        }
        return json ?? new JsonObject();
    }

    private static void TrackOk(JsonNode json)
    {
        if (json["errorCode"] is { } code) throw Fail($"refused: {code} {json["errorDescription"]}");
        if (json["tracks"] is JsonArray tracks && tracks.OfType<JsonObject>().FirstOrDefault(t => t["errorCode"] is not null) is { } bad)
            throw Fail($"refused a track: {bad["errorCode"]} {bad["errorDescription"]}");
    }

    private static StringContent JsonContent(JsonNode body) =>
        new(body.ToJsonString(), System.Text.Encoding.UTF8, "application/json");

    /// <summary>Ids go into a path; Cloudflare's are letters, digits, - and _ only.</summary>
    private static string Id(string id) =>
        id.Length is > 0 and <= 128 && id.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_')
            ? id
            : throw Fail("id is not one of Cloudflare's");

    private static RealtimeException Fail(string what) => new(null, $"Cloudflare {what}");
}

public sealed class RealtimeException(HttpStatusCode? status, string message) : Exception(message)
{
    public HttpStatusCode? Status { get; } = status;
}
