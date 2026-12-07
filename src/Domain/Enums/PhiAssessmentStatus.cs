namespace HQSCare.Domain.Enums;

public enum PhiAssessmentStatus
{
    Compliant = 1,
    Violation = 2,
    InsufficientEvidence = 3
}

public enum PhiReasonCode
{
    HarvestBeforeSafeDate = 1,
    MissingHarvestEvidence = 2,
    MissingApplicationDate = 3,
    MissingLabelBasis = 4,
    IncompleteApplicationHistory = 5,
    ConflictingNonUseEvidence = 6,
    UnverifiedApplicationEvidence = 7,
    ConflictingHarvestEvidence = 8,
    ConflictingLabelBasis = 9
}
