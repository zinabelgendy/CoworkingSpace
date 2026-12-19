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
        services.AddScoped<WhatsAppService>();
        services.AddHttpClient<WhatsAppClient>((provider, http) =>
        {
            http.BaseAddress = new Uri(provider.GetRequiredService<IConfiguration>()["WhatsApp:GraphUrl"]!);
            // Uploading the PDF and sending it must fit in the app's 20 seconds.
            http.Timeout = TimeSpan.FromSeconds(9);
        });
        // add each new service here as you create it

        return services;
    }
}