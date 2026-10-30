using AgilePlanner.ApiService.Repositories.Interfaces;
using AgilePlanner.ApiService.Repositories.Search;
using AutoMapper;
using System.Collections.Generic;

namespace AgilePlanner.ApiService.Profiles;

/// <summary>
/// The flat filter the search page, the export's search scope and the plugin data surface still
/// send (<see cref="CardQuery"/>), as a <see cref="CardSearch"/> for the one search engine
/// (Specs/AdvancedSearch.md D5).
/// </summary>
/// <remarks>
/// Each filter keeps the meaning it always had: the term matches the title or a ref's number, the
/// state its name ignoring case, the tag its exact spelling. One sort key, defaulting to most
/// recently updated. Running these through the same compiler as POST cards/search means there is
/// one implementation of every condition, not two that drift.
/// </remarks>
public class CardQueryProfile : Profile
{
    public CardQueryProfile()
    {
        CreateMap<CardQuery, CardSearch>()
            .ForMember(d => d.Where, o => o.MapFrom(q => Where(q)))
            .ForMember(d => d.Sort, o => o.MapFrom(q => Sort(q)));
    }

    private static CardCondition? Where(CardQuery query)
    {
        var conditions = new List<CardCondition>();
        if (!string.IsNullOrWhiteSpace(query.Term))
        {
            conditions.Add(new FieldCondition(CardSearchField.Text, SearchOperator.Contains, [query.Term]));
        }
        if (query.TypeId is long type)
        {
            conditions.Add(new FieldCondition(CardSearchField.Type, SearchOperator.In, [type]));
        }
        if (!string.IsNullOrWhiteSpace(query.State))
        {
            conditions.Add(new FieldCondition(CardSearchField.State, SearchOperator.In, [query.State.Trim()]));
        }
        if (query.AssignedUserId is { } assignee)
        {
            conditions.Add(new FieldCondition(CardSearchField.Assignee, SearchOperator.In, [assignee]));
        }
        if (!string.IsNullOrWhiteSpace(query.Tag))
        {
            conditions.Add(new FieldCondition(CardSearchField.Tag, SearchOperator.In, [query.Tag.Trim()]));
        }
        return conditions.Count switch
        {
            0 => null,
            1 => conditions[0],
            _ => new AllCondition(conditions),
        };
    }

    private static IReadOnlyList<CardSortKey> Sort(CardQuery query) =>
    [
        new CardSortKey(query.Sort switch
        {
            "ref" => CardSearchField.Ref,
            "type" => CardSearchField.Type,
            "state" => CardSearchField.State,
            "assignee" => CardSearchField.Assignee,
            "created" => CardSearchField.Created,
            "due" => CardSearchField.Due,
            "priority" => CardSearchField.Priority,
            "title" => CardSearchField.Title,
            _ => CardSearchField.Updated,
        }, query.Descending),
    ];
}
