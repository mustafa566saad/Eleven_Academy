namespace Eleven.Domain.Auditing;

public sealed record AuditPropertyChange(string PropertyName, object? OldValue, object? NewValue);

public sealed record AuditPayloadResult(string? OldValuesJson, string? NewValuesJson, bool HasChanges);
