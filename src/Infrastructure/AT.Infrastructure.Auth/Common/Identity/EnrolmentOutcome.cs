namespace AppTemplate.Infrastructure.Auth.Common.Identity;

internal sealed record EnrolmentOutcome(EnrolmentStatus Status, AppUser? Account, Guid? ReplacedUserId)
{
    public static EnrolmentOutcome AddressTaken { get; } = new(EnrolmentStatus.AddressTaken, null, null);

    public static EnrolmentOutcome Rejected { get; } = new(EnrolmentStatus.Rejected, null, null);

    public static EnrolmentOutcome Created(AppUser account, Guid? replacedUserId) =>
        new(EnrolmentStatus.Created, account, replacedUserId);
}
