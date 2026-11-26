namespace Hampcoders.Electrolink.API.Shared.Application.Paging;

/// <summary>One page of a store-scoped listing (offset paging; HasMore instead of a total count).</summary>
public sealed record HierarchyPage<T>(IReadOnlyList<T> Items, int Page, int PageSize, bool HasMore);
