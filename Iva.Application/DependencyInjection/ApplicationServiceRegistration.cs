using Iva.Application.Services;
using Microsoft.Extensions.DependencyInjection;

namespace Iva.Application.DependencyInjection;

public static class ApplicationServiceRegistration
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddScoped<IAssistantService, AssistantService>();
        return services;
    }
}
