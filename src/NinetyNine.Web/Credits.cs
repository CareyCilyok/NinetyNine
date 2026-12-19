namespace NinetyNine.Web;

/// <summary>One source the app draws on.</summary>
/// <param name="Title">What it is.</param>
/// <param name="By">Who made it.</param>
/// <param name="Url">Where to find it.</param>
/// <param name="UsedFor">What the app took from it. May be empty for a person.</param>
/// <param name="License">License, for anything that ships with the app.</param>
public sealed record Credit(string Title, string By, string? Url, string UsedFor, string? License = null);

/// <summary>A heading on the credits page.</summary>
public sealed record CreditGroup(string Id, string Title, string Intro, IReadOnlyList<Credit> Credits);

/// <summary>
/// Everything NinetyNine is built on, shown at /credits. Add a source here when
/// a rule, a drill, a picture or a package is added: CreditsTests fails when a
/// photograph or a shipped package is missing.
/// </summary>
public static class Credits
{
    /// <summary>The public repository, offered to anyone at the top of the page.</summary>
    public const string RepositoryUrl = "https://github.com/CareyCilyok/NinetyNine";

    public const string LicenseUrl = RepositoryUrl + "/blob/master/LICENSE";

    private const string Azb = "https://forums.azbilliards.com/";

    public static IReadOnlyList<CreditGroup> Groups { get; } =
    [
        new("authors", "Authors",
            "The people behind NinetyNine. Claude Code wrote today's version of the code under their direction.",
            [
                new("George", "Author", "https://github.com/gpeezynet", "Architecture. Sweating a game was his idea"),
                new("Kyle", "Author", "https://github.com/KyleWorley", "The 2022 desktop version and its API"),
                new("Eli", "Author", "https://github.com/daviseliED", ""),
                new("Carey", "Author", "https://github.com/CareyCilyok", "Started it in 2019; architecture"),
            ]),

        new("game", "The game of 99",
            "The app uses house scoring that differs from the published sheet: a ball on the break is worth 1, not 2, "
            + "and the 9-ball counts 2.",
            [
                new("Play \"99\": Rules of the Game, with scoresheets", "Pool & Billiard Magazine (poolmag.com), 2010",
                    null, "The game, its nine frames, rotation order, and the scoresheet the app replaces"),
            ]),

        new("rules", "Rules of the other games",
            "8-ball, 9-ball, 10-ball, One Pocket, both kinds of banks, straight pool, rotation to 61 and American Rotation can all be scored here.",
            [
                new("Rules of Play, editions of 2025 and 2026", "World Pool-Billiard Association",
                    "https://wpapool.com/rules/",
                    "8-ball, 9-ball, 10-ball, One Pocket, bank pool, 9-Ball Banks and straight pool"),
                new("Official Rules of CueSports International", "CueSports International, for the BCA Pool League and the USA Pool League",
                    "https://www.playcsipool.com/bcapl-rules.html", "Compared with the WPA rules, game by game"),
                new("Official One Pocket Rules", "OnePocket.org", "https://www.onepocket.org/rules/",
                    "One Pocket: owed balls, fouls and handicaps"),
                new("2026 and 2027 Rules", "Derby City Classic", "https://www.derbycityclassic.com/pages/rules",
                    "Options for One Pocket and 9-Ball Banks"),
                new("Ahead sets and 9-ball spots", "AzBilliards members",
                    Azb + "threads/ahead-games-vs-sets-vs-single-games.97497/", "How ahead sets are played and what spots are called"),
                new("Rotation games played on a pool table, US20140243108A1", "Joseph E. Tucker",
                    "https://patents.google.com/patent/US20140243108", "American Rotation, from its inventor's patent application"),
                new("American Rotation rules change, 2014", "Joe Tucker, on AzBilliards",
                    Azb + "threads/american-rotation-rules-change.380576/", "American Rotation: ball in hand after the break"),
                new("Rotation (pool)", "Wikipedia contributors, citing the Billiard Congress of America rule book",
                    "https://en.wikipedia.org/wiki/Rotation_(pool)", "Rotation to 61"),
                new("Billiard table", "Wikipedia contributors", "https://en.wikipedia.org/wiki/Billiard_table",
                    "Table sizes"),
            ]),

        new("drills", "Drills and exams",
            "The shot drills here come from this work, described in our own words, with links to the original sheets. Nothing here is endorsed by its authors.",
            [
                new("Billiard University exams, score sheets and ratings",
                    "Dr. Dave Alciatore, Randy Russell and Billiard University", "https://billiarduniversity.org/testing/exams/",
                    "The shot drills: what each one is, its layout and how it is scored. Also the idea of a runout ladder, though the levels here are our own. The descriptions are ours"),
                new("Dr. Dave Pool Info", "Dr. Dave Alciatore, Colorado State University", "https://drdavepoolinfo.com/",
                    "The starting point for the whole idea. Go there for far more than this app will ever cover"),
                new("JP's BU Challenge", "jphilp.com", "https://jphilp.com/bu-challenge/",
                    "A free scorer for all ten Billiard University exams, compared while planning"),
                new("Billiard University Exams, iTrackBilliards and Runout Drill System Companion",
                    "Their developers, on the App Store", "https://apps.apple.com/us/app/billiard-university-exams/id6445834350",
                    "Other scoring apps, compared while planning"),
            ]),

        new("solo", "Solo games and break statistics",
            "Games you can play alone, the people who devised them, and published figures on the break.",
            [
                new("Billiards Digest columns, 2000, 2006 and 2010", "Bob Jewett",
                    "https://sfbilliards.com/articles/BD_articles.html",
                    "The Fargo practice game (devised by Mike Page), Equal Offense (Jerry Briesath), the ghost and straight-pool runs"),
                new("Hopkins Q Skills", "Allen Hopkins; rules as posted on AzBilliards",
                    Azb + "threads/official-rules-for-the-hopkins-q-skill-challenge.45710/", "Rules and scoring"),
                new("Equal Offense and Bowlliards rules", "Bob Jewett and others, on AzBilliards",
                    Azb + "threads/rules-clarification-bowliards-equal-offense.240200/", "Which version of each rule to follow"),
                new("Billiards FAQ", "snooker.org", "https://www.snooker.org/Doc/FAQ.shtml", "Equal Offense rules"),
                new("Instructional practice games", "The Pool Scene, with a chart credited to Tarl Roger Kudrick",
                    "https://thepoolscene.com/posts/billiard-instructional-practice-games", "Equal Offense scores and Six and Out"),
                new("Practice games", "Angle of Reflection",
                    "https://angleofreflection.wordpress.com/the-drills/practice-games/", "Score bands"),
                new("Playing the ghost", "PoolDawg", "https://www.pooldawg.com/article/playing-the-ghost/", "Ghost rules"),
                new("AZB Ghost Challenge", "AzBilliards members", Azb + "threads/2025-azb-ghost-challenge-official-thread.571683/",
                    "Ghost rules, and the harder version"),
                new("10-ball ghost rating scale", "AzBilliards members, crediting Joe Tucker",
                    Azb + "threads/10-ball-ghost-speed-rating-system.35069/", "Score bands"),
                new("Extended ghost", "Sharivari, on AzBilliards", Azb + "threads/i-found-my-perfect-training-game.531110/", "Rules"),
                new("15-ball ghost", "BeiberLvr, on AzBilliards", Azb + "threads/15-ball-ghost-rating-drill.346016/", "Rules"),
                new("Bowlliards", "Wikipedia contributors", "https://en.wikipedia.org/wiki/Bowlliards", "Rules"),
                new("Bowlliards rules", "Virtual Pool 4, Celeris", "https://vponline.celeris.com/support/rules/id/22", "Rules"),
                new("Accu-Stats tournament statistics, 1987", "Accu-Stats, archived by Bob Jewett",
                    "https://www.sfbilliards.com/accustats/V3_N03.pdf", "Break success rates"),
                new("Break statistics from streamed matches", "AtLarge, on AzBilliards",
                    Azb + "threads/break-stats-2026-florida-open-9-ball-august-2026.589172/", "Break success rates, 2021 to 2026"),
            ]),

        new("artwork", "Photographs, icons and type",
            "The pictures and lettering you see in the app.",
            [
                new("dim-pool-table.jpg", "joao Guerreiro, on Pexels",
                    "https://www.pexels.com/photo/photo-of-a-billiard-table-with-balls-12730842/", "Home page", "Pexels License"),
                new("empty-dark-table.jpg", "Atahan Demir, on Pexels",
                    "https://www.pexels.com/photo/an-empty-room-with-a-billiard-table-16256067/", "Photograph", "Pexels License"),
                new("moody-player.jpg", "MART PRODUCTION, on Pexels",
                    "https://www.pexels.com/photo/man-in-checkered-long-sleeve-shirt-playing-billiards-10627150/",
                    "Photograph", "Pexels License"),
                new("ball-10-closeup.jpg", "A Pexels contributor", "https://www.pexels.com/photo/32095987/", "Photograph", "Pexels License"),
                new("balls-green-felt.jpg", "A Pexels contributor", "https://www.pexels.com/photo/32095963/", "Photograph", "Pexels License"),
                new("balls-racked.jpg", "A Pexels contributor", "https://www.pexels.com/photo/2017868/", "Photograph", "Pexels License"),
                new("Phosphor Icons", "Phosphor Icons", "https://phosphoricons.com/", "Icons", "MIT"),
                new("Pool ball drawings", "0xDeadbeef, on Wikimedia Commons", "https://commons.wikimedia.org/wiki/File:1ball.svg",
                    "Ball icons", "CC0"),
                new("Cue sports pictogram", "Wikimedia Commons", "https://commons.wikimedia.org/wiki/File:Cue_sports_pictogram.svg",
                    "Icon", "Public domain"),
                new("Archivo, Manrope and JetBrains Mono", "Their designers, served by Google Fonts", "https://fonts.google.com/",
                    "Lettering", "SIL Open Font License"),
            ]),

        new("software", "Software",
            "The app is written in C# and stands on other people's work.",
            [
                new(".NET, ASP.NET Core and Blazor", "Microsoft and the .NET community", "https://dotnet.microsoft.com/",
                    "The platform", "MIT"),
                new("SignalR client", "Microsoft and the .NET community", "https://github.com/dotnet/aspnetcore",
                    "Live notifications", "MIT"),
                new("MongoDB.Driver", "MongoDB Inc.", "https://www.nuget.org/packages/MongoDB.Driver", "Storing your games", "Apache 2.0"),
                new("SkiaSharp", "Microsoft and contributors", "https://www.nuget.org/packages/SkiaSharp",
                    "Profile and feedback pictures", "MIT"),
                new("MailKit", "Jeffrey Stedfast", "https://www.nuget.org/packages/MailKit", "Sending email", "MIT"),
                new("xUnit, FluentAssertions, bUnit, Testcontainers, coverlet and JsonSchema.Net", "Their authors and contributors",
                    "https://www.nuget.org/", "Testing. They are not part of the running app"),
                new("Claude Code", "Anthropic", "https://claude.com/claude-code", "Writing the app"),
            ]),
    ];
}
