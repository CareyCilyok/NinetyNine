using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace NinetyNine.Web.Hubs;

/// <summary>
/// Server to browser messages for pages without a circuit of their own.
/// One message: <c>ReceiveLeaderboardUpdate()</c>, which tells an open
/// leaderboard to refresh. Unread counts reach the menu over its circuit
/// instead: see <see cref="NinetyNine.Web.Services.Inbox"/>.
/// </summary>
[Authorize]
public sealed class NotificationHub : Hub;
