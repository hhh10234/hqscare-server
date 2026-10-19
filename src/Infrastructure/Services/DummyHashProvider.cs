using HQSCare.Application.Common.Interfaces;

namespace HQSCare.Infrastructure.Services;

internal sealed class DummyHashProvider(IPasswordHasher passwordHasher) : IDummyHashProvider
{
    public string DummyHash { get; } = passwordHasher.HashPassword("DummySecretPassword#123!");
}
