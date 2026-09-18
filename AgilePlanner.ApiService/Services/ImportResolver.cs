using AgilePlanner.Dtos.Planner;
using System;
using System.Collections.Generic;
using System.Linq;

namespace AgilePlanner.ApiService.Services;

/// <summary>
/// How an exported reference resolves against the project it is being imported into
/// (Specs/ImportExport.md).
/// </summary>
/// <remarks>
/// Pure, and separated from anything that reads a database, because these are the rules an import
/// is judged by and they are worth testing without one. Every method answers the same shape of
/// question: this file says "In Progress" / "Sprint 14" / "sam@example.com" - what does that mean
/// here, and what do we tell the user if it means nothing?
///
/// The governing rule is that NOTHING is created implicitly. An import that invents states,
/// sprints or users to make itself fit is one that quietly reshapes the project it lands in, so
/// every unresolved reference degrades to something safe and is reported.
/// </remarks>
public static class ImportResolver
{
    /// <summary>
    /// What happened to one reference, for the preview.
    /// </summary>
    public enum Resolution
    {
        /// <summary>
        /// Found by its natural key.
        /// </summary>
        Matched,

        /// <summary>
        /// Not found; something safe was used instead. Reported, never silent.
        /// </summary>
        Substituted,

        /// <summary>
        /// Not found and nothing safe to use. The value is dropped.
        /// </summary>
        Dropped,
    }

    public readonly record struct Resolved<T>(T? Value, Resolution Outcome, string? Note = null);

    /// <summary>
    /// A card type, by name, falling back to the project's default.
    /// </summary>
    /// <remarks>
    /// The one reference that cannot be dropped: an item without a type cannot be created at all.
    /// So this always resolves to something, and says when it had to.
    /// </remarks>
    public static Resolved<string> CardType(
        string? exported, ISet<string> targetTypeNames, string defaultTypeName)
    {
        if (!string.IsNullOrWhiteSpace(exported) && targetTypeNames.Contains(exported))
        {
            return new(exported, Resolution.Matched);
        }
        return new(defaultTypeName, Resolution.Substituted,
            string.IsNullOrWhiteSpace(exported)
                ? $"An item carried no type; using \"{defaultTypeName}\"."
                : $"Type \"{exported}\" is not in this project; using \"{defaultTypeName}\".");
    }

    /// <summary>
    /// A workflow state, by name, then by category.
    /// </summary>
    /// <remarks>
    /// Names differ between projects far more than categories do - one team's "Awaiting QA" is
    /// another's "In Review" - so a category match keeps an item roughly where it belongs instead
    /// of dumping it back into the first column.
    /// </remarks>
    public static Resolved<string> State(
        string? exported,
        string? exportedCategory,
        IReadOnlyDictionary<string, string> targetStatesByName,
        IReadOnlyList<(string Name, string Category)> targetStates)
    {
        if (string.IsNullOrWhiteSpace(exported))
        {
            return new(null, Resolution.Dropped);
        }
        if (targetStatesByName.TryGetValue(exported, out var exact))
        {
            return new(exact, Resolution.Matched);
        }

        var sameCategory = targetStates.FirstOrDefault(
            s => string.Equals(s.Category, exportedCategory, StringComparison.OrdinalIgnoreCase));
        if (sameCategory.Name is not null)
        {
            return new(sameCategory.Name, Resolution.Substituted,
                $"\"{exported}\" is not in this project; using \"{sameCategory.Name}\".");
        }

        var first = targetStates.FirstOrDefault().Name;
        return first is null
            ? new(null, Resolution.Dropped, $"\"{exported}\" could not be matched.")
            : new(first, Resolution.Substituted,
                $"\"{exported}\" is not in this project; using \"{first}\".");
    }

    /// <summary>
    /// A sprint, by name only.
    /// </summary>
    /// <remarks>
    /// Never created. Inventing a sprint invents a schedule and a commitment, which is the project
    /// reshaping itself to fit an import rather than the other way round. An item whose sprint is
    /// absent arrives unassigned, which is recoverable in a way that a phantom sprint is not.
    /// </remarks>
    public static Resolved<string> Sprint(string? exported, ISet<string> targetSprintNames)
    {
        if (string.IsNullOrWhiteSpace(exported))
        {
            return new(null, Resolution.Dropped);
        }
        return targetSprintNames.Contains(exported)
            ? new(exported, Resolution.Matched)
            : new(null, Resolution.Dropped,
                $"Sprint \"{exported}\" does not exist here; importing without a sprint.");
    }

    /// <summary>
    /// An assignee, by email. Absent members import unassigned and are listed.
    /// </summary>
    public static Resolved<string> Assignee(string? exportedEmail, ISet<string> targetMemberEmails)
    {
        if (string.IsNullOrWhiteSpace(exportedEmail))
        {
            return new(null, Resolution.Dropped);
        }
        return targetMemberEmails.Contains(exportedEmail)
            ? new(exportedEmail, Resolution.Matched)
            : new(null, Resolution.Dropped,
                $"{exportedEmail} is not a member here; importing unassigned.");
    }

    /// <summary>
    /// Whether a link survives: both ends have to be in the file.
    /// </summary>
    /// <remarks>
    /// A link to an item that was not exported cannot be recreated, because the thing it pointed at
    /// has no identity here. Dropped and counted rather than guessed at.
    /// </remarks>
    public static bool LinkSurvives(ExportLinkDto link, ISet<string> refsInFile) =>
        !string.IsNullOrWhiteSpace(link.To) && refsInFile.Contains(link.To);

    /// <summary>
    /// A link's relation, by its forward name, falling back to a plain relates-to link.
    /// </summary>
    /// <remarks>
    /// Link types are application-level here, so a mismatch means the file came from another
    /// deployment. The relationship between the two items is real either way; only its label is
    /// unavailable, and losing the label is a far smaller loss than losing the link.
    /// </remarks>
    public static Resolved<string> LinkType(
        string? exportedForward, ISet<string> targetForwardLabels, string fallbackLabel)
    {
        if (!string.IsNullOrWhiteSpace(exportedForward) && targetForwardLabels.Contains(exportedForward))
        {
            return new(exportedForward, Resolution.Matched);
        }
        return new(fallbackLabel, Resolution.Substituted,
            $"Link type \"{exportedForward}\" is not in this deployment; using \"{fallbackLabel}\".");
    }

    /// <summary>
    /// How an incoming item relates to what is already in the target project.
    /// </summary>
    public enum Collision
    {
        /// <summary>
        /// Nothing like it here.
        /// </summary>
        New,

        /// <summary>
        /// The file came from THIS project and this item's original ref still exists, so
        /// it is the same item and replace is safe to offer as the default.
        /// </summary>
        SameItem,

        /// <summary>
        /// An existing task has the same title. A hint, never an assumption.
        /// </summary>
        SameTitle,
    }

    /// <summary>
    /// Classifies an incoming task against the target.
    /// </summary>
    /// <remarks>
    /// The important half of this is what it does NOT do: a matching title is not treated as the
    /// same task. Titles collide honestly - "Update documentation" and "Fix flaky test" recur for
    /// years across unrelated work - and merging two different tasks is the one mistake here that
    /// deleting something cannot undo. So a title match is reported for review and still creates a
    /// new item unless a person says otherwise.
    ///
    /// A ref match is different, and only counts when the file came from this same project: then
    /// the ref is a real identity rather than a coincidence of wording.
    /// </remarks>
    public static Collision Classify(
        TaskExportItemDto item,
        string? exportedFromProjectKey,
        string targetProjectKey,
        ISet<string> existingRefs,
        ISet<string> existingTitles)
    {
        var sameProject = !string.IsNullOrWhiteSpace(exportedFromProjectKey)
            && string.Equals(exportedFromProjectKey, targetProjectKey, StringComparison.OrdinalIgnoreCase);

        if (sameProject && !string.IsNullOrWhiteSpace(item.Ref) && existingRefs.Contains(item.Ref))
        {
            return Collision.SameItem;
        }

        return !string.IsNullOrWhiteSpace(item.Title) && existingTitles.Contains(item.Title)
            ? Collision.SameTitle
            : Collision.New;
    }

    /// <summary>
    /// The existing container an incoming one JOINS rather than duplicating, by name.
    /// </summary>
    /// <remarks>
    /// The deliberate exception to "titles are not identities". A container - an epic, or any
    /// custom type that groups work - is named by a person to mean something: "Checkout rewrite" is
    /// a decision, not a description, and two of them in one project is a mistake rather than a
    /// coincidence. Joining is also the recoverable direction: an item can be moved out of an epic,
    /// whereas two epics half-full of the same work have to be merged by hand.
    ///
    /// Tasks get the opposite answer for the opposite reason - see <see cref="Classify"/>.
    /// </remarks>
    public static long? MatchContainer(
        string? title, IReadOnlyDictionary<string, long> existingContainersByTitle)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            return null;
        }
        return existingContainersByTitle.TryGetValue(title, out var id) ? id : null;
    }

    /// <summary>
    /// The story points an import adds to each existing sprint it joins.
    /// </summary>
    /// <remarks>
    /// Joining a sprint changes what that sprint is: 20 points committed becoming 34 is a different
    /// sprint, and a team lead should see that as arithmetic before agreeing rather than discover
    /// it afterwards.
    /// </remarks>
    public static IReadOnlyDictionary<string, int> SprintScopeChange(
        IEnumerable<TaskExportItemDto> items,
        ISet<string> targetSprintNames)
    {
        var change = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in items)
        {
            if (string.IsNullOrWhiteSpace(item.Sprint) || !targetSprintNames.Contains(item.Sprint!))
            {
                continue; // unresolved sprints import unassigned, so they change nothing
            }
            change.TryGetValue(item.Sprint!, out var running);
            change[item.Sprint!] = running + (item.StoryPoints ?? 0);
        }
        return change;
    }
}
