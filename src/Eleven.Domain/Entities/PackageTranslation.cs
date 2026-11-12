using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public class PackageTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid PackageId { get; set; }
    public Package? Package { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    // Alias matching domain doc
    public string Title { get => Name; set => Name = value; }
}

