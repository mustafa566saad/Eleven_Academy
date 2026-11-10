using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

/// <summary>
/// Localized content for an instructor profile.
/// </summary>
public class InstructorTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();

    /// <summary>
    /// Foreign key to the parent Instructor entity.
    /// </summary>
    public Guid InstructorId { get; set; }

    /// <summary>
    /// Navigation reference to the parent Instructor entity.
    /// </summary>
    public Instructor? Instructor { get; set; }

    /// <summary>
    /// Two-letter ISO language code (e.g. "ar", "en").
    /// </summary>
    public string LanguageCode { get; set; } = string.Empty;

    /// <summary>
    /// Localized full name of the instructor.
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Localized biographical summary of the instructor.
    /// </summary>
    public string? Bio { get; set; }

    /// <summary>
    /// Localized title or subject matter specialization (e.g. "Senior SAT Math Instructor").
    /// </summary>
    public string? Specialization { get; set; }
}
