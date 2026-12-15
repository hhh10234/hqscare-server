using FluentValidation;
using HQSCare.Application.Features.Dashboards.Common;
using HQSCare.Application.Features.Dashboards.Validation;

namespace HQSCare.Application.Features.Dashboards.Queries.GetRecordDetail;

public sealed class GetRecordDetailQueryValidator : AbstractValidator<GetRecordDetailQuery>
{
    public GetRecordDetailQueryValidator()
    {
        RuleFor(x => x.RecordId)
            .NotEmpty()
                .WithErrorCode(DashboardValidationCodes.RecordIdRequired)
                .WithMessage("Record identifier cannot be empty.");

        RuleFor(x => x.RecordType)
            .NotEmpty()
                .WithErrorCode(DashboardValidationCodes.RecordTypeInvalid)
                .WithMessage("Record type cannot be empty.")
            .Must(RecordTypeWhitelist.IsAllowed)
                .WithErrorCode(DashboardValidationCodes.RecordTypeInvalid)
                .WithMessage("Record type is unsupported or not in the allowed whitelist.");
    }
}
