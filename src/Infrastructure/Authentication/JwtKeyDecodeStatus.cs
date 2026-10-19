namespace HQSCare.Infrastructure.Authentication;

internal enum JwtKeyDecodeStatus
{
    Success,
    Missing,
    InvalidBase64,
    TooShort
}
