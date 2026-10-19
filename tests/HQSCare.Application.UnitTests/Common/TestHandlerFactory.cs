using System.Collections.Concurrent;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HQSCare.Application.UnitTests.Common;

public sealed class TestServiceProvider : IServiceProvider
{
    private readonly Dictionary<Type, object> _services = [];
    private readonly ConcurrentDictionary<Type, object> _loggerCache = [];

    public TestServiceProvider Register<TService>(TService implementation) where TService : notnull
    {
        _services[typeof(TService)] = implementation;
        return this;
    }

    public TestServiceProvider Register(Type serviceType, object implementation)
    {
        _services[serviceType] = implementation;
        return this;
    }

    public object? GetService(Type serviceType)
    {
        if (_services.TryGetValue(serviceType, out var service))
        {
            return service;
        }

        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(ILogger<>))
        {
            return _loggerCache.GetOrAdd(serviceType, st =>
            {
                var targetType = st.GetGenericArguments()[0];
                var loggerType = typeof(RecordingLogger<>).MakeGenericType(targetType);
                return Activator.CreateInstance(loggerType)!;
            });
        }

        if (serviceType.IsGenericType && serviceType.GetGenericTypeDefinition() == typeof(IOptions<>))
        {
            var optionsType = serviceType.GetGenericArguments()[0];
            var optionsInstance = Activator.CreateInstance(optionsType)!;
            var createMethod = typeof(Options).GetMethod(nameof(Options.Create))!.MakeGenericMethod(optionsType);
            return createMethod.Invoke(null, [optionsInstance]);
        }

        return null;
    }

    public RecordingLogger<T> GetRecordingLogger<T>()
    {
        return (RecordingLogger<T>)GetService(typeof(ILogger<T>))!;
    }
}

public static class TestHandlerFactory
{
    public static THandler Create<THandler>(IServiceProvider provider)
    {
        return ActivatorUtilities.CreateInstance<THandler>(provider);
    }
}
