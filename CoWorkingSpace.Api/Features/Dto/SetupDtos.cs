using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>The workspace setup as the app sends and reads it.</summary>
public record SetupDocument(
    [Range(1, 1000)] int Version,
    JsonElement Document,
    DateTimeOffset? UpdatedAt = null);
