using System.Text.Json.Serialization;

namespace FundingMonitor.ApiHost.Shared.ProblemDetails;

/// <summary>
///     Problem Details для ошибок валидации (400 Bad Request)
/// </summary>
public sealed class ApiValidationProblemDetails : ApiProblemDetails
{
    /// <summary>
    ///     Детали ошибок валидации по полям
    /// </summary>
    [JsonPropertyName("errors")]
    public Dictionary<string, string[]> Errors { get; init; } = new();
}
