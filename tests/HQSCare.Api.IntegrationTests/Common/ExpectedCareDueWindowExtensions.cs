using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HQSCare.Api.IntegrationTests.Common;

/// <summary>
/// Seeds care tasks on dates that the due-window rule would reject today, such as history recorded before the rule existed.
/// </summary>
internal static class ExpectedCareDueWindowExtensions
{
    /// <summary>Runs <paramref name="create"/> as if the occurrence were due on <paramref name="date"/>, then restores its window.</summary>
    internal static T WithDueWindowOn<T>(this ExpectedCare? expectedCare, DateOnly date, Func<T> create)
    {
        if (expectedCare is null)
        {
            return create();
        }

        var (start, end) = (expectedCare.DueWindowStart, expectedCare.DueWindowEnd);
        SetWindow(expectedCare, date, date);
        try
        {
            return create();
        }
        finally
        {
            SetWindow(expectedCare, start, end);
        }
    }

    /// <summary>Saves a wider due window, so a request may use any date between the two days.</summary>
    internal static async Task OpenDueWindowAsync(this IServiceProvider services, Guid expectedCareId, DateOnly start, DateOnly end)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var updated = await db.ExpectedCares.Where(care => care.Id == expectedCareId)
            .ExecuteUpdateAsync(care => care
                .SetProperty(item => item.DueWindowStart, start)
                .SetProperty(item => item.DueWindowEnd, end));
        if (updated != 1)
        {
            throw new InvalidOperationException($"Expected care {expectedCareId} was not found.");
        }
    }

    private static void SetWindow(ExpectedCare expectedCare, DateOnly start, DateOnly end)
    {
        typeof(ExpectedCare).GetProperty(nameof(ExpectedCare.DueWindowStart))!.SetValue(expectedCare, start);
        typeof(ExpectedCare).GetProperty(nameof(ExpectedCare.DueWindowEnd))!.SetValue(expectedCare, end);
    }
}
