namespace Eleven.Domain.Common;

/// <summary>
/// Defines an entity that has a sortable display order.
/// </summary>
public interface IHasDisplayOrder
{
    Guid Id { get; }
    int DisplayOrder { get; set; }
}
