using System.Text.Json;

namespace MockInterview.Api;

public static class ApiResults
{
    /// <summary>An error whose message the frontend shows to the user.</summary>
    public static IResult Error(string message, int statusCode) =>
        Results.Problem(detail: message, statusCode: statusCode);

    /// <summary>The name used for enum values in API responses, e.g. "inProgress".</summary>
    public static string ToApiName<T>(this T value) where T : struct, Enum =>
        JsonNamingPolicy.CamelCase.ConvertName(value.ToString());
}
