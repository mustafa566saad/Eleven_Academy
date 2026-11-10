using Eleven.Domain.Common;

namespace Eleven.Domain.Entities;

public class CourseTranslation : ITranslation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CourseId { get; set; }
    public Course? Course { get; set; }
    public string LanguageCode { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? ShortDescription { get; set; }
    public string? WhatYouLearn { get; set; }
}

