using System.Text.Json;
using Eleven.Domain.Auditing;
using FluentAssertions;

namespace Eleven.Domain.Tests.Auditing;

public class AuditPayloadBuilderTests
{
    [Theory]
    [InlineData("PasswordHash", true)]
    [InlineData("password", true)]
    [InlineData("SecurityStamp", true)]
    [InlineData("ConcurrencyStamp", true)]
    [InlineData("RowVersion", true)]
    [InlineData("NormalizedPassword", true)]
    [InlineData("RefreshToken", true)]
    [InlineData("ClientSecret", true)]
    [InlineData("ExternalApiKey", true)]
    [InlineData("SigningPrivateKey", true)]
    [InlineData("Title", false)]
    [InlineData("Email", false)]
    public void IsSensitiveProperty_MatchesExpectedNames(string propertyName, bool expected)
    {
        AuditPayloadBuilder.IsSensitiveProperty(propertyName).Should().Be(expected);
    }

    [Fact]
    public void Build_Created_SerializesNewValuesRedactsSecretsAndOmitsRowVersion()
    {
        var changes = new List<AuditPropertyChange>
        {
            new("Title", null, "Backend Course"),
            new("PasswordHash", null, "AQAAAAIAAYagAAAAE..."),
            new("RefreshToken", null, "secret-token-value"),
            new("RowVersion", null, new byte[] { 1, 2, 3 }),
            new("Notes", null, null)
        };

        var result = AuditPayloadBuilder.Build(AuditAction.Created, changes);

        result.HasChanges.Should().BeTrue();
        result.OldValuesJson.Should().BeNull();
        result.NewValuesJson.Should().NotBeNull();

        using var doc = JsonDocument.Parse(result.NewValuesJson!);
        var root = doc.RootElement;
        root.GetProperty("title").GetString().Should().Be("Backend Course");
        root.GetProperty("passwordHash").GetString().Should().Be(AuditPayloadBuilder.RedactedValue);
        root.GetProperty("refreshToken").GetString().Should().Be(AuditPayloadBuilder.RedactedValue);
        root.TryGetProperty("rowVersion", out _).Should().BeFalse();
        root.TryGetProperty("notes", out _).Should().BeFalse();
    }

    [Fact]
    public void Build_Updated_IncludesOnlyChangedFieldsAndIgnoresRowVersionOnly()
    {
        var rowVersionOnly = new List<AuditPropertyChange>
        {
            new("Title", "Same", "Same"),
            new("RowVersion", new byte[] { 1 }, new byte[] { 2 }),
            new("ConcurrencyStamp", "a", "b")
        };

        var noChangeResult = AuditPayloadBuilder.Build(AuditAction.Updated, rowVersionOnly);
        noChangeResult.HasChanges.Should().BeFalse();
        noChangeResult.OldValuesJson.Should().BeNull();
        noChangeResult.NewValuesJson.Should().BeNull();

        var changes = new List<AuditPropertyChange>
        {
            new("Title", "Old Title", "New Title"),
            new("Status", "Draft", "Draft"),
            new("ApiKey", "old-key", "new-key"),
            new("RowVersion", new byte[] { 1 }, new byte[] { 2 })
        };

        var result = AuditPayloadBuilder.Build(AuditAction.Updated, changes);

        result.HasChanges.Should().BeTrue();
        using var oldDoc = JsonDocument.Parse(result.OldValuesJson!);
        using var newDoc = JsonDocument.Parse(result.NewValuesJson!);

        oldDoc.RootElement.GetProperty("title").GetString().Should().Be("Old Title");
        oldDoc.RootElement.GetProperty("apiKey").GetString().Should().Be(AuditPayloadBuilder.RedactedValue);
        oldDoc.RootElement.TryGetProperty("status", out _).Should().BeFalse();
        oldDoc.RootElement.TryGetProperty("rowVersion", out _).Should().BeFalse();

        newDoc.RootElement.GetProperty("title").GetString().Should().Be("New Title");
        newDoc.RootElement.GetProperty("apiKey").GetString().Should().Be(AuditPayloadBuilder.RedactedValue);
        newDoc.RootElement.TryGetProperty("status", out _).Should().BeFalse();
    }

    [Fact]
    public void Build_Deleted_PopulatesOldValuesAndLeavesNewValuesNull()
    {
        var changes = new List<AuditPropertyChange>
        {
            new("Code", "COH-101", null),
            new("Capacity", 25, null),
            new("RowVersion", new byte[] { 1 }, null)
        };

        var result = AuditPayloadBuilder.Build(AuditAction.Deleted, changes);

        result.HasChanges.Should().BeTrue();
        result.NewValuesJson.Should().BeNull();

        using var doc = JsonDocument.Parse(result.OldValuesJson!);
        doc.RootElement.GetProperty("code").GetString().Should().Be("COH-101");
        doc.RootElement.GetProperty("capacity").GetInt32().Should().Be(25);
        doc.RootElement.TryGetProperty("rowVersion", out _).Should().BeFalse();
    }

    [Fact]
    public void Build_OversizedString_TruncatesToMaxLengthPlusEllipsis()
    {
        var longText = new string('A', 2500);
        var changes = new List<AuditPropertyChange>
        {
            new("Description", null, longText)
        };

        var result = AuditPayloadBuilder.Build(AuditAction.Created, changes);

        result.HasChanges.Should().BeTrue();
        using var doc = JsonDocument.Parse(result.NewValuesJson!);
        var value = doc.RootElement.GetProperty("description").GetString()!;
        value.Length.Should().Be(AuditPayloadBuilder.MaxStringLength + 3);
        value.Should().EndWith("...");
    }
}
