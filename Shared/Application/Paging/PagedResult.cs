namespace Hampcoders.Electrolink.API.Shared.Application.Paging;

/// <summary>
///     The single envelope of every paginated list: <c>{ items, page, pageSize, totalItems, totalPages }</c>.
///     <c>totalPages</c> is 0 when there are no items; a client has more pages while <c>page &lt; totalPages</c>.
/// </summary>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, long TotalItems, int TotalPages)
{
    /// <summary>A page whose items were already selected by the data source, with the total of the whole result.</summary>
    public static PagedResult<T> Of(IReadOnlyList<T> items, int page, int pageSize, long totalItems) =>
        new(items, page, pageSize, totalItems, pageSize <= 0 ? 0 : (int)((totalItems + pageSize - 1) / pageSize));

    public PagedResult<TOut> Map<TOut>(Func<T, TOut> map) => new(Items.Select(map).ToList(), Page, PageSize, TotalItems, TotalPages);
}

public static class PagedResult
{
    /// <summary>Pages a complete, already ordered sequence (used where the query returns a bounded set).</summary>
    public static PagedResult<T> From<T>(IEnumerable<T> source, int page, int pageSize)
    {
        var all = source as IReadOnlyCollection<T> ?? source.ToList();
        return PagedResult<T>.Of(all.Skip((page - 1) * pageSize).Take(pageSize).ToList(), page, pageSize, all.Count);
    }
}
