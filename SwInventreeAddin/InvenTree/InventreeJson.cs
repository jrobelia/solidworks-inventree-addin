using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text.Json;

namespace SwInventreeAddin.InvenTree
{
    /// <summary>
    /// Lenient readers for InvenTree JSON payloads and the shared failure check
    /// for InvenTree responses. A missing or mistyped field reads as the type's
    /// empty value rather than throwing.
    /// </summary>
    internal static class InventreeJson
    {
        public static bool HasProperty(JsonElement element, string propertyName) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out _);

        public static string GetString(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var prop)
                ? prop.GetString() ?? string.Empty
                : string.Empty;

        public static int GetInt(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetInt32() : 0;

        public static decimal GetDecimal(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var prop)) return 0m;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var d)) return d;
            if (prop.ValueKind == JsonValueKind.String &&
                decimal.TryParse(prop.GetString(), NumberStyles.Any,
                                 CultureInfo.InvariantCulture, out var ds)) return ds;
            return 0m;
        }

        public static bool GetBool(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.True;

        /// <summary>Throws for a 401 (rejected API key) or any other non-success status.</summary>
        public static void ThrowOnFailure(HttpResponseMessage response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
                throw new HttpRequestException(
                    "InvenTree rejected the API key (401 Unauthorized).");

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree returned {(int)response.StatusCode} {response.StatusCode}");
        }
    }
}
