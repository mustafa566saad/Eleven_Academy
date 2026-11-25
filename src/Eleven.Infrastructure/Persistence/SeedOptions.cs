namespace Eleven.Infrastructure.Persistence;

public sealed class SeedOptions
{
    public const string SectionName = "Seeding";

    public bool DemoDataEnabled { get; set; }
    public string? DemoUserPassword { get; set; }
}
