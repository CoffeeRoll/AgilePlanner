using AgilePlanner.DataAccess.PlannerContext.Data;
using AgilePlanner.DataAccess.PlannerContext.Entities.Planner;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using static AgilePlanner.ApiService.Repositories.Search.CardExpressions;

namespace AgilePlanner.ApiService.Repositories.Search
{
    /// <summary>
    /// The kinds of card field, each with the conditions its operators compile to and its order.
    /// </summary>
    public abstract partial class CardSearchField
    {
        /// <summary>
        /// Free text: the title contains it, or it is a card's ref. A ref with its project's key
        /// ("AGP-42") is that one card; a bare number ("42") is that number in any project searched.
        /// </summary>
        private sealed class FreeTextField() : CardSearchField(nameof(Text), Reading(c => c.Title), Reading(c => c.Number))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db) =>
                op == SearchOperator.Contains
                    ? AnyOf(values.Cast<string>().Select(value => TitleOrRef(value, db)))
                    : throw Unsupported(op);

            private static Expression<Func<Card, bool>> TitleOrRef(string value, ApplicationDbContext db)
            {
                var text = value.Trim().ToLowerInvariant();
                var dash = text.LastIndexOf('-');
                int? number = int.TryParse(dash >= 0 ? text[(dash + 1)..] : text, out var parsed) ? parsed : null;
                if (number is null)
                {
                    return c => c.Title.ToLower().Contains(text);
                }
                if (dash <= 0)
                {
                    return c => c.Title.ToLower().Contains(text) || c.Number == number;
                }
                // The key matters: every project has a card 42, so "AGP-42" read as 42 alone found
                // them all, and a typeahead's short list could leave out the one card asked for.
                // Keys are stored in capitals.
                var key = text[..dash].ToUpperInvariant();
                var projects = db.Set<Project>();
                return c => c.Title.ToLower().Contains(text)
                    || (c.Number == number && projects.Any(p => p.Id == c.ProjectId && p.Key == key));
            }
        }

        /// <summary>
        /// Words in a text property, matched by "contains", ignoring case.
        /// </summary>
        private sealed class TextField(string name, Expression<Func<Card, string?>> property) : CardSearchField(name, property)
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db) => op switch
                {
                    SearchOperator.Has => On(property, v => v != null && v != ""),
                    SearchOperator.Contains => AnyOf(values.Cast<string>().Select(value =>
                    {
                        var lowered = value.ToLowerInvariant();
                        return On(property, v => v != null && v.ToLower().Contains(lowered));
                    })),
                    _ => throw Unsupported(op),
                };

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                Then(query, first, property, descending);
        }

        /// <summary>
        /// A name, matched whole and ignoring case: a workflow state, a creator's username. Values
        /// arrive lowercased.
        /// </summary>
        private sealed class NameField(string name, Expression<Func<Card, string>> property) : CardSearchField(name, property)
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                if (op != SearchOperator.In)
                {
                    throw Unsupported(op);
                }
                var names = values.Cast<string>().Select(v => v.ToLowerInvariant()).ToList();
                return On(property, v => names.Contains(v.ToLower()));
            }

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                Then(query, first, property, descending);
        }

        /// <summary>
        /// A record every card belongs to, by id: its project, its type.
        /// </summary>
        private sealed class IdField(string name, Expression<Func<Card, long>> property) : CardSearchField(name, property)
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                if (op != SearchOperator.In)
                {
                    throw Unsupported(op);
                }
                var ids = values.Cast<long>().ToList();
                return On(property, v => ids.Contains(v));
            }

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                Then(query, first, property, descending);
        }

        /// <summary>
        /// The card itself, by id, in the order refs read: by project, then number.
        /// </summary>
        private sealed class RefField()
            : CardSearchField(nameof(Ref), Reading(c => c.Id), Reading(c => c.ProjectId), Reading(c => c.Number))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                if (op != SearchOperator.In)
                {
                    throw Unsupported(op);
                }
                var ids = values.Cast<long>().ToList();
                return c => ids.Contains(c.Id);
            }

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                Then(Then(query, first, c => c.ProjectId, descending), false, c => c.Number, descending);
        }

        /// <summary>
        /// A record a card can be linked to or not, by id: a sprint, an epic, a parent.
        /// </summary>
        private sealed class OptionalIdField(string name, Expression<Func<Card, long?>> property) : CardSearchField(name, property)
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                switch (op)
                {
                    case SearchOperator.Has:
                        return On(property, v => v != null);
                    case SearchOperator.In:
                        var ids = values.Cast<long>().ToList();
                        return On(property, v => v != null && ids.Contains(v.Value));
                    default:
                        throw Unsupported(op);
                }
            }
        }

        /// <summary>
        /// The person a card is assigned to, by user id.
        /// </summary>
        /// <remarks>
        /// Sorted by the name the results show, first name falling back to username, which needs the
        /// user row: the subquery is written inline because a lambda held in a variable would be a
        /// delegate EF cannot translate.
        /// </remarks>
        private sealed class AssigneeField() : CardSearchField(nameof(Assignee), Reading(c => c.AssignedUserId))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                switch (op)
                {
                    case SearchOperator.Has:
                        return c => c.AssignedUserId != null;
                    case SearchOperator.In:
                        var ids = values.Cast<Guid>().ToList();
                        return c => c.AssignedUserId != null && ids.Contains(c.AssignedUserId.Value);
                    default:
                        throw Unsupported(op);
                }
            }

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db)
            {
                var users = db.Users;
                return Then(
                    Then(
                        Then(query, first, c => c.AssignedUserId == null, false),
                        false,
                        c => users.Where(u => u.Id == c.AssignedUserId).Select(u => u.FirstName ?? u.Username).FirstOrDefault(),
                        descending),
                    false,
                    c => users.Where(u => u.Id == c.AssignedUserId).Select(u => u.LastName).FirstOrDefault(),
                    descending);
            }
        }

        /// <summary>
        /// A number that can be empty: priority, story points, minutes. Empty values sort last.
        /// </summary>
        private sealed class NumberField : CardSearchField
        {
            private readonly Func<SearchOperator, IReadOnlyList<object>, Expression<Func<Card, bool>>> _compile;
            private readonly Func<IQueryable<Card>, bool, bool, IOrderedQueryable<Card>> _order;

            public NumberField(string name, Expression<Func<Card, int?>> property) : base(name, property)
            {
                _compile = (op, values) => Ordered(op, values, property);
                _order = (query, first, descending) => EmptyLast(query, first, property, descending);
            }

            public NumberField(string name, Expression<Func<Card, long?>> property) : base(name, property)
            {
                _compile = (op, values) => Ordered(op, values, property);
                _order = (query, first, descending) => EmptyLast(query, first, property, descending);
            }

            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db) =>
                op == SearchOperator.Contains ? throw Unsupported(op) : _compile(op, values);

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                _order(query, first, descending);
        }

        /// <summary>
        /// A date, compared by day (<see cref="DateRange"/>). One that can be empty sorts its empty
        /// values last.
        /// </summary>
        private sealed class DateField : CardSearchField
        {
            private readonly Expression<Func<Card, DateTime?>> _property;
            private readonly Expression<Func<Card, DateTime>>? _neverEmpty;

            public DateField(string name, Expression<Func<Card, DateTime?>> property) : base(name, property)
            {
                _property = property;
            }

            public DateField(string name, Expression<Func<Card, DateTime>> property) : base(name, property)
            {
                _property = Nullable(property);
                _neverEmpty = property;
            }

            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db) =>
                op == SearchOperator.Contains ? throw Unsupported(op) : Dates(op, values, _property);

            public override IOrderedQueryable<Card> Order(
                IQueryable<Card> query, bool first, bool descending, ApplicationDbContext db) =>
                _neverEmpty is null
                    ? EmptyLast(query, first, _property, descending)
                    : Then(query, first, _neverEmpty, descending);
        }

        /// <summary>
        /// The tags. Values arrive as the exact spellings stored, so a plain Contains matches them:
        /// a lambda over the elements of the array is a shape EF cannot always translate.
        /// </summary>
        private sealed class TagField() : CardSearchField(nameof(Tag), Reading(c => c.Tags))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db) => op switch
                {
                    SearchOperator.Has => c => c.Tags.Any(),
                    SearchOperator.In => AnyOf(values.Cast<string>()
                        .Select(tag => (Expression<Func<Card, bool>>)(c => c.Tags.Contains(tag)))),
                    _ => throw Unsupported(op),
                };
        }

        /// <summary>
        /// The card's live comments: one whose body contains the words, as an EXISTS.
        /// </summary>
        private sealed class CommentField() : CardSearchField(nameof(Comment), Reading(c => c.Id))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                var comments = db.Set<CardComment>();
                return op switch
                {
                    SearchOperator.Has => c => comments.Any(m => m.CardId == c.Id && !m.IsDeleted),
                    SearchOperator.Contains => AnyOf(values.Cast<string>().Select(value =>
                    {
                        var lowered = value.ToLowerInvariant();
                        return (Expression<Func<Card, bool>>)(c =>
                            comments.Any(m => m.CardId == c.Id && !m.IsDeleted && m.Body.ToLower().Contains(lowered)));
                    })),
                    _ => throw Unsupported(op),
                };
            }
        }

        /// <summary>
        /// Cards linked to this one, either way and by any link type.
        /// </summary>
        private sealed class LinkedField() : CardSearchField(nameof(Linked), Reading(c => c.Id))
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                var links = db.Set<CardLink>();
                switch (op)
                {
                    case SearchOperator.Has:
                        return c => links.Any(l => l.SourceCardId == c.Id || l.TargetCardId == c.Id);
                    case SearchOperator.In:
                        var ids = values.Cast<long>().ToList();
                        return c => links.Any(l =>
                            (l.SourceCardId == c.Id && ids.Contains(l.TargetCardId))
                            || (l.TargetCardId == c.Id && ids.Contains(l.SourceCardId)));
                    default:
                        throw Unsupported(op);
                }
            }
        }

        /// <summary>
        /// A yes-or-no flag: flagged, blocked.
        /// </summary>
        private sealed class FlagField(string name, Expression<Func<Card, bool>> property) : CardSearchField(name, property)
        {
            public override Expression<Func<Card, bool>> Compile(
                SearchOperator op, IReadOnlyList<object> values, ApplicationDbContext db)
            {
                if (op != SearchOperator.In)
                {
                    throw Unsupported(op);
                }
                var flags = values.Cast<bool>().ToList();
                return On(property, v => flags.Contains(v));
            }
        }
    }
}
