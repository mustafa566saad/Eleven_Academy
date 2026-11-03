using Eleven.Domain.Common;
using FluentAssertions;
using Xunit;

namespace Eleven.Domain.Tests.Common;

public class PagedResultTests
{
    [Fact]
    public void Create_ShouldCalculatePaginationMetricsCorrectly()
    {
        var items = new List<string> { "Item 1", "Item 2", "Item 3" };
        var pagedResult = PagedResult<string>.Create(items, totalCount: 25, page: 2, pageSize: 10);

        pagedResult.Items.Should().HaveCount(3);
        pagedResult.TotalCount.Should().Be(25);
        pagedResult.Page.Should().Be(2);
        pagedResult.PageSize.Should().Be(10);
        pagedResult.TotalPages.Should().Be(3);
        pagedResult.HasPreviousPage.Should().BeTrue();
        pagedResult.HasNextPage.Should().BeTrue();
    }

    [Fact]
    public void FirstPage_ShouldNotHavePreviousPage()
    {
        var pagedResult = PagedResult<int>.Create([1, 2], totalCount: 20, page: 1, pageSize: 10);

        pagedResult.HasPreviousPage.Should().BeFalse();
        pagedResult.HasNextPage.Should().BeTrue();
    }

    [Fact]
    public void LastPage_ShouldNotHaveNextPage()
    {
        var pagedResult = PagedResult<int>.Create([1, 2], totalCount: 20, page: 2, pageSize: 10);

        pagedResult.HasPreviousPage.Should().BeTrue();
        pagedResult.HasNextPage.Should().BeFalse();
    }

    [Fact]
    public void Empty_ShouldReturnZeroTotalCountAndEmptyItems()
    {
        var empty = PagedResult<string>.Empty();

        empty.Items.Should().BeEmpty();
        empty.TotalCount.Should().Be(0);
        empty.TotalPages.Should().Be(0);
        empty.HasPreviousPage.Should().BeFalse();
        empty.HasNextPage.Should().BeFalse();
    }
}

