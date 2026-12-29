using System.ComponentModel.DataAnnotations;
using System.Globalization;
using CoWorkingSpace.Api.Features.Visitors.Account;
using CoWorkingSpace.Api.Features.Visitors.Rules;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace CoWorkingSpace.Api.Features.Visitors.Api;

/// <summary>
/// What every address of the visitor app shares. Times in questions and
/// answers are what the clock in Cairo shows, without an offset
/// ("2027-01-12T14:00:00", rule 13.5). Money is in piastres.
/// </summary>
[ApiController]
[Route("api/visitor/v1")]
[Produces("application/json")]
[Authorize(AuthenticationSchemes = VisitorAuth.SchemeName)]
public abstract class VisitorController : ControllerBase
{
    /// <summary>
    /// "31.2156,29.9553", only when they let the app know. In a header and
    /// not in the address, so where someone is never ends up in a log.
    /// </summary>
    const string LocationHeader = "X-Location";

    protected VisitorIdentity Who => VisitorAuth.IdentityOf(User);

    protected GeoPoint? Location
    {
        get
        {
            var parts = Request.Headers[LocationHeader].ToString().Split(',');
            return parts.Length == 2
                && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var latitude)
                && double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var longitude)
                && Math.Abs(latitude) <= 90 && Math.Abs(longitude) <= 180
                    ? new GeoPoint(latitude, longitude)
                    : null;
        }
    }

    /// <summary>While bookings are turned off nothing new is held or booked.</summary>
    protected static void MustTakeBookings(VisitorOptions options)
    {
        if (!options.TakesBookings)
            throw new BadHttpRequestException("Booking is off for a moment. Try again later.", StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>"01225550000", however they typed it.</summary>
    protected static string CleanPhone(string typed) =>
        EgyptianMobile.Clean(typed) ?? throw new BadHttpRequestException("Enter an Egyptian mobile number.");

    protected static string CleanName(string typed) =>
        string.Join(' ', typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) is { Length: > 0 } name
            ? name
            : throw new BadHttpRequestException("Enter a name.");
}

/// <summary>A time on the clock in Cairo: no "Z" and no offset, which would mean another moment.</summary>
[AttributeUsage(AttributeTargets.Parameter | AttributeTargets.Property)]
public sealed class CairoClockAttribute() : ValidationAttribute("Send the time the clock in Cairo shows, such as 2027-01-12T14:00:00.")
{
    public override bool IsValid(object? value) =>
        value is null or DateTime { Kind: DateTimeKind.Unspecified, Year: > 2000 and < 2200 };
}
