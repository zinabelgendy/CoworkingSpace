using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;

namespace CoWorkingSpace.Api.Common;

public static class ServiceRegistration
{
    public static IServiceCollection AddCoWorkingServices(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddScoped<ICurrentWorkspace, CurrentWorkspace>();

        services.AddSingleton<IPinHasher, PinHasher>();

        services.AddScoped<ISpacesService, SpacesService>();
        services.AddScoped<IStaffService, StaffService>();

        services.AddScoped<ICustomerService, CustomerService>();
        // add each new service here as you create it

        return services;
    }
}