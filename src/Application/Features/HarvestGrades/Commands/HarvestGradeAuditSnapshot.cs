using HQSCare.Domain.Entities;

namespace HQSCare.Application.Features.HarvestGrades.Commands;

// Shape of the ChangeHistory old/new values, shared so Create, Update, Retire and Delete record the same fields.
internal sealed record HarvestGradeAuditSnapshot(string GradeName, int GradeOrder, string? Description, string Status)
{
    public const string Fields = "GradeName,GradeOrder,Description,Status";

    public static HarvestGradeAuditSnapshot Of(HarvestGrade grade) => new(
        grade.GradeName,
        grade.GradeOrder,
        grade.Description,
        grade.Status.ToString());
}
