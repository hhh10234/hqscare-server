using HQSCare.Application.Common.Messaging;

namespace HQSCare.Application.Features.Account.Commands.RequestEmailVerification;

public sealed record RequestEmailVerificationCommand(byte[] RowVersion) : ICommand;
