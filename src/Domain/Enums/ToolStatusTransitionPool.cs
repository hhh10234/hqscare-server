namespace HQSCare.Domain.Enums;

/// <summary>
/// Tool status pools that an orchard owner may move quantities between manually (UC-072).
/// The Reserved pool is excluded because only care task reservations change it.
/// </summary>
public enum ToolStatusTransitionPool
{
    Available = 1,
    Damaged = 2,
    Lost = 3,
    Retired = 4
}
