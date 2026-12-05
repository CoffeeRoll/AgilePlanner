namespace AgilePlanner.DataAccess.PlannerContext.Entities.Planner;

/// <summary>
/// One rung of the card hierarchy. Every card type sits on a level, or on none when it is a
/// marker. A type on a level may hold cards of types on lower levels. See Specs/CardHierarchy.md,
/// "Levels".
/// </summary>
/// <remarks>
/// <para>
/// The ladder is application-wide, not per project. A program and its child projects parent
/// across the project boundary, and that works only when both agree on what each level is.
/// </para>
/// <para>
/// Rank 0 is work: the cards that go on boards and into sprints. It always exists, with the fixed
/// id <see cref="WorkId"/>, and cannot be moved or deleted, so a query can ask "is this work"
/// without joining this table. Levels above it can be added anywhere and renamed, but not
/// reordered, because reordering could put an existing parent below its children.
/// </para>
/// </remarks>
public class HierarchyLevel
{
    /// <summary>
    /// The id of the work level, rank 0.
    /// </summary>
    public const long WorkId = 1;

    public long Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// The translation key a seeded level is shown by, until someone renames it. Null once
    /// renamed, and for a level added later.
    /// </summary>
    public string? NameKey { get; set; }

    /// <summary>
    /// What more than one card on the level is called ("Epics"), for headings and navigation.
    /// </summary>
    public string PluralName { get; set; } = string.Empty;

    /// <summary>
    /// The translation key a seeded level's plural is shown by, until someone renames it. Null once
    /// renamed, and for a level added later.
    /// </summary>
    public string? PluralNameKey { get; set; }

    /// <summary>
    /// The level's place in the ladder: 0 is work, and higher holds lower. Unique.
    /// </summary>
    public int Rank { get; set; }
}
