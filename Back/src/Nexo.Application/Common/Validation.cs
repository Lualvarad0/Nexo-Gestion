using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Nexo.Domain.Common;

namespace Nexo.Application.Common;

/// <summary>Decorador que valida la petición con FluentValidation antes de ejecutar el caso de uso.</summary>
internal sealed class ValidationDecorator<TRequest, TResponse>(
    IHandler<TRequest, TResponse> inner,
    IEnumerable<IValidator<TRequest>> validators) : IHandler<TRequest, TResponse>
{
    public async Task<Result<TResponse>> Handle(TRequest request, CancellationToken cancellationToken)
    {
        var failures = new List<FluentValidation.Results.ValidationFailure>();
        foreach (var validator in validators)
        {
            var result = await validator.ValidateAsync(request, cancellationToken);
            failures.AddRange(result.Errors);
        }

        if (failures.Count == 0) return await inner.Handle(request, cancellationToken);

        var details = failures
            .GroupBy(f => ToCamelCase(f.PropertyName))
            .ToDictionary(g => g.Key, g => g.Select(f => f.ErrorMessage).Distinct().ToArray());
        return new Error("validation.failed", "Revisa los datos ingresados.") { Details = details };
    }

    private static string ToCamelCase(string name) =>
        string.IsNullOrEmpty(name) ? name : char.ToLowerInvariant(name[0]) + name[1..];
}

public static class HandlerRegistration
{
    /// <summary>Registra cada <see cref="IHandler{TRequest,TResponse}"/> del ensamblado envuelto en el decorador de validación.</summary>
    public static IServiceCollection AddHandlersFrom(this IServiceCollection services, Assembly assembly)
    {
        var handlers = assembly.GetTypes()
            .Where(t => t is { IsAbstract: false, IsInterface: false, IsGenericTypeDefinition: false })
            .SelectMany(t => t.GetInterfaces()
                .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IHandler<,>))
                .Select(i => (Implementation: t, Service: i)));

        foreach (var (implementation, service) in handlers)
        {
            services.AddScoped(implementation);
            var decorator = typeof(ValidationDecorator<,>).MakeGenericType(service.GetGenericArguments());
            services.AddScoped(service, sp => ActivatorUtilities.CreateInstance(sp, decorator, sp.GetRequiredService(implementation)));
        }

        services.AddValidatorsFromAssembly(assembly, includeInternalTypes: true);
        return services;
    }

    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<Inventory.StockLedger>();
        services.AddScoped<Inventory.InventoryAccess>();
        services.AddScoped<Inventory.InventoryService>();
        services.AddScoped<Inventory.ToolService>();
        services.AddScoped<Inventory.MaterialsService>();
        return services.AddHandlersFrom(typeof(HandlerRegistration).Assembly);
    }
}
