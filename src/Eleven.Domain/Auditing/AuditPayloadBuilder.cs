using System.Text.Json;

namespace Eleven.Domain.Auditing;

public static class AuditPayloadBuilder
{
    public const int MaxStringLength = 2000;
    public const string RedactedValue = "[REDACTED]";

    private static readonly HashSet<string> NoiseProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "RowVersion",
        "ConcurrencyStamp",
        "SecurityStamp"
    };

    private static readonly HashSet<string> ExactSensitiveProperties = new(StringComparer.OrdinalIgnoreCase)
    {
        "PasswordHash",
        "SecurityStamp",
        "ConcurrencyStamp",
        "RowVersion",
        "NormalizedPassword"
    };

    private static readonly string[] SensitiveSubstrings =
    [
        "Password",
        "Secret",
        "Token",
        "ApiKey",
        "PrivateKey"
    ];

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        WriteIndented = false
    };

    public static bool IsSensitiveProperty(string propertyName)
    {
        if (string.IsNullOrWhiteSpace(propertyName))
        {
            return false;
        }

        if (ExactSensitiveProperties.Contains(propertyName))
        {
            return true;
        }

        foreach (var substring in SensitiveSubstrings)
        {
            if (propertyName.Contains(substring, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    public static AuditPayloadResult Build(
        AuditAction action,
        IReadOnlyList<AuditPropertyChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);

        return action switch
        {
            AuditAction.Created => BuildCreated(changes),
            AuditAction.Deleted => BuildDeleted(changes),
            AuditAction.Updated => BuildUpdated(changes),
            _ => throw new ArgumentOutOfRangeException(nameof(action), action, "Unsupported audit action.")
        };
    }

    private static AuditPayloadResult BuildCreated(IReadOnlyList<AuditPropertyChange> changes)
    {
        var newValues = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            if (NoiseProperties.Contains(change.PropertyName) || change.NewValue is null)
            {
                continue;
            }

            var key = ToCamelCase(change.PropertyName);
            newValues[key] = SanitizeValue(change.PropertyName, change.NewValue);
        }

        if (newValues.Count == 0)
        {
            return new AuditPayloadResult(null, null, false);
        }

        return new AuditPayloadResult(
            null,
            JsonSerializer.Serialize(newValues, SerializerOptions),
            true);
    }

    private static AuditPayloadResult BuildDeleted(IReadOnlyList<AuditPropertyChange> changes)
    {
        var oldValues = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            if (NoiseProperties.Contains(change.PropertyName))
            {
                continue;
            }

            var key = ToCamelCase(change.PropertyName);
            oldValues[key] = SanitizeValue(change.PropertyName, change.OldValue);
        }

        if (oldValues.Count == 0)
        {
            return new AuditPayloadResult(null, null, false);
        }

        return new AuditPayloadResult(
            JsonSerializer.Serialize(oldValues, SerializerOptions),
            null,
            true);
    }

    private static AuditPayloadResult BuildUpdated(IReadOnlyList<AuditPropertyChange> changes)
    {
        var oldValues = new Dictionary<string, object?>(StringComparer.Ordinal);
        var newValues = new Dictionary<string, object?>(StringComparer.Ordinal);

        foreach (var change in changes)
        {
            if (NoiseProperties.Contains(change.PropertyName) || Equals(change.OldValue, change.NewValue))
            {
                continue;
            }

            var key = ToCamelCase(change.PropertyName);
            oldValues[key] = SanitizeValue(change.PropertyName, change.OldValue);
            newValues[key] = SanitizeValue(change.PropertyName, change.NewValue);
        }

        if (newValues.Count == 0)
        {
            return new AuditPayloadResult(null, null, false);
        }

        return new AuditPayloadResult(
            JsonSerializer.Serialize(oldValues, SerializerOptions),
            JsonSerializer.Serialize(newValues, SerializerOptions),
            true);
    }

    private static string ToCamelCase(string name) =>
        JsonNamingPolicy.CamelCase.ConvertName(name);

    private static object? SanitizeValue(string propertyName, object? value)
    {
        if (value is null)
        {
            return null;
        }

        if (IsSensitiveProperty(propertyName))
        {
            return RedactedValue;
        }

        if (value is string str && str.Length > MaxStringLength)
        {
            return string.Concat(str.AsSpan(0, MaxStringLength), "...");
        }

        return value;
    }
}
