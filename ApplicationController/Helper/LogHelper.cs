namespace ApplicationController.Helper;

internal static class LogHelper
{
    public static string? SanitizeLogValue(string? value)
    {
        if (value == null) return null;
        return value.Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal);
    }
}
