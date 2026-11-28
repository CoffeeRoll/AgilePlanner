using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// A part of a card that a search can test or sort by, and how: the card properties it reads,
    /// the condition each operator compiles to, and its order (Specs/AdvancedSearch.md D5).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The repository's vocabulary, not the user's: the search syntax's keys (Services/Search,
    /// <c>SearchFields</c>) map onto these. Each field is one line below, naming its kind and the
    /// property it reads. The kinds, in <c>CardSearchField.Kinds.cs</c>, hold the conditions and
    /// orders, so a new field of an existing kind is one line here and one in the registry.
    /// </para>
    /// <para>
    /// A field key only ever selects one of these, so nothing a person types can name a column.
    /// <see cref="Reads"/> is what lets a test check that every property a card stores is either
    /// searchable or listed as not, with the reason, so a new property cannot be forgotten.
    /// </para>
    /// </remarks>
    public abstract partial class CardSearchField
    {
        public static CardSearchField Text { get; } = new FreeTextField();
        public static CardSearchField Ref { get; } = new RefField();
        public static CardSearchField Project { get; } = new IdField(nameof(Project), c => c.ProjectId);
        public static CardSearchField Type { get; } = new IdField(nameof(Type), c => c.CardTypeId);
        public static CardSearchField State { get; } = new NameField(nameof(State), c => c.State);
        public static CardSearchField Assignee { get; } = new AssigneeField();
        public static CardSearchField Creator { get; } = new NameField(nameof(Creator), c => c.CreatedByName);
        public static CardSearchField Priority { get; } = new NumberField(nameof(Priority), c => c.Priority);
        public static CardSearchField Points { get; } = new NumberField(nameof(Points), c => c.StoryPoints);
        public static CardSearchField Estimate { get; } = new NumberField(nameof(Estimate), c => c.AllocatedMinutes);
        public static CardSearchField Spent { get; } = new NumberField(nameof(Spent), c => c.SpentMinutes);
        public static CardSearchField Sprint { get; } = new OptionalIdField(nameof(Sprint), c => c.SprintId);
        // A card has one parent. Epic and ProgramEpic are the older names for it, kept so a saved
        // search still means what it meant: the card's container.
        public static CardSearchField Epic { get; } = new OptionalIdField(nameof(Epic), c => c.ParentId);
        public static CardSearchField Parent { get; } = new OptionalIdField(nameof(Parent), c => c.ParentId);
        public static CardSearchField ProgramEpic { get; } = new OptionalIdField(nameof(ProgramEpic), c => c.ParentId);
        public static CardSearchField Tag { get; } = new TagField();
        public static CardSearchField Start { get; } = new DateField(nameof(Start), c => c.StartDate);
        public static CardSearchField Due { get; } = new DateField(nameof(Due), c => c.DueDate);
        public static CardSearchField Created { get; } = new DateField(nameof(Created), c => c.CreatedAt);
        public static CardSearchField Updated { get; } = new DateField(nameof(Updated), c => c.UpdatedAt);
        public static CardSearchField Completed { get; } = new DateField(nameof(Completed), c => c.CompletedAt);
        public static CardSearchField Title { get; } = new TextField(nameof(Title), c => c.Title);
        public static CardSearchField Description { get; } = new TextField(nameof(Description), c => c.Description);
        public static CardSearchField BlockedReason { get; } = new TextField(nameof(BlockedReason), c => c.BlockedReason);
        public static CardSearchField Comment { get; } = new CommentField();
        public static CardSearchField Linked { get; } = new LinkedField();
        public static CardSearchField Flagged { get; } = new FlagField(nameof(Flagged), c => c.IsFlagged);
        public static CardSearchField Blocked { get; } = new FlagField(nameof(Blocked), c => c.IsBlocked);

        private protected CardSearchField(string name, params LambdaExpression[] reads)
        {
            Name = name;
            Reads = reads.SelectMany(PropertiesRead).Distinct().ToList();
        }

        public string Name { get; }

        /// <summary>
        /// The card properties it reads, by name.
        /// </summary>
        public IReadOnlyCollection<string> Reads { get; }

        /// <summary>
        /// The test an operator and its values make, every value already resolved to what is stored
        /// (see <see cref="FieldCondition"/> for their types).
        /// </summary>
        public abstract Expression<Func<Card, bool>> Compile(
            SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db);

        /// <summary>
        /// The query in this field's order, first or after the keys already applied. Only a field
        /// the registry marks sortable is ever asked.
        /// </summary>
        public virtual IOrderedQueryable<Card> Order(
            IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
            throw new NotSupportedException($"{Name} has no order.");

        public override string ToString() => Name;

        private protected ArgumentOutOfRangeException Unsupported(SearchOperator op) =>
            new(nameof(op), op, $"{Name} does not take {op}.");

        /// <summary>
        /// A property for <see cref="Reads"/>, typed so a lambda can be written for it.
        /// </summary>
        private protected static LambdaExpression Reading<T>(Expression<Func<Card, T>> property) => property;

        private static IEnumerable<string> PropertiesRead(LambdaExpression lambda)
        {
            var found = new PropertyFinder(lambda.Parameters[0]);
            found.Visit(lambda.Body);
            return found.Names;
        }

        private sealed class PropertyFinder(ParameterExpression card) : ExpressionVisitor
        {
            public List<string> Names { get; } = [];

            protected override Expression VisitMember(MemberExpression node)
            {
                if (node.Expression == card)
                {
                    Names.Add(node.Member.Name);
                }
                return base.VisitMember(node);
            }
        }
    }
}
