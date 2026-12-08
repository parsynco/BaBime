namespace InsuHub.SuperAdmin.Infrastructure;

/// <summary>
/// Generic server-side paging result used by SuperAdmin list pages.
/// </summary>
public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int TotalCount,
    int Page,
    int PageSize)
{
    public int PageCount => TotalCount == 0
        ? 1
        : ((TotalCount - 1) / PageSize) + 1;

    public bool HasPrevious => Page > 1;

    public bool HasNext => Page < PageCount;

    public static PagedResult<T> Empty(int page = 1, int pageSize = 20) =>
        new(Array.Empty<T>(), 0, page, pageSize);

    public static PagedResult<T> From(IEnumerable<T> source, int page, int pageSize)
    {
        if (page < 1) page = 1;
        if (pageSize < 1) pageSize = 20;
        var list = source.ToList();
        var total = list.Count;
        var items = list.Skip((page - 1) * pageSize).Take(pageSize).ToList();
        return new PagedResult<T>(items, total, page, pageSize);
    }
}
