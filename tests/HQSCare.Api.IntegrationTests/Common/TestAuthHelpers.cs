using System.Net;
using System.Net.Http.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

internal static class TestAuthHelpers
{
    public static async Task<string> GetAdminTokenAsync(this HttpClient client, CustomWebApplicationFactory factory)
    {
        var loginRequest = new { Identifier = factory.SeedAdminUsername!, Password = factory.SeedAdminPassword! };
        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", loginRequest);
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);
        return authData!.AccessToken;
    }

    public static async Task<(string Token, string Username, string Email, string Password, Guid UserId)> CreateAndLoginUserAsync(
        this HttpClient client,
        CustomWebApplicationFactory factory,
        string role = Roles.OrchardOwner)
    {
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"user_{unique}@hqscare.com";
        var password = "StrongPassword123!";

        var userId = await SeedUserAsync(factory, username, email, password, role: role);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);

        return (authData!.AccessToken, username, email, password, userId);
    }

    public static async Task<(string Token, string Username, string Email, string Password)> CreateAndLoginCustomerAsync(
        this HttpClient client,
        CustomWebApplicationFactory factory)
    {
        var result = await client.CreateAndLoginUserAsync(factory, Roles.OrchardOwner);
        return (result.Token, result.Username, result.Email, result.Password);
    }

    public static async Task<Guid> SeedUserAsync(
        WebApplicationFactory<Program> factory,
        string username,
        string email,
        string password,
        string fullName = "Test User",
        string role = Roles.OrchardOwner,
        string? phoneNumber = "0912345678")
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var user = User.Create(username, email, hasher.HashPassword(password), fullName, phoneNumber, role: role);
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user.Id;
    }

    public static async Task<(Guid UserId, string Username, string Email, string Password, AuthResponseDto Auth)> RegisterAndLoginUserAsync(
        this HttpClient client,
        CustomWebApplicationFactory factory,
        string? role = null)
    {
        var assignedRole = role ?? Roles.OrchardOwner;
        var unique = Guid.NewGuid().ToString("N")[..8];
        var username = $"user_{unique}";
        var email = $"user_{unique}@hqscare.com";
        var password = "StrongPassword123!";

        var userId = await SeedUserAsync(factory, username, email, password, role: assignedRole);

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { Identifier = username, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);

        return (userId, username, email, password, authData!);
    }
}
