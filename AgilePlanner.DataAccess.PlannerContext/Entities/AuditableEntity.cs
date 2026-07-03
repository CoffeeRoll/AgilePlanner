using System;

namespace AgilePlanner.DataAccess.PlannerContext.Entities;

public abstract class AuditableEntity
{
    public long Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public long CreatedByUserId { get; set; }
    public string CreatedByName { get; set; } = null!;
    public bool IsDeleted { get; set; }
}