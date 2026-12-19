using NinetyNine.Model;
using NinetyNine.Web.Services;

namespace NinetyNine.Web;

/// <summary>A heading and what is under it.</summary>
public sealed record GuideSection(string Title, IReadOnlyList<string> Points);

/// <summary>Published rules for a game.</summary>
/// <param name="Note">Where they differ from how the app scores it, if they do in a way that decides something.</param>
public sealed record RuleLink(string Title, string Url, string? Note = null);

/// <summary>How to play one game, as this app scores it.</summary>
/// <param name="Slug">Its address: /how-to-play/{slug}.</param>
/// <param name="Games">The games it covers.</param>
/// <param name="Summary">The game in a sentence, for the list.</param>
public sealed record GameGuide(
    string Slug, string Name, IReadOnlyList<GameDiscipline> Games, string Summary, IReadOnlyList<GuideSection> Sections)
{
    /// <summary>
    /// The published rules, two at most (owner, 2026-12-17). None for 99: the
    /// owner and George are settling those.
    /// </summary>
    public IReadOnlyList<RuleLink> OfficialRules { get; init; } = [];

    /// <summary>Said in place of official rules, where there are none to link to.</summary>
    public string? RulesNote { get; init; }
}

/// <summary>
/// How to play every game the app scores, in our own words. It says what
/// <see cref="RackEngine"/> does with its default options, not everything a
/// rule book holds: change both together. Numbers come from
/// <see cref="RuleSet"/>. Where the rules come from is on /credits.
/// </summary>
public static class GameGuides
{
    public static GameGuide? Find(string? slug) =>
        Guides.FirstOrDefault(g => g.Slug == (slug == "races" ? "sets" : slug));   // the old address still works

    /// <summary>The address of a game's guide.</summary>
    public static string UrlFor(GameDiscipline game) =>
        Guides.FirstOrDefault(g => g.Games.Contains(game)) is { } guide ? $"/how-to-play/{guide.Slug}" : "/how-to-play";

    private static int Target(GameDiscipline game) => RuleSet.For(game).DefaultRackTarget!.Value;

    /// <summary>Words the guides use without stopping to explain.</summary>
    public static IReadOnlyList<(string Word, string Meaning)> Words { get; } =
    [
        ("Foul", "Usually: hitting the wrong ball first, hitting nothing, no ball reaching a rail after the hit when nothing drops, or the cue ball going down or off the table."),
        ("Scratch", "The cue ball goes in a pocket. Always a foul."),
        ("Ball in hand", "You pick the cue ball up and put it where you like."),
        ("Behind the line", "Ball in hand, but only at the end you break from, behind the line across the second diamonds."),
        ("Called shot", "You say which ball goes in which pocket. Obvious ones don't need saying."),
        ("Safety", "A shot played to leave the other player nothing, instead of to make a ball."),
        ("Spotted", "A ball comes back up and goes on the spot where the rack starts, or straight behind it."),
        ("Open table", "8-ball, before anybody has solids or stripes."),
    ];

    // Both are pages that always carry the current edition, not a dated file.
    private static readonly RuleLink Wpa = new("World Pool-Billiard Association, Rules of Play", "https://wpapool.com/rules/");

    private static RuleLink Csi(string? note = null) =>
        new("CueSports International, used by the BCA Pool League and the USA Pool League", "https://www.playcsipool.com/bcapl-rules.html", note);

    private static readonly GuideSection RaceLength = new("Winning", ["Each game won counts one. The first to the number you agreed wins the set."]);

    public static IReadOnlyList<GameGuide> Guides { get; } =
    [
        new("99", "Ninety-Nine", [GameDiscipline.Standard99, GameDiscipline.Efren99],
            "Nine frames of nine balls, one turn each. Run as many as you can; a perfect game is 99.",
            [
                new("The idea",
                [
                    "You play nine frames. In each one you rack nine balls, break, and run what you can.",
                    "Your frame is over at the first miss or foul. Write the score down, rack again, and go on.",
                    "Play it alone, or two to four players take a frame each in turn.",
                ]),
                new("The break",
                [
                    "Make any ball on a legal break and you get 1 bonus point.",
                    "A scratch on the break costs you the bonus and nothing else. Balls you made still count and you carry on.",
                    "After the break you have ball in hand.",
                ]),
                new("At the table",
                [
                    "Always hit the lowest-numbered ball first. Any ball that drops on a legal shot counts.",
                    "The 1 to the 8 are worth 1 point each. The 9 is worth 2.",
                ]),
                new("Scoring",
                [
                    "A frame is worth 11 at most: 1 for the break and 10 for the balls.",
                    "For example: you break and drop the 1 and the 3, then run the 2, 4, 5 and 6 and miss the 7. That is 1 for the break and 6 for the balls, so 7.",
                    "Nine perfect frames make 99. Against other players, the highest total wins.",
                ]),
                new("The Efren variant",
                [
                    "There is no ball in hand after the break. You shoot from where the cue ball stopped.",
                    "A scratch on the break ends the frame with nothing.",
                ]),
            ]),

        new("8-ball", "8-ball", [GameDiscipline.EightBall],
            "One player has the solids, the other the stripes. Clear yours, then make the 8.",
            [
                new("The break",
                [
                    "Rack 15 balls with the 8 in the middle, and a solid and a stripe in the back corners.",
                    "Make a ball and you keep shooting. The table is still open: what fell doesn't decide who has what.",
                    "The 8 on a legal break wins the game. The 8 with a scratch on the break loses it.",
                    "If nothing drops and fewer than four object balls reach a rail, it's an illegal break. The other player takes the table as it is, breaks again, or makes you break again.",
                    "A foul on the break gives the other player ball in hand behind the line, or the table as it is.",
                ]),
                new("At the table",
                [
                    "Call your shots. The first called ball made after the break decides who has solids and who has stripes.",
                    "Hit one of your own balls first. Keep shooting while you make called balls of your own.",
                    "A ball that drops without your called shot stays down, and your turn is over.",
                ]),
                new("Fouls",
                [
                    "A foul gives the other player ball in hand anywhere.",
                    "There is no three-foul rule in 8-ball.",
                ]),
                new("Winning",
                [
                    "Clear your group, then make the 8 in the pocket you called. That wins the game.",
                    "You lose the game if you make the 8 too early, in the wrong pocket, or on a foul.",
                    RaceLength.Points[0],
                ]),
            ])
        {
            OfficialRules =
            [
                Wpa with { Note = "The 8 on a legal break doesn't win: the breaker spots it and plays on, or breaks again. With a scratch, the other player chooses instead." },
                Csi("After a foul on the break, ball in hand is anywhere. An illegal break is always racked again."),
            ],
        },

        new("9-ball", "9-ball", [GameDiscipline.NineBall],
            "Hit the lowest ball first. Whoever legally makes the 9 wins the game.",
            [
                new("The break",
                [
                    "Rack nine balls in a diamond, the 1 in front and the 9 in the middle. Hit the 1 first.",
                    "Make a ball and you keep shooting. Make the 9 on a legal break and you win the game.",
                    "If nothing drops and fewer than four object balls reach a rail, it's a foul, with ball in hand for the other player.",
                    "If nothing drops and fewer than three balls come up past the line, the break is illegal. The other player shoots from there or makes you shoot.",
                ]),
                new("The push-out",
                [
                    "Whoever shoots first after a legal break may say \"push\" and roll the cue ball anywhere, without having to hit a ball or a rail.",
                    "The other player then takes the shot from there, or makes them take it.",
                ]),
                new("At the table",
                [
                    "Hit the lowest ball on the table first. Nothing has to be called: any ball that drops on a legal shot counts and you keep shooting.",
                    "That includes the 9. A combination that drops it wins the game with balls still up.",
                ]),
                new("Fouls",
                [
                    "A foul gives the other player ball in hand anywhere. Balls made on it stay down, except the 9, which is spotted.",
                    "Three fouls in a row lose the game. Tell a player who is on two: the app counts the third either way.",
                ]),
                RaceLength,
            ])
        {
            OfficialRules = [Wpa, Csi("There is no rule about balls coming up past the line on the break.")],
        },

        new("10-ball", "10-ball", [GameDiscipline.TenBall],
            "Like 9-ball, but you call every shot, and the 10 usually has to be last.",
            [
                new("The break",
                [
                    "Rack ten balls in a triangle, the 1 in front and the 10 in the middle. Hit the 1 first.",
                    "Make a ball and you keep shooting. The 10 on the break is spotted; it doesn't win.",
                    "If nothing drops and fewer than four object balls reach a rail, it's a foul, with ball in hand for the other player.",
                    "Whoever shoots first after a legal break can push out, as in 9-ball.",
                ]),
                new("At the table",
                [
                    "Hit the lowest ball first, and call the ball and the pocket.",
                    "If a ball drops but your called shot didn't, it stays down, and the other player takes the shot or makes you take it.",
                    "Make the 10 early on a called shot and it is spotted, and you keep shooting.",
                ]),
                new("Fouls",
                [
                    "A foul gives the other player ball in hand anywhere.",
                    "Three fouls in a row lose the game. Tell a player who is on two: the app counts the third either way.",
                ]),
                new("Winning",
                [
                    "Make the 10 when it is the only ball left. That wins the game.",
                    "You can choose the other common rule when you start: a called 10 wins at any time after the break.",
                    RaceLength.Points[0],
                ]),
            ])
        {
            OfficialRules = [Wpa, Csi("A called 10 wins at any time after the break. You can choose that when you start.")],
        },

        new("one-pocket", "One Pocket", [GameDiscipline.OnePocket],
            $"You each own one corner pocket. The first to make {Target(GameDiscipline.OnePocket)} balls in their own wins the game.",
            [
                new("The idea",
                [
                    "Rack 15 balls in any order. The breaker picks one of the two corner pockets at the rack end. The other player gets the other.",
                    $"Any ball counts one. {Target(GameDiscipline.OnePocket)} in your own pocket wins the game.",
                    "Nothing has to be called, and you can hit any ball first.",
                ]),
                new("At the table",
                [
                    "Make a ball in your own pocket and you keep shooting.",
                    "A ball that goes in the other player's pocket counts for them. Unless you made one in yours on the same shot, your turn is over.",
                    "Balls in the other four pockets come back up and count for nobody.",
                    "A ball in your own pocket on the break counts.",
                    "If one shot gives both of you the last ball you need, the shooter wins.",
                ]),
                new("Fouls and owing",
                [
                    "A foul costs you one ball: one you have made comes back up. If you have none, you owe one, and the next ball you make pays it.",
                    "Balls you make in your own pocket on a foul come back up. If you scratch, so do any you put in theirs.",
                    "After a scratch the other player has ball in hand behind the line. After any other foul they shoot from where the cue ball is.",
                    "Three fouls in a row lose the game.",
                    "You can owe any number of balls. If you'd rather not, choose another rule for owed balls when you start: they cancel when you both owe, owing 5 loses, or both.",
                ]),
                new("Winning",
                [
                    RaceLength.Points[0],
                    "To even things up, each player can need a different number, such as 9 to 7. When the two add up to more than 16, the first balls made by the player who needs more come back up, but still count.",
                ]),
            ])
        {
            OfficialRules = [new("OnePocket.org, Official One Pocket Rules", "https://www.onepocket.org/rules/"), Wpa],
        },

        new("banks", "9-Ball Banks and full-rack banks", [GameDiscipline.NineBallBanks, GameDiscipline.BankPool],
            $"Only bank shots count. First to {Target(GameDiscipline.NineBallBanks)} with nine balls, or {Target(GameDiscipline.BankPool)} with the full rack.",
            [
                new("The idea",
                [
                    "Every ball has to go off at least one rail before it drops.",
                    $"9-Ball Banks is played with nine balls, and {Target(GameDiscipline.NineBallBanks)} wins the game. Full-rack banks uses all {RuleSet.For(GameDiscipline.BankPool).BallsRacked}, and {Target(GameDiscipline.BankPool)} wins it.",
                    "The numbers on the balls don't matter.",
                ]),
                new("The break",
                [
                    "A ball made on the break keeps you at the table, but it isn't a bank, so it doesn't score and comes back up.",
                    "After an illegal break the other player takes the table or makes you break again.",
                ]),
                new("At the table",
                [
                    "Call the ball, the rails and the pocket. Hit that ball first, and it may not touch another on the way.",
                    "Make it and it counts one, and you keep shooting. Anything else that drops comes back up.",
                ]),
                new("Fouls and owing",
                [
                    "A foul costs you one ball, and if you have none you owe one, as in One Pocket.",
                    "After a scratch the other player has ball in hand behind the line. After any other foul they shoot from where the cue ball is.",
                    "Three fouls in a row lose the game. The rules for owed balls can be changed when you start.",
                ]),
                RaceLength,
            ])
        {
            OfficialRules =
            [
                Wpa,
                new("Derby City Classic, 9-Ball Banks", "https://www.derbycityclassic.com/pages/rules",
                    "Owing 5 loses the game, and what you both owe cancels. You can choose both when you start."),
            ],
        },

        new("straight-pool", "Straight pool (14.1)", [GameDiscipline.StraightPool],
            "Make any ball in any pocket, one point each, and keep going from rack to rack.",
            [
                new("The idea",
                [
                    "Shoot any ball at any pocket, as long as you call it. Each one is a point, and any other ball that drops with it is a point too.",
                    "It is one long game to a number you agree, often 100. Racks have no winner.",
                    "When one ball is left, the other 14 are racked again and you carry on. A run goes on until you miss.",
                ]),
                new("The break",
                [
                    "The opening break is usually a safety: the cue ball and two others have to reach a rail, or your called ball has to drop.",
                    "An illegal opening break costs 2 points, and the other player can make you break again.",
                ]),
                new("Fouls",
                [
                    "A foul costs 1 point, and your score can go below zero. Balls that drop on a foul, a safety or a missed call come back up.",
                    "After a scratch the other player has ball in hand behind the line. After any other foul they shoot from where the cue ball is.",
                    "Three fouls in a row cost 15 more, all the balls are racked, and you have to break again.",
                ]),
                new("Winning",
                [
                    "The first to the agreed number wins. Each player can have a different number.",
                    "You can also play it alone for a high run.",
                ]),
            ])
        {
            OfficialRules = [Wpa, Csi()],
        },

        new("rotation", "Rotation (61)", [GameDiscipline.Rotation],
            $"Every ball is worth its number. {Target(GameDiscipline.Rotation)} of the {RuleSet.For(GameDiscipline.Rotation).RackValue} points wins the game.",
            [
                new("The idea",
                [
                    $"Rack all {RuleSet.For(GameDiscipline.Rotation).BallsRacked} balls, the 1 in front. The 15 is worth 15 points and the 1 is worth 1.",
                    $"{Target(GameDiscipline.Rotation)} points wins the game, so it often ends with balls still up.",
                ]),
                new("At the table",
                [
                    "Hit the lowest ball on the table first. Any ball that drops on a legal shot counts, and you keep shooting.",
                    "Nothing has to be called.",
                ]),
                new("The break",
                [
                    "Make a ball on a legal break and you score it and keep shooting.",
                    "An illegal break is a foul. The other player plays it with ball in hand behind the line, breaks again, or makes you break again.",
                ]),
                new("Fouls",
                [
                    "A foul costs no points. Balls made on it come back up.",
                    "The other player takes the next shot or makes you take it. After a scratch, whoever shoots has ball in hand behind the line.",
                    "Three fouls in a row lose the game.",
                    "A safety that only sends one ball to its nearest rail is allowed twice a game. The app doesn't count these: record a third one as a foul.",
                ]),
                new("Winning",
                [
                    "If the table is cleared with both of you one point short, whoever made the last ball wins the game.",
                    RaceLength.Points[0],
                ]),
            ])
        {
            OfficialRules = [new("Rotation, on Wikipedia, after the Billiard Congress of America rule book", "https://en.wikipedia.org/wiki/Rotation_(pool)")],
            RulesNote = "Neither the World Pool-Billiard Association nor CueSports International has rules for this game. This account follows the 2006 rule book of the Billiard Congress of America.",
        },

        new("american-rotation", "American Rotation", [GameDiscipline.AmericanRotation],
            $"Rotation with called shots. Points carry from rack to rack, {RuleSet.For(GameDiscipline.AmericanRotation).RackValue} in each.",
            [
                new("The idea",
                [
                    $"The 1 to the 10 are worth {RuleSet.For(GameDiscipline.AmericanRotation).BallValue(10)} point each, and the 11 to the 15 are worth {RuleSet.For(GameDiscipline.AmericanRotation).BallValue(11)}. A rack holds {RuleSet.For(GameDiscipline.AmericanRotation).RackValue}.",
                    "Racks have no winner. Your points add up until somebody reaches the number you agreed, often 50 or 100.",
                    "You take turns breaking.",
                ]),
                new("The break",
                [
                    "The breaker scores what drops, and has ball in hand for the next shot even when nothing does.",
                    "If fewer than three balls drop or come up past the line, the other player can make you break again.",
                ]),
                new("At the table",
                [
                    "Hit the lowest ball first. Call the ball and the pocket, or call a safety.",
                    "A ball that drops when you missed your call, or on a safety, stays down. Its points wait for whoever takes the next shot, and the other player decides who that is.",
                ]),
                new("Fouls",
                [
                    "A foul gives the other player ball in hand anywhere, and the points for anything you made on it.",
                    "You never lose points you have. Three fouls in a row cost nothing extra.",
                ]),
                new("Winning", ["The first to the agreed number wins the game. Each player can have a different number."]),
            ])
        {
            OfficialRules =
            [
                new("Joe Tucker, who invented the game: his rules, in his patent application", "https://patents.google.com/patent/US20140243108"),
                new("Joe Tucker's change to the break, 2014", "https://forums.azbilliards.com/threads/american-rotation-rules-change.380576/"),
            ],
        },

        new("the-ghost", "The ghost", [],
            "Play 8-, 9- or 10-ball alone, against somebody who never misses.",
            [
                new("The idea",
                [
                    "Break, take ball in hand, and run the rack. Get out and you win it. Miss or foul and the ghost does.",
                ]),
                new("The break",
                [
                    "You break every game. What you make stays down.",
                    "In 9-ball, the 9 on the break wins. In 8-ball, so does the 8.",
                    "After a scratch on the break you still get ball in hand.",
                ]),
                new("The harder ghost",
                [
                    "Tick it when you start. There is no ball in hand after the break, and a scratch or foul on the break loses the game.",
                ]),
            ]),

        new("sets", "Sets, ahead sets and handicaps", [],
            "How long to play, and how to even up a game.",
            [
                new("How long",
                [
                    "A set: the first to win that many games. Players call it a race: a race to 7.",
                    "Just the score: tick it when you start, and the app asks only who won each game.",
                    "An ahead set: play until somebody leads by that many. It can take a while.",
                    "Straight pool and American Rotation go to a number of points instead.",
                ]),
                new("Who breaks",
                [
                    "Winner breaks, unless you choose to alternate the break or give somebody the breaks.",
                ]),
                new("Evening it up",
                [
                    "Different races: one of you needs 7 games, the other 5.",
                    "Games on the wire: somebody starts with games already won.",
                    "The breaks: somebody breaks every game.",
                    "A spot, in 9-ball and 10-ball: an extra ball that wins for the weaker player. \"The 8\" means the 8 wins for them too. \"The 6 out\" means the 6 and every ball above it. \"The last 3\" means any ball wins once three are left.",
                    "In 9-ball a spot ball wins any way it drops on a legal shot. In 10-ball your called ball has to go too. If the other player makes it, or it goes on a foul, it stays down and nobody wins with it.",
                    "Anything else goes in the notes. The app doesn't score those, so if one decides a game, use \"wins this game\" in the set's menu.",
                ]),
                new("Stopping early",
                [
                    "Give up a game from the menu: pick who wins it.",
                    "A set you stop keeps the games played, but nobody has won it.",
                ]),
            ]),
    ];
}
