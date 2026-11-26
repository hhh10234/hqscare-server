namespace HQSCare.Domain.Enums;

public enum CompletionDatasetState
{
    Building = 1,
    Sealed = 2,
    Validated = 3,
    Published = 4,
    RetiredDeleting = 5,
    Aborted = 6
}

public enum ProjectionHeadStatus
{
    NotReady = 1,
    Ready = 2
}

public enum CompletionRecordKind
{
    History = 0,
    Current = 1
}

public enum CompletionPhotoProvenanceKind
{
    WorkerSession = 1,
    OwnerOrigin = 2
}
