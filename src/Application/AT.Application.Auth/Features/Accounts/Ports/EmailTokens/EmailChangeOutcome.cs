namespace AppTemplate.Application.Auth.Features.Accounts.Ports.EmailTokens;

public sealed record EmailChangeOutcome(
    EmailChangeStatus Status,
    string? RejectionMessage = null,
    string? PreviousEmail = null)
{
    public static EmailChangeOutcome Changed(string? previousEmail) =>
        new(EmailChangeStatus.Changed, PreviousEmail: previousEmail);

    public static EmailChangeOutcome InvalidToken { get; } = new(EmailChangeStatus.InvalidToken);

    public static EmailChangeOutcome Rejected(string message) => new(EmailChangeStatus.Rejected, message);
}
