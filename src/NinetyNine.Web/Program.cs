using NinetyNine.Repository.Repositories;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Services;
using NinetyNine.Web.Auth;
using NinetyNine.Web.Auth.EmailSender;
using NinetyNine.Web.Components;
using ServicesIEmailSender = NinetyNine.Services.Auth.IEmailSender;

// Mock auth toggle: enabled in Development by default; never honored in
// Production regardless of config. See docs/architecture.md for the OAuth
// flow this bypasses during UX prototyping.

// Register BSON class maps before any DI wiring touches MongoDB types.
BsonConfiguration.Register();

var builder = WebApplication.CreateBuilder(args);

// ── Data Protection ───────────────────────────────────────────────────────────
// Persist the Data Protection key ring to a stable directory so auth and
// antiforgery cookies remain decryptable across container rebuilds. Without
// this, every rebuild generates a fresh key ring and all existing browser
// cookies fail to decrypt (manifests as "antiforgery token could not be
// decrypted" errors on form submission). The directory is mounted from a
// named Docker volume in docker-compose.dev.yml. SetApplicationName pins the
// keys to this app even if multiple apps share the same volume.
var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"]
    ?? (OperatingSystem.IsWindows() ? @"C:\ninetynine\keys" : "/var/ninetynine/keys");
Directory.CreateDirectory(dataProtectionKeysPath);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath))
    .SetApplicationName("NinetyNine");

// ── Razor / Blazor ────────────────────────────────────────────────────────────
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

// ── HTTP context accessor (for reading claims in Blazor server pages) ─────────
builder.Services.AddHttpContextAccessor();

// ── Cascading auth state ─────────────────────────────────────────────────────
builder.Services.AddCascadingAuthenticationState();

// ── Data + Domain ─────────────────────────────────────────────────────────────
builder.Services.AddNinetyNineRepository(builder.Configuration);
builder.Services.AddNinetyNineServices();

// Every save of a game or match tells the rail, so friends sweating it see the
// score move. These replace the plain repositories registered above.
builder.Services.AddSingleton<NinetyNine.Web.Services.Rail>();

// ── Camera (Cloudflare Realtime) ──────────────────────────────────────────────
// Video goes from a player's browser to Cloudflare and on to friends sweating; this server only decides who may
// connect. Unconfigured, there is no camera button anywhere.
builder.Services.Configure<NinetyNine.Web.Camera.RealtimeOptions>(builder.Configuration.GetSection("Realtime"));
builder.Services.AddHttpClient<NinetyNine.Web.Camera.IRealtimeClient, NinetyNine.Web.Camera.HttpRealtimeClient>(
    http => http.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<NinetyNine.Web.Camera.ICameraTables, NinetyNine.Web.Camera.SweatCameraTables>();
builder.Services.AddSingleton(sp => new NinetyNine.Web.Camera.CameraService(
    sp.GetRequiredService<NinetyNine.Web.Camera.IRealtimeClient>(),
    sp.GetRequiredService<NinetyNine.Web.Camera.ICameraTables>(),
    sp.GetRequiredService<NinetyNine.Web.Services.Rail>(),
    sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<NinetyNine.Web.Camera.RealtimeOptions>>(),
    sp.GetRequiredService<ILogger<NinetyNine.Web.Camera.CameraService>>()));
builder.Services.AddScoped<NinetyNine.Web.Services.PlayerClock>();
builder.Services.AddScoped<IGameRepository>(sp => new NinetyNine.Web.Services.RailGameRepository(
    ActivatorUtilities.CreateInstance<GameRepository>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Rail>()));
builder.Services.AddScoped<IMatchRepository>(sp => new NinetyNine.Web.Services.RailMatchRepository(
    ActivatorUtilities.CreateInstance<MatchRepository>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Rail>()));
builder.Services.AddScoped<IPlaySessionService>(sp => new NinetyNine.Web.Services.RailPlaySessionService(
    ActivatorUtilities.CreateInstance<PlaySessionService>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Rail>()));

// The same for what is waiting for a player, so the counts in the menu move at once.
builder.Services.AddScoped<IRailService>(sp => new NinetyNine.Web.Services.RailTalkService(
    ActivatorUtilities.CreateInstance<RailService>(sp),
    sp.GetRequiredService<IRailRepository>(),
    sp.GetRequiredService<NinetyNine.Web.Services.Rail>()));
builder.Services.AddSingleton<NinetyNine.Web.Services.Inbox>();
builder.Services.AddScoped<INotificationRepository>(sp => new NinetyNine.Web.Services.InboxNotificationRepository(
    ActivatorUtilities.CreateInstance<NotificationRepository>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Inbox>()));
builder.Services.AddScoped<IFriendRequestRepository>(sp => new NinetyNine.Web.Services.InboxFriendRequestRepository(
    ActivatorUtilities.CreateInstance<FriendRequestRepository>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Inbox>()));
builder.Services.AddScoped<ICommunityInvitationRepository>(sp => new NinetyNine.Web.Services.InboxInvitationRepository(
    ActivatorUtilities.CreateInstance<CommunityInvitationRepository>(sp), sp.GetRequiredService<NinetyNine.Web.Services.Inbox>()));

// ── Health checks ─────────────────────────────────────────────────────────────
builder.Services.AddHealthChecks()
    .AddCheck<MongoHealthCheck>("mongo");

// ── Authentication ────────────────────────────────────────────────────────────
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.ExpireTimeSpan = TimeSpan.FromDays(30);
        options.SlidingExpiration = true;
        options.Cookie.Name = "NinetyNine.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        // A cookie stops validating once the password it was issued under
        // changes (PasswordStamp). The Blazor circuit authenticates when it
        // connects, so an open circuit ends at its next reconnect or page load.
        options.Events.OnValidatePrincipal = NinetyNine.Web.Auth.PasswordStamp.ValidateAsync;
    });
builder.Services.AddMemoryCache();

// ── Email sender factory ──────────────────────────────────────────────────────
// Selects the Services-layer IEmailSender implementation based on Email:Provider config.
// "MailKit" = production SMTP via MailKit adapter;
// "Mock"    = in-memory test accumulator adapter;
// anything else (including "Console" or unset) = structured-log fallback adapter.
builder.Services.Configure<EmailSettings>(builder.Configuration.GetSection("Email"));
// Auth:RequireEmailVerification — see AuthOptions. Off only on the closed beta (DEF-018).
builder.Services.Configure<NinetyNine.Services.Auth.AuthOptions>(builder.Configuration.GetSection("Auth"));
// Can this deployment deliver email at all? SMTP with no host cannot. Pages
// read this to avoid promising a link that will never arrive.
builder.Services.AddOptions<NinetyNine.Services.Auth.AuthOptions>()
    .PostConfigure<IOptions<EmailSettings>>((auth, email) =>
        auth.CanSendEmail =
            !string.Equals(email.Value.Provider, "mailkit", StringComparison.OrdinalIgnoreCase)
            || !string.IsNullOrWhiteSpace(email.Value.SmtpHost));
builder.Services.AddSingleton<ServicesIEmailSender>(sp =>
{
    var settings = sp.GetRequiredService<IOptions<EmailSettings>>().Value;
    var loggerFactory = sp.GetRequiredService<ILoggerFactory>();
    return settings.Provider?.ToLowerInvariant() switch
    {
        "mailkit" => (ServicesIEmailSender)new GuardedEmailSender(
            new MailKitEmailSenderAdapter(
                new MailKitEmailSender(
                    sp.GetRequiredService<IOptions<EmailSettings>>(),
                    loggerFactory.CreateLogger<MailKitEmailSender>())),
            settings.MaxPerDay, TimeProvider.System, loggerFactory.CreateLogger<GuardedEmailSender>()),
        "mock" => new MockEmailSenderAdapter(new MockEmailSender()),
        _ => new ConsoleEmailSenderAdapter(
            new ConsoleEmailSender(loggerFactory.CreateLogger<ConsoleEmailSender>())),
    };
});

// ── Feedback mechanism ───────────────────────────────────────────────────────
// Triage authority is a list of player ids in configuration (Feedback:TriagerPlayerIds).
builder.Services.Configure<NinetyNine.Services.Feedback.FeedbackOptions>(builder.Configuration.GetSection("Feedback"));
builder.Services.PostConfigure<NinetyNine.Services.Feedback.FeedbackOptions>(o => o.MergeTriagers());
// Administrators are a list of player ids too (Admin:PlayerIds, or Admin:Admins).
builder.Services.Configure<NinetyNine.Services.Admin.AdminOptions>(builder.Configuration.GetSection("Admin"));
builder.Services.PostConfigure<NinetyNine.Services.Admin.AdminOptions>(o => o.Merge());
builder.Services.AddSingleton(new NinetyNine.Services.Feedback.BuildStamp(
    NinetyNine.Web.BuildInfo.Version, NinetyNine.Web.BuildInfo.Commit));

// ── Password hasher (PBKDF2 via ASP.NET Core Identity) ───────────────────────
builder.Services.AddScoped<IPasswordHasher<Player>, PasswordHasher<Player>>();

builder.Services.AddAuthorization();

// Its default sends the antiforgery cookie over plain HTTP even on an HTTPS site.
builder.Services.AddAntiforgery(options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);

// ── SignalR (Sprint 8 S8.1) ──────────────────────────────────────────────────
builder.Services.AddSignalR();
builder.Services.AddHostedService<NinetyNine.Web.Services.LeaderboardPollerService>();
builder.Services.AddHostedService<NinetyNine.Web.Services.HousekeepingService>();

// ── Anti-forgery ──────────────────────────────────────────────────────────────
builder.Services.AddAntiforgery();

// ── Rate limiting ─────────────────────────────────────────────────────────────
builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("auth", limiterOptions =>
    {
        limiterOptions.PermitLimit = 10;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueProcessingOrder = QueueProcessingOrder.OldestFirst;
        limiterOptions.QueueLimit = 0;
    });
    // Avatar upload/remove: each upload is a native image decode, so it gets its
    // own budget rather than sharing "auth". Like "auth", this window is global,
    // not per-user — adequate for the beta's handful of players.
    options.AddFixedWindowLimiter(NinetyNine.Web.Auth.AvatarEndpoint.RateLimitPolicy, limiterOptions =>
    {
        limiterOptions.PermitLimit = 20;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
    });
    // Feedback posts: a coarse site-wide ceiling. The per-player limits are in
    // FeedbackService, counted from the database.
    options.AddFixedWindowLimiter(NinetyNine.Web.Feedback.FeedbackEndpoints.RateLimitPolicy, limiterOptions =>
    {
        limiterOptions.PermitLimit = 60;
        limiterOptions.Window = TimeSpan.FromMinutes(1);
        limiterOptions.QueueLimit = 0;
    });
    // The pages that can make the site send an email to whoever is named on them.
    // They post to themselves, so no endpoint carries a policy: it goes by path.
    options.GlobalLimiter = AuthEndpoints.EmailLimiter();
    options.OnRejected = async (context, ct) =>
        await context.HttpContext.Response.WriteAsync("Too many tries. Wait a while and try again.", ct);
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
});

// ── HTTP logging (Development only) ──────────────────────────────────────────
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddHttpLogging(_ => { });
}

var app = builder.Build();

// ── MongoDB indexes ─────────────────────────────────────────────────────────
// Created once here, before seeding or serving, rather than in the scoped
// DbContext's constructor — which re-issued every createIndexes command on
// each request and circuit (DEF-020). Deliberately not caught: if the
// database is unreachable or rejects an index, the host must not start.
try
{
    await app.Services.EnsureNinetyNineIndexesAsync();
}
catch (Exception ex)
{
    app.Logger.LogCritical(ex,
        "Could not create MongoDB indexes. Is MongoDB reachable at the configured connection string?");
    throw;
}

// ── Owner tool: --reset-password <name-or-email> ────────────────────────────
// The beta cannot send reset emails, so a player who forgets their password
// has no self-service way back in. This issues a temporary password from the
// host and exits without starting the web server:
//
//   docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --reset-password Weatherby66
//
// The password is printed once to stdout and is not logged or stored in clear.
var resetIndex = Array.IndexOf(args, "--reset-password");
if (resetIndex >= 0)
{
    var who = resetIndex + 1 < args.Length ? args[resetIndex + 1] : "";
    using var scope = app.Services.CreateScope();
    var auth = scope.ServiceProvider.GetRequiredService<NinetyNine.Services.Auth.IAuthService>();
    var issued = await auth.IssueTemporaryPasswordAsync(who);

    if (!issued.Success)
    {
        Console.Error.WriteLine(issued.ErrorMessage);
        Environment.ExitCode = 1;
        return;
    }

    Console.WriteLine($"Temporary password for {who}: {issued.Value}");
    Console.WriteLine("Ask them to sign in and change it under Menu > Change password.");
    return;
}

// ── Owner tool: --edit-player <name> ────────────────────────────────────────
// Corrects one account from the host. A dry run unless --apply is given:
//
//   docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --edit-player george --display-name George --clear-fargo
//   ... --edit-player George --email <address>     a new address, stored as not verified, and never printed
var editIndex = Array.IndexOf(args, "--edit-player");
if (editIndex >= 0)
{
    string? After(string option)
    {
        var i = Array.IndexOf(args, option);
        return i >= 0 && i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal) ? args[i + 1] : null;
    }

    using var scope = app.Services.CreateScope();
    var applyEdit = args.Contains("--apply");
    var edited = await ActivatorUtilities.CreateInstance<NinetyNine.Services.Maintenance.PlayerEditService>(scope.ServiceProvider)
        .EditAsync(new(After("--edit-player") ?? "", After("--display-name"), args.Contains("--clear-fargo"), After("--email")), applyEdit);
    if (!edited.Success)
    {
        Console.Error.WriteLine(edited.ErrorMessage);
        Environment.ExitCode = 1;
        return;
    }

    Console.WriteLine(edited.Value!.Count == 0 ? "Nothing to change."
        : applyEdit ? "CHANGED" : "DRY RUN: nothing has been changed. Add --apply to make these changes.");
    foreach (var change in edited.Value) Console.WriteLine("  " + change);
    return;
}

// ── Owner tools: feedback ───────────────────────────────────────────────────
// Read and answer feedback from the VM. These act as the owner (a triager),
// through the same service and the same status rules as the pages; each exits
// without starting the server.
//
//   --feedback-whoami <name>            the player id to put in Feedback__TriagerPlayerIds__0
//   --feedback-list [--all]             open items (--all includes closed)
//   --feedback-show <no>                one item and its conversation
//   --feedback-reply <no> <text> [--internal]
//   --feedback-status <no> <Status> [Resolution] [--duplicate-of <no>] [--task "<text>"]
//       Status: New NeedsInfo Accepted Held Resolved Closed
//       Resolution: Fixed Answered Duplicate WontDo CannotReproduce
//       Accepted needs --task: the work, in the owner's own words.
//   --feedback-draft <no> <text>        a reply that is sent when the item is marked fixed
//   --feedback-export                   list accepted items and their tasks (hands nothing over)
//   --feedback-export <no,no> [--with-snapshot]
//                                       work orders for a coding session, on stdout
//   --feedback-fixed --commit <sha> --numbers <no,no>
//                                       run by the deploy: this build marks those items fixed
//   --feedback-sweep                    close long-resolved items and unanswered questions
if (args.Any(a => a.StartsWith("--feedback-", StringComparison.Ordinal)))
{
    using var scope = app.Services.CreateScope();
    var sp = scope.ServiceProvider;
    var feedback = sp.GetRequiredService<NinetyNine.Services.Feedback.IFeedbackService>();
    var playerRepo = sp.GetRequiredService<NinetyNine.Repository.Repositories.IPlayerRepository>();
    var owner = NinetyNine.Services.Feedback.FeedbackActor.OwnerCommandLine;

    string? Arg(string name, int offset = 1)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + offset < args.Length && !args[i + offset].StartsWith("--", StringComparison.Ordinal)
            ? args[i + offset] : null;
    }
    int Fail(string message) { Console.Error.WriteLine(message); return 1; }

    async Task<int> RunAsync()
    {
        if (args.Contains("--feedback-whoami"))
        {
            if (Arg("--feedback-whoami") is not { } name) return Fail("Usage: --feedback-whoami <display name>");
            if (await playerRepo.GetByDisplayNameAsync(name) is not { } player) return Fail("No player has that display name.");
            Console.WriteLine(player.PlayerId);
            return 0;
        }

        if (args.Contains("--feedback-list"))
        {
            var all = await feedback.ListAllAsync(owner, includeClosed: args.Contains("--all"));
            var list = all.Value ?? [];
            var names = new Dictionary<Guid, string>();
            foreach (var id in list.Select(i => i.SubmitterId).Where(i => i != Guid.Empty).Distinct())
                if (await playerRepo.GetByIdAsync(id) is { } p) names[id] = p.DisplayName;
            Console.WriteLine(NinetyNine.Services.Maintenance.FeedbackReport.List(list, names));
            return 0;
        }

        static List<int>? Numbers(string? csv)
        {
            var parts = (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var numbers = new List<int>();
            foreach (var part in parts)
            {
                if (!int.TryParse(part, out var n) || n < 1) return null;
                numbers.Add(n);
            }
            return numbers;
        }

        if (args.Contains("--feedback-export"))
        {
            if (Numbers(Arg("--feedback-export")) is not { } wanted) return Fail("Usage: --feedback-export [<no,no>] [--with-snapshot]");
            var exported = await feedback.ExportAsync(owner, wanted);
            if (exported.Value is null) return Fail(exported.ErrorMessage ?? "Failed.");

            Console.WriteLine(wanted.Count == 0
                ? NinetyNine.Services.Maintenance.FeedbackReport.ExportPreview(exported.Value)
                : NinetyNine.Services.Maintenance.FeedbackReport.WorkOrders(
                    exported.Value, marker: Guid.NewGuid().ToString("N")[..12], withSnapshot: args.Contains("--with-snapshot")));
            return 0;
        }

        if (args.Contains("--feedback-fixed"))
        {
            if (Arg("--commit") is not { } commit || Numbers(Arg("--numbers")) is not { Count: > 0 } fixedNumbers)
                return Fail("Usage: --feedback-fixed --commit <sha> --numbers <no,no>");
            var marked = await feedback.MarkFixedAsync(commit, fixedNumbers);
            if (marked.Value is null) return Fail(marked.ErrorMessage ?? "Failed.");
            Console.Write(NinetyNine.Services.Maintenance.FeedbackReport.Fixed(marked.Value));
            return 0;
        }

        if (args.Contains("--feedback-sweep"))
        {
            Console.WriteLine($"Closed {await feedback.SweepAsync()} item(s).");
            return 0;
        }

        var command = new[] { "--feedback-show", "--feedback-reply", "--feedback-draft", "--feedback-status" }.FirstOrDefault(args.Contains);
        if (command is null || !int.TryParse(Arg(command), out var number))
            return Fail("Usage: --feedback-show <no> | --feedback-reply <no> <text> [--internal] | --feedback-draft <no> <text> | --feedback-status <no> <Status> [Resolution] [--task <text>]");

        if (command is "--feedback-reply" or "--feedback-draft")
        {
            if (Arg(command, 2) is not { } text) return Fail($"Usage: {command} <no> <text>");
            var visibility = command == "--feedback-draft" ? FeedbackNoteVisibility.Draft
                : args.Contains("--internal") ? FeedbackNoteVisibility.Internal
                : FeedbackNoteVisibility.Published;
            var replied = await feedback.AddNoteAsync(owner, number, text, visibility);
            if (!replied.Success) return Fail(replied.ErrorMessage ?? "Failed.");
        }
        else if (command == "--feedback-status")
        {
            if (!Enum.TryParse<FeedbackStatus>(Arg(command, 2), ignoreCase: true, out var to))
                return Fail("Status must be one of: " + string.Join(" ", Enum.GetNames<FeedbackStatus>()));
            FeedbackResolution? resolution =
                Enum.TryParse<FeedbackResolution>(Arg(command, 3), ignoreCase: true, out var r) ? r : null;
            int? duplicateOf = int.TryParse(Arg("--duplicate-of"), out var d) ? d : null;
            var moved = await feedback.TransitionAsync(owner, number, to, resolution, duplicateOf, workOrder: Arg("--task"));
            if (!moved.Success) return Fail(moved.ErrorMessage ?? "Failed.");
        }

        var shown = await feedback.GetAsync(owner, number);
        if (shown.Value is null) return Fail(shown.ErrorMessage ?? "Not found.");
        Console.WriteLine(NinetyNine.Services.Maintenance.FeedbackReport.Show(shown.Value));
        return 0;
    }

    Environment.ExitCode = await RunAsync();
    return;
}

// ── Owner tools: --inventory and --backup <directory> ───────────────────────
// Both leave the data alone. --inventory prints what is in the database
// (accounts by kind, the games of real players, venues, communities).
// --backup copies every collection to <directory> as mongorestore-compatible
// .bson files. Like --reset-password, each exits without starting the server:
//
//   docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --inventory
//   docker exec ninetynine-web-1 dotnet NinetyNine.Web.dll --backup /tmp/nn-backup
if (args.Contains("--inventory") || args.Contains("--backup"))
{
    using var scope = app.Services.CreateScope();
    var maintenance = scope.ServiceProvider
        .GetRequiredService<NinetyNine.Services.Maintenance.SiteMaintenanceService>();

    var backupIndex = Array.IndexOf(args, "--backup");
    if (backupIndex >= 0)
    {
        var directory = backupIndex + 1 < args.Length ? args[backupIndex + 1] : "";
        if (string.IsNullOrWhiteSpace(directory) || directory.StartsWith("--", StringComparison.Ordinal))
        {
            Console.Error.WriteLine("Usage: --backup <directory>");
            Environment.ExitCode = 1;
            return;
        }

        var backup = await maintenance.BackupAsync(directory);
        Console.WriteLine($"Backup written to {backup.Directory} ({backup.Bytes:N0} bytes)");
        foreach (var (name, count) in backup.DocumentCounts)
            Console.WriteLine($"  {name,-28} {count,7}");
    }

    if (args.Contains("--inventory"))
    {
        Console.WriteLine(NinetyNine.Services.Maintenance.SiteMaintenanceService.Render(
            await maintenance.GetInventoryAsync()));
    }

    return;
}

// ── Owner tool: --prune ─────────────────────────────────────────────────────
// Removes accounts and everything hanging off them. A DRY RUN unless --apply
// is given: it prints exactly what would be removed and handed over, and
// changes nothing. Take a --backup first.
//
//   --prune                      the mock roster (add --keep-mock to leave it)
//   --remove a,b                 further accounts to remove
//   --successor X                account that takes over from --inherit-from
//   --inherit-from Y             a removed account whose communities,
//                                memberships, friendships and venues pass to X
//   --clear-games a,b            delete the games of accounts that stay
//   --own-venue "Name"           hand a venue to X (repeatable)
//   --apply                      do it
if (args.Contains("--prune"))
{
    static string? Value(string[] a, string name)
    {
        var i = Array.IndexOf(a, name);
        return i >= 0 && i + 1 < a.Length && !a[i + 1].StartsWith("--", StringComparison.Ordinal) ? a[i + 1] : null;
    }
    static IReadOnlyList<string> List(string[] a, string name) =>
        (Value(a, name) ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    var ownVenues = new List<string>();
    for (int i = 0; i < args.Length - 1; i++)
        if (args[i] == "--own-venue") ownVenues.Add(args[i + 1]);

    var pruneRequest = new NinetyNine.Services.Maintenance.PruneRequest(
        RemoveMock: !args.Contains("--keep-mock"),
        RemoveAccounts: List(args, "--remove"),
        Successor: Value(args, "--successor"),
        InheritFrom: Value(args, "--inherit-from"),
        ClearGamesOf: List(args, "--clear-games"),
        OwnVenues: ownVenues);

    using var scope = app.Services.CreateScope();
    var prune = scope.ServiceProvider.GetRequiredService<NinetyNine.Services.Maintenance.SitePruneService>();
    var prunePlan = await prune.PlanAsync(pruneRequest);
    var apply = args.Contains("--apply");

    if (apply && !prunePlan.IsValid)
    {
        Console.WriteLine(NinetyNine.Services.Maintenance.SitePruneService.Render(prunePlan, applied: false));
        Console.Error.WriteLine("Not applied: the plan has problems.");
        Environment.ExitCode = 1;
        return;
    }

    if (apply) await prune.ApplyAsync(prunePlan);

    Console.WriteLine(NinetyNine.Services.Maintenance.SitePruneService.Render(prunePlan, applied: apply));
    if (!apply) Console.WriteLine("Dry run only. Re-run with --apply to make these changes.");
    return;
}

// ── Startup seeding ─────────────────────────────────────────────────────────
// Seed:Mode controls what gets written:
//   "Production"  — real venues only (default for prod deployments).
//   "Development" — full mock dataset (default in appsettings.Development.json).
//   "Beta"        — public venues + the named friends-and-family accounts; no mock data.
// The Auth:Mock:Enabled flag is independent — it gates the mock auth endpoints,
// not the seeder. They were coupled before v0.7.0; now they're separate
// concerns. Setting Seed:Mode=None (or any unknown value) is treated as None
// and the seeder is skipped entirely.
var seedModeRaw = builder.Configuration["Seed:Mode"] ?? "Production";
if (Enum.TryParse<SeedMode>(seedModeRaw, ignoreCase: true, out var seedMode))
{
    using var scope = app.Services.CreateScope();
    var seeder = scope.ServiceProvider.GetRequiredService<IDataSeeder>();
    try
    {
        await seeder.SeedAsync(seedMode);
    }
    catch (Exception ex)
    {
        var logger = scope.ServiceProvider.GetRequiredService<ILogger<Program>>();
        logger.LogWarning(ex,
            "Data seeder failed in {Mode} mode (continuing). Is MongoDB reachable at the configured connection string?",
            seedMode);
    }
}
else
{
    var logger = app.Services.GetRequiredService<ILogger<Program>>();
    logger.LogInformation(
        "Seed:Mode = '{Mode}' is not Production/Development — seeder skipped.",
        seedModeRaw);
}

// ── Security headers ──────────────────────────────────────────────────────────
// The webfont hosts are listed explicitly. App.razor links Archivo / Manrope /
// JetBrains Mono from Google Fonts, and the previous policy silently blocked
// both halves of that: the stylesheet fell under style-src (which was 'self'
// only) and the font files fell through to default-src. The browser logged a
// CSP violation and the app rendered in OS default faces — the exact symptom
// the webfonts were added to fix, with no visible error.
//
// Vendoring the .woff2 files under wwwroot/lib (as SignalR already is) would
// let both entries come back out and drops the third-party dependency on a
// page-render path. Worth doing; it needs the binaries committed.
app.Use(async (context, next) =>
{
    context.Response.Headers["Content-Security-Policy"] =
        "default-src 'self'; " +
        "img-src 'self' data:; " +
        "style-src 'self' 'unsafe-inline' https://fonts.googleapis.com; " +
        "font-src 'self' https://fonts.gstatic.com; " +
        // Forms may only post back here, the page cannot be re-based or
        // framed, and there are no plugins. Player-written feedback is shown
        // as text; these are the backstop if that ever slips.
        "form-action 'self'; base-uri 'self'; frame-ancestors 'none'; object-src 'none';";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    // Camera and microphone for this site's own pages only: the microphone when a player turns the camera's Sound on.
    context.Response.Headers["Permissions-Policy"] = "camera=(self), microphone=(self), geolocation=()";
    await next();
});

if (!app.Environment.IsDevelopment())
{
    // createScopeForErrors: render /Error in a fresh DI scope, as the Blazor
    // template does, so it never reuses the failed request's services.
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
}

if (app.Environment.IsDevelopment())
{
    app.UseHttpLogging();
}

// MapStaticAssets is the .NET 9+ replacement for UseStaticFiles: it serves
// build-time assets from the fingerprinted static-web-assets manifest, and it
// is what serves `_framework/blazor.web.js`.
//
// This is not cosmetic. While the app targeted net8.0 but ran on a .NET 10
// runtime via DOTNET_ROLL_FORWARD (the only way to start it here, since no
// .NET 8 runtime is installed), UseStaticFiles alone did NOT serve that
// script — it 404'd, window.Blazor stayed undefined, the circuit never
// connected, and EVERY interactive page silently degraded to dead markup.
// Nothing threw; the pages rendered and no control worked.
//
// Docker was unaffected because it pins aspnet:8.0-alpine, a real .NET 8
// runtime. Now that every project targets net10.0 this is simply correct.
app.MapStaticAssets();
app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// ── Health check ──────────────────────────────────────────────────────────────
app.MapHealthChecks("/healthz");

// Which build is this? The deploy smoke test compares "commit" with the commit
// it just built; "fixed in the version you're running" needs the same fact.
// Anonymous on purpose: the repository is public, so the commit is not a secret.
app.MapGet("/version", () => Results.Json(new
{
    version = NinetyNine.Web.BuildInfo.Version,
    commit = NinetyNine.Web.BuildInfo.Commit,
})).AllowAnonymous();

// ── Feedback triagers ─────────────────────────────────────────────────────────
// Triage authority is Feedback:TriagerPlayerIds. In Development only, display
// names (Feedback:DevTriagerDisplayNames) are also accepted and resolved here,
// because seeded players get fresh ids in every new database. Never honored
// outside Development: a display name can be re-registered by someone else.
{
    var feedbackOptions = app.Services
        .GetRequiredService<IOptions<NinetyNine.Services.Feedback.FeedbackOptions>>().Value;
    if (app.Environment.IsDevelopment() && feedbackOptions.DevTriagerDisplayNames.Count > 0)
    {
        using var scope = app.Services.CreateScope();
        var playerRepository = scope.ServiceProvider
            .GetRequiredService<NinetyNine.Repository.Repositories.IPlayerRepository>();
        foreach (var name in feedbackOptions.DevTriagerDisplayNames)
        {
            try
            {
                if (await playerRepository.GetByDisplayNameAsync(name) is { } triager
                    && !feedbackOptions.TriagerPlayerIds.Contains(triager.PlayerId))
                {
                    feedbackOptions.TriagerPlayerIds.Add(triager.PlayerId);
                }
            }
            catch (Exception ex)
            {
                app.Logger.LogWarning(ex, "Could not resolve the development feedback triager {Name}", name);
            }
        }
    }

    // Administrators by display name, in Development only, for the same reason.
    var adminOptions = app.Services.GetRequiredService<IOptions<NinetyNine.Services.Admin.AdminOptions>>().Value;
    if (app.Environment.IsDevelopment() && adminOptions.DevAdminDisplayNames.Count > 0)
    {
        using var scope = app.Services.CreateScope();
        var playerRepository = scope.ServiceProvider
            .GetRequiredService<NinetyNine.Repository.Repositories.IPlayerRepository>();
        foreach (var name in adminOptions.DevAdminDisplayNames)
        {
            try
            {
                if (await playerRepository.GetByDisplayNameAsync(name) is { } admin
                    && !adminOptions.PlayerIds.Contains(admin.PlayerId))
                {
                    adminOptions.PlayerIds.Add(admin.PlayerId);
                }
            }
            catch (Exception ex)
            {
                app.Logger.LogWarning(ex, "Could not resolve the development administrator {Name}", name);
            }
        }
    }

    if (feedbackOptions.TriagerPlayerIds.Count == 0)
    {
        app.Logger.LogWarning(
            "No feedback triager is configured (Feedback:TriagerPlayerIds). Feedback can be submitted but nobody is told.");
    }

    // Housekeeping once per start (so at least once per deploy): close items
    // resolved long ago and questions nobody answered. Never fatal.
    try
    {
        using var scope = app.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<NinetyNine.Services.Feedback.IFeedbackService>().SweepAsync();
    }
    catch (Exception ex)
    {
        app.Logger.LogWarning(ex, "The feedback sweep failed (continuing)");
    }
}

// ── Auth endpoints ────────────────────────────────────────────────────────────
AuthEndpoints.Map(app);
// Mock auth is independent of seed mode — gating it requires both
// IsDevelopment() AND the explicit Auth:Mock:Enabled flag in
// appsettings.Development.json. Production deployments never expose these.
var mockAuthEnabled = app.Environment.IsDevelopment()
    && builder.Configuration.GetValue<bool>("Auth:Mock:Enabled");
if (mockAuthEnabled)
{
    MockAuthEndpoints.Map(app);
    app.Logger.LogWarning(
        "Mock auth is ENABLED. Do not run with this configuration in production.");
}

// ── Avatar endpoint ───────────────────────────────────────────────────────────
AvatarEndpoint.Map(app);

// ── Feedback endpoints ────────────────────────────────────────────────────────
NinetyNine.Web.Feedback.FeedbackEndpoints.MapFeedbackEndpoints(app);

// ── SignalR (Sprint 8 S8.1) ───────────────────────────────────────────────────
app.MapHub<NinetyNine.Web.Hubs.NotificationHub>("/hubs/notifications");

// ── Blazor ────────────────────────────────────────────────────────────────────
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

app.Run();
