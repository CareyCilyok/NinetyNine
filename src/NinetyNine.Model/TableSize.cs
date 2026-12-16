namespace NinetyNine.Model;

/// <summary>
/// Billiard table size. Stored by NAME, so a member may be added but never
/// renamed. The backing value of a whole-foot size is its footage; the sizes
/// that have no whole-foot value sit above 100 and mean nothing as numbers.
///
/// <para>
/// Do not enumerate this type to build a picker: the numeric order puts the
/// oversized 8 after the 12-footer. Use <see cref="TableSizes.All"/>.
/// </para>
/// </summary>
public enum TableSize
{
    Unknown = 0,
    SixFoot = 6,
    SevenFoot = 7,

    /// <summary>The regular home 8-footer. See <see cref="ProEight"/> for the oversized one.</summary>
    EightFoot = 8,

    NineFoot = 9,
    TenFoot = 10,
    TwelveFoot = 12,

    /// <summary>Oversized 8-foot table ("Pro 8", "big 8"), between a regular 8 and a 9.</summary>
    ProEight = 108,

    /// <summary>Any other table. A description can say what it is.</summary>
    Other = 199,
}

/// <summary>How forgiving the pockets are. Optional everywhere.</summary>
public enum PocketClass
{
    Tight = 0,
    Standard = 1,
    Loose = 2,
}

/// <summary>
/// The one list of table sizes and their labels. Every size is allowed for
/// every game, drill and exam: size decides what may be compared, never what
/// may be played.
/// </summary>
public static class TableSizes
{
    /// <summary>Sizes a player can pick, smallest first, with Other last.</summary>
    public static IReadOnlyList<TableSize> All { get; } =
    [
        TableSize.SixFoot,
        TableSize.SevenFoot,
        TableSize.EightFoot,
        TableSize.ProEight,
        TableSize.NineFoot,
        TableSize.TenFoot,
        TableSize.TwelveFoot,
        TableSize.Other,
    ];

    /// <summary>Short label for a picker, a chip or a table cell.</summary>
    public static string Label(TableSize size) => size switch
    {
        TableSize.SixFoot => "6 ft",
        TableSize.SevenFoot => "7 ft",
        TableSize.EightFoot => "8 ft",
        TableSize.ProEight => "Pro 8",
        TableSize.NineFoot => "9 ft",
        TableSize.TenFoot => "10 ft",
        TableSize.TwelveFoot => "12 ft",
        TableSize.Other => "Other",
        _ => "Unknown",
    };
}
