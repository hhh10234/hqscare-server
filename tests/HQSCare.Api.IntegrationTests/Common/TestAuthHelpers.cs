using System.Net;
using System.Net.Http.Json;
using HQSCare.Application.Common.Interfaces;
using HQSCare.Application.Features.Auth.DTOs;
using HQSCare.Domain.Constants;
using HQSCare.Domain.Entities;
using HQSCare.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NUnit.Framework;

namespace HQSCare.Api.IntegrationTests.Common;

internal static class TestAuthHelpers
{
    public static async Task<string> GetAdminTokenAsync(this HttpClient client, CustomWebApplicationFactory factory)
    {
        var loginRequest = new { Email = factory.SeedAdminEmail!, Password = factory.SeedAdminPassword! };
        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", loginRequest);
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);
        return authData!.AccessToken;
    }

    public static async Task<(string Token, string Email, string Password)> CreateAndLoginCustomerAsync(
        this HttpClient client)
    {
        var email = $"cust_{Guid.NewGuid():N}@hqscare.com";
        var password = "CustomerPassword123!";
        var regRequest = new
        {
            Email = email,
            Password = password,
            FullName = "Customer User",
            PhoneNumber = "0911223344"
        };
        var regResponse = await client.PostAsJsonAsync("/api/auth/register", regRequest);
        Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);
        return (authData!.AccessToken, email, password);
    }

    public static async Task RegisterUserAsync(
        this HttpClient client,
        string email,
        string password,
        string fullName)
    {
        var registerRequest = new
        {
            Email = email,
            Password = password,
            FullName = fullName,
            PhoneNumber = "0912345678"
        };

        var response = await client.PostAsJsonAsync("/api/auth/register", registerRequest);
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.Created));
    }

    public static async Task<(Guid UserId, string Email, string Password, AuthResponseDto Auth)> RegisterAndLoginUserAsync(
        this HttpClient client,
        CustomWebApplicationFactory factory,
        string? role = null)
    {
        var email = $"user_{Guid.NewGuid():N}@hqscare.com";
        var password = "StrongPassword123!";

        if (role == Roles.Admin)
        {
            using var scope = factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
            var adminUser = User.Create(email, hasher.HashPassword(password), "Test Admin", role: Roles.Admin);
            db.Users.Add(adminUser);
            await db.SaveChangesAsync();
        }
        else
        {
            var registerRequest = new
            {
                Email = email,
                Password = password,
                FullName = "Test Customer",
                PhoneNumber = "0912345678"
            };
            var regResponse = await client.PostAsJsonAsync("/api/auth/register", registerRequest);
            Assert.That(regResponse.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        }

        var loginResponse = await client.PostAsJsonAsync("/api/auth/login", new { Email = email, Password = password });
        Assert.That(loginResponse.StatusCode, Is.EqualTo(HttpStatusCode.OK));

        var authData = await loginResponse.Content.ReadFromJsonAsync<AuthResponseDto>(TestJsonOptions.CaseInsensitive);
        Assert.That(authData, Is.Not.Null);

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var user = await db.Users.AsNoTracking().FirstAsync(u => u.Email == email);
            return (user.Id, email, password, authData!);
        }
    }
}
