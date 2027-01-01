namespace NinetyNine.Web.Camera;

/// <summary>
/// Cloudflare Realtime, which carries the video from a player's camera to friends watching. Section <c>Realtime</c>:
/// in production the GitLab variables CF_REALTIME_APP_ID, CF_REALTIME_APP_TOKEN, CF_TURN_KEY_ID and CF_TURN_API_TOKEN.
/// All four unset means no camera button anywhere. The tokens never leave the server.
/// </summary>
public sealed class RealtimeOptions
{
    /// <summary>The Serverless SFU app's App ID.</summary>
    public string AppId { get; set; } = "";

    /// <summary>The Serverless SFU app's API Token (the docs call it the App Secret).</summary>
    public string AppToken { get; set; } = "";

    /// <summary>The TURN Server app's Turn Token ID.</summary>
    public string TurnKeyId { get; set; } = "";

    /// <summary>The TURN Server app's API Token.</summary>
    public string TurnToken { get; set; } = "";

    public bool IsConfigured =>
        AppId.Length > 0 && AppToken.Length > 0 && TurnKeyId.Length > 0 && TurnToken.Length > 0;
}
