using HQSCare.Application.Common.Models;
using NUnit.Framework;

namespace HQSCare.Application.UnitTests.Common;

[TestFixture]
public class PaginatedListTests
{
    [Test]
    public void Constructor_Should_Calculate_Metadata_Correctly()
    {
        var items = new List<string> { "item1", "item2" };
        const int totalCount = 10;
        const int pageNumber = 1;
        const int pageSize = 2;

        var paginatedList = new PaginatedList<string>(items, totalCount, pageNumber, pageSize);

        Assert.Multiple(() =>
        {
            Assert.That(paginatedList.Items, Has.Count.EqualTo(2));
            Assert.That(paginatedList.Metadata.PageNumber, Is.EqualTo(1));
            Assert.That(paginatedList.Metadata.PageSize, Is.EqualTo(2));
            Assert.That(paginatedList.Metadata.TotalCount, Is.EqualTo(10));
            Assert.That(paginatedList.Metadata.TotalPages, Is.EqualTo(5));
            Assert.That(paginatedList.Metadata.HasPreviousPage, Is.False);
            Assert.That(paginatedList.Metadata.HasNextPage, Is.True);
        });
    }

    [Test]
    public void Constructor_MiddlePage_Should_Have_Both_Previous_And_Next_Pages()
    {
        var items = new List<string> { "item3", "item4" };
        const int totalCount = 10;
        const int pageNumber = 3;
        const int pageSize = 2;

        var paginatedList = new PaginatedList<string>(items, totalCount, pageNumber, pageSize);

        Assert.Multiple(() =>
        {
            Assert.That(paginatedList.Metadata.HasPreviousPage, Is.True);
            Assert.That(paginatedList.Metadata.HasNextPage, Is.True);
        });
    }
}
