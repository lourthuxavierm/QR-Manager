using QrManager.Domain.Enums;

namespace QrManager.Domain.Common;

/// <summary>
/// Base class for master records. Adds the <see cref="RecordStatus"/> lifecycle.
/// Master records are never physically deleted; they move to Inactive or Archived.
/// </summary>
public abstract class MasterEntity : AuditableEntity
{
    private static readonly IReadOnlyDictionary<RecordStatus, RecordStatus[]> AllowedTransitions =
        new Dictionary<RecordStatus, RecordStatus[]>
        {
            [RecordStatus.Draft] = [RecordStatus.Active, RecordStatus.Archived],
            [RecordStatus.Active] = [RecordStatus.Inactive, RecordStatus.Blocked, RecordStatus.Archived],
            [RecordStatus.Inactive] = [RecordStatus.Active, RecordStatus.Blocked, RecordStatus.Archived],
            [RecordStatus.Blocked] = [RecordStatus.Active, RecordStatus.Inactive, RecordStatus.Archived],
            [RecordStatus.Archived] = [RecordStatus.Inactive],
        };

    public RecordStatus RecordStatus { get; private set; } = RecordStatus.Active;

    /// <summary>True when the record can be used on new transactions.</summary>
    public bool IsUsable => RecordStatus == RecordStatus.Active;

    public void ChangeStatus(RecordStatus target)
    {
        if (RecordStatus == target) return;
        if (Array.IndexOf(AllowedTransitions[RecordStatus], target) < 0)
            throw new InvalidOperationException($"Cannot change {GetType().Name} status from {RecordStatus} to {target}.");
        RecordStatus = target;
    }
}
