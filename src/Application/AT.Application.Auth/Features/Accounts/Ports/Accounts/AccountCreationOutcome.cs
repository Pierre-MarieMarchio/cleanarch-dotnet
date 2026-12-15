namespace AppTemplate.Application.Auth.Features.Accounts.Ports.Accounts;

public sealed record AccountCreationOutcome(
    AccountCreationStatus Status,
    AccountIdentity? Account = null,
    Guid? ReplacedUserId = null)
{
    public static AccountCreationOutcome AddressTaken { get; } = new(AccountCreationStatus.AddressTaken);

    public static AccountCreationOutcome Rejected { get; } = new(AccountCreationStatus.Rejected);

    public static AccountCreationOutcome Created(AccountIdentity account, Guid? replacedUserId) =>
        new(AccountCreationStatus.Created, account, replacedUserId);
}
