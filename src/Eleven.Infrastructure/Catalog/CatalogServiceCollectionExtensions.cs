using System.Reflection;
using Eleven.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;

namespace Eleven.Infrastructure.Catalog;

public static class CatalogServiceCollectionExtensions
{
    public static IServiceCollection AddCatalogServices(
        this IServiceCollection services,
        Assembly? infrastructureAssembly = null,
        Assembly? applicationAssembly = null)
    {
        var infraAssembly = infrastructureAssembly ?? typeof(CatalogServiceCollectionExtensions).Assembly;
        var appAssembly = applicationAssembly ?? typeof(IDeletionGuard<>).Assembly;
        var appAssemblyName = appAssembly.GetName().Name;

        var catalogTypes = infraAssembly.GetTypes()
            .Where(t => t.IsClass && !t.IsAbstract && !t.IsInterface && t.Namespace != null &&
                        (t.Namespace == "Eleven.Infrastructure.Catalog" || t.Namespace.StartsWith("Eleven.Infrastructure.Catalog.")));

        foreach (var implType in catalogTypes)
        {
            var interfaces = implType.GetInterfaces()
                .Where(i =>
                {
                    var assembly = i.IsGenericType ? i.GetGenericTypeDefinition().Assembly : i.Assembly;
                    return assembly.GetName().Name == appAssemblyName;
                });

            foreach (var iface in interfaces)
            {
                services.AddScoped(iface, implType);
            }
        }

        return services;
    }
}
