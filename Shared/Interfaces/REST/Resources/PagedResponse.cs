using Hampcoders.Electrolink.API.Shared.Application.Paging;
using Microsoft.AspNetCore.Mvc;

namespace Hampcoders.Electrolink.API.Shared.Interfaces.REST.Resources;

/// <summary>
///     Pagination query of every list endpoint: <c>?page=1&amp;pageSize=20</c>. Out-of-range values are clamped
///     (page &gt;= 1, 1 &lt;= pageSize &lt;= <see cref="MaxPageSize"/>) rather than rejected.
/// </summary>
public sealed class PageRequest
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;
    /// <summary>Upper bound of page so that (page - 1) * pageSize always fits an int offset.</summary>
    public const int MaxPage = int.MaxValue / MaxPageSize;

    private int _page = 1;
    private int _pageSize = DefaultPageSize;

    [FromQuery(Name = "page")]
    public int Page { get => _page; set => _page = Math.Clamp(value, 1, MaxPage); }

    [FromQuery(Name = "pageSize")]
    public int PageSize { get => _pageSize; set => _pageSize = Math.Clamp(value, 1, MaxPageSize); }

    public int Skip => (Page - 1) * PageSize;

    public static PageRequest Of(int page, int pageSize) => new() { Page = page, PageSize = pageSize };
}

public static class PagedResponse
{
    /// <summary>Pages a complete, already ordered sequence (used where the query returns a bounded set).</summary>
    public static PagedResult<T> From<T>(IEnumerable<T> source, PageRequest request) =>
        PagedResult.From(source, request.Page, request.PageSize);

    public static PagedResult<T> Create<T>(IReadOnlyList<T> items, PageRequest request, long totalItems) =>
        PagedResult<T>.Of(items, request.Page, request.PageSize, totalItems);
}
