using System.Reflection;
using Eleven.Application.Common.Dispatcher;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddValidatorsFromAssembly(assembly);

        services.AddScoped<IDispatcher, Dispatcher>();

        services.AddScoped<Eleven.Application.Common.Interfaces.IFileAccessService, Eleven.Application.Common.Services.FileAccessService>();

        // Register any IFileAccessRule implementations in assembly
        foreach (var ruleType in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false } && typeof(Eleven.Application.Common.Interfaces.IFileAccessRule).IsAssignableFrom(t)))
        {
            services.AddScoped(typeof(Eleven.Application.Common.Interfaces.IFileAccessRule), ruleType);
        }

        // Register any IDeletionGuard<T> implementations in assembly
        foreach (var guardType in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            foreach (var iface in guardType.GetInterfaces().Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(Eleven.Application.Common.Interfaces.IDeletionGuard<>)))
            {
                services.AddScoped(iface, guardType);
            }
        }

        RegisterHandlers(services, assembly);

        return services;
    }

    private static void RegisterHandlers(IServiceCollection services, Assembly assembly)
    {
        var handlerInterfaces = new[] { typeof(ICommandHandler<,>), typeof(IQueryHandler<,>) };

        foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
        {
            foreach (var iface in type.GetInterfaces().Where(i => i.IsGenericType))
            {
                var genericDef = iface.GetGenericTypeDefinition();
                if (handlerInterfaces.Contains(genericDef))
                {
                    services.AddScoped(iface, type);
                }
            }
        }
    }
}

