namespace HQSCare.Domain.Enums;

public enum PhiEvidenceKind
{
    Application = 1,
    Coverage = 2,
    NonUse = 3,
    HarvestSubstitute = 4,
    PlannedHarvest = 5,
    LabelBasis = 6,
    NonPesticideMaterial = 7
}

public enum PhiEvidenceStatus
{
    Pending = 1,
    Verified = 2,
    Rejected = 3
}
