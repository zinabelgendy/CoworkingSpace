using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Api;
using CoWorkingSpace.Api.Features.Visitors.Bookings;
using CoWorkingSpace.Api.Features.Visitors.Inbox;
using CoWorkingSpace.Api.Features.Visitors.Places;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace CoWorkingSpace.Api.Features.Visitors;

/// <summary>
/// The server side of the visitor app: finding a workspace and booking it.
/// Everything of it is in this folder, with its own tables, logins and
/// limits, so the workspace app works the same with or without it.
/// </summary>
public static class VisitorFeature
{
    public const string Path = "/api/visitor/v1";

    public static IServiceCollection AddVisitors(
        this IServiceCollection services, IConfiguration config, IHostEnvironment environment)
    {
        var options = config.GetSection(VisitorOptions.Section).Get<VisitorOptions>() ?? new();
        Check(options, environment);
        services.AddSingleton(options);

        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, VisitorAuth>(VisitorAuth.SchemeName, null);
        services.AddScoped<VisitorSessions>();
        services.AddScoped<LoginCodes>();
        services.AddScoped<VisitorAccounts>();
        services.AddScoped<SavedPlaces>();
        // The company that sends the codes, once it is chosen:
        // services.AddScoped<ICodeSender, …>();

        services.AddScoped<ListedPlaces>();
        services.AddScoped<LongTermBookings>();
        services.AddScoped<Occupancy>();
        services.AddScoped<PlaceFinder>();
        services.AddScoped<Holds>();
        services.AddSingleton<FrontDesk>();
        services.AddScoped<RoomTours>();
        services.AddScoped<MyBookings>();
        services.AddScoped<VisitorInbox>();

        if (!options.Enabled)
            services.AddControllers().ConfigureApplicationPartManager(parts => parts.FeatureProviders.Add(new Hidden()));
        return services;
    }

    /// <summary>That answer holds a token, like the ones of /api/auth: never compressed.</summary>
    public static bool IsSessionStart(HttpContext http) => http.Request.Path.StartsWithSegments(Path + "/session");

    /// <summary>Refuses to start with a setting that would let anyone in.</summary>
    static void Check(VisitorOptions options, IHostEnvironment environment)
    {
        if (options.TestCode is null) return;
        if (!environment.IsDevelopment())
            throw new InvalidOperationException("Visitors:TestCode signs in to any number. Remove it on a real server.");
        if (options.TestCode.Length != VisitorRules.CodeLength || !options.TestCode.All(char.IsAsciiDigit))
            throw new InvalidOperationException($"Visitors:TestCode must be {VisitorRules.CodeLength} digits.");
    }

    /// <summary>Takes the visitor app's addresses away, as if they were never written: they answer 404.</summary>
    sealed class Hidden : IApplicationFeatureProvider<ControllerFeature>
    {
        public void PopulateFeature(IEnumerable<ApplicationPart> parts, ControllerFeature feature)
        {
            foreach (var controller in feature.Controllers.Where(c => c.IsSubclassOf(typeof(VisitorController))).ToList())
                feature.Controllers.Remove(controller);
        }
    }
}
