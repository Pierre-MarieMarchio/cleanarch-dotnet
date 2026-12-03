using AppTemplate.Application.Core.Common.Collections;
using AppTemplate.Application.Core.Common.Results;
using AppTemplate.Infrastructure.Persistence.Common.Queries;
using Shouldly;
using Xunit;

namespace AppTemplate.Infrastructure.Persistence.UnitTests.Common.Queries;

public sealed class PagesTests
{
    private static readonly DateTimeOffset _noon = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    private static readonly Probe[] _probes =
    [
        Probe.Numbered(4, "b", _noon),
        Probe.Numbered(1, "a", _noon.AddHours(-1)),
        Probe.Numbered(5, "c", _noon.AddHours(1)),
        Probe.Numbered(3, "b", _noon),
        Probe.Numbered(2, "b", _noon),
    ];

    [Fact]
    public void AnOffsetWindow_SkipsTheEarlierPages_InSortOrder()
    {
        var order = OrderOf("offset", "name");
        var paging = order.ToPageRequest(page: 2, pageSize: 2, cursor: null).Value;

        var window = Pages.OffsetWindow(_probes.AsQueryable(), paging, order.Sort, ProbeSortMap.Table).ToList();

        window.Select(probe => probe.Id).ShouldBe([IdOf(3), IdOf(4)]);
    }

    [Theory]
    [InlineData("name:asc", new[] { 1, 2, 3, 4, 5 })]
    [InlineData("at:desc", new[] { 5, 4, 3, 2, 1 })]
    public void AKeysetWalk_AcrossATie_ServesEveryRowOnce_InSortOrder(string sort, int[] expected)
    {
        var walked = WalkByCursor(sort, pageSize: 2);

        walked.Select(probe => probe.Id).ShouldBe(expected.Select(IdOf));
    }

    [Fact]
    public void TheLastKeysetPage_HasNoNextCursor()
    {
        var order = OrderOf("cursor", "name");
        var paging = order.ToPageRequest(page: null, pageSize: _probes.Length, cursor: null).Value;

        var page = KeysetPageOf(paging, order);

        page.Items.Count.ShouldBe(_probes.Length);
        page.NextCursor.ShouldBeNull("a full first page with nothing beyond it has nowhere to resume from.");
    }

    private static List<Probe> WalkByCursor(string sort, int pageSize)
    {
        var order = OrderOf("cursor", sort);
        var walked = new List<Probe>();
        string? cursor = null;

        do
        {
            var paging = order.ToPageRequest(page: null, pageSize, cursor, ProbePolicy.AtField).Value;
            var page = KeysetPageOf(paging, order);

            walked.AddRange(page.Items);
            cursor = page.NextCursor;
        }
        while (cursor is not null && walked.Count <= _probes.Length);

        return walked;
    }

    private static PagedResult<Probe> KeysetPageOf(PageRequest paging, CollectionOrder order)
    {
        var window = Pages.KeysetWindow(_probes.AsQueryable(), paging, order.Sort, ProbeSortMap.Table).ToList();

        return Pages.KeysetPage(window, paging, order.Sort, ProbeSortMap.Table);
    }

    private static CollectionOrder OrderOf(string paging, string sort) =>
        CollectionOrder.Parse(paging, sort, ProbePolicy.Instance).Value;

    private static Guid IdOf(int number) => Probe.Numbered(number, string.Empty).Id;
}
