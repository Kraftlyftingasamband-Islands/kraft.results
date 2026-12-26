using KRAFT.Results.WebApi.Abstractions;
using KRAFT.Results.WebApi.Features.UserRoles;
using KRAFT.Results.WebApi.ValueObjects;

namespace KRAFT.Results.WebApi.Features.Users;

internal sealed class User
{
    // Users.Username, Firstname, Lastname and CreatedBy are nvarchar(50).
    internal const int MaximumNameLength = 50;

    // For EF core
    private User()
    {
    }

    public int UserId { get; private set; }

    public string Username { get; private set; } = null!;

    public string? Email { get; private set; }

    public Password Password { get; set; } = null!;

    public string? Firstname { get; private set; }

    public string? Lastname { get; private set; }

    public DateTime CreatedOn { get; private set; }

    public DateTime ModifiedOn { get; private set; }

    public string ModifiedBy { get; private set; } = null!;

    public string CreatedBy { get; private set; } = null!;

    public int? FacebookUserId { get; private set; }

    // Answers to the user as an athlete made after this time are unseen (DOMAIN.md § Registration, "Svör til keppanda").
    public DateTime AnswersSeenOn { get; private set; }

    // An account made through registration rather than by an admin; nobody has checked who it belongs to
    // (DOMAIN.md § User, "Self-registered accounts").
    public bool IsSelfRegistered { get; private set; }

    // A login from before this time can no longer be renewed (DOMAIN.md § User, "Login renewal").
    public DateTime? PasswordChangedOn { get; private set; }

    public ICollection<UserRole> UserRoles { get; } = [];

    internal static Result<User> Create(User creator, string userName, string firstName, string lastName, Email email, Password password) =>
        New(creator.Username, userName, firstName, lastName, email, password, isSelfRegistered: false);

    internal static Result<User> Register(string userName, string firstName, string lastName, Email email, Password password) =>
        New(userName, userName, firstName, lastName, email, password, isSelfRegistered: true);

    internal Result ChangePassword(string currentPassword, string newPassword, string confirmNewPassword, DateTime now)
    {
        if (newPassword != confirmNewPassword)
        {
            return UserErrors.PasswordsDoNotMatch;
        }

        Result<Password> hashedNewPassword = ValueObjects.Password.Hash(newPassword);

        if (hashedNewPassword.IsFailure)
        {
            return Result.Failure(hashedNewPassword.Error);
        }

        if (!Password.IsHashed)
        {
            Password = ValueObjects.Password.HashStored(Password);
        }

        if (!Password.Verify(currentPassword))
        {
            return UserErrors.IncorrectCurrentPassword;
        }

        Password = hashedNewPassword.FromResult();
        PasswordChangedOn = now;
        ModifiedOn = now;
        ModifiedBy = Username;

        return Result.Success();
    }

    // A reset proves who the user is by the link instead of the current password (DOMAIN.md § User, "Password reset links").
    internal Result ResetPassword(string newPassword, string confirmNewPassword, DateTime now)
    {
        if (newPassword != confirmNewPassword)
        {
            return UserErrors.PasswordsDoNotMatch;
        }

        Result<Password> hashedNewPassword = ValueObjects.Password.Hash(newPassword);

        if (hashedNewPassword.IsFailure)
        {
            return Result.Failure(hashedNewPassword.Error);
        }

        Password = hashedNewPassword.FromResult();
        PasswordChangedOn = now;
        ModifiedOn = now;
        ModifiedBy = Username;

        return Result.Success();
    }

    // The token's login time has whole seconds only, so the change is compared at that precision.
    internal bool PasswordChangedSince(DateTimeOffset loginTime) =>
        PasswordChangedOn is DateTime changedOn
        && new DateTimeOffset(DateTime.SpecifyKind(changedOn, DateTimeKind.Utc)).ToUnixTimeSeconds() > loginTime.ToUnixTimeSeconds();

    // Not an edit of the user, so ModifiedOn and ModifiedBy stay as they were.
    internal void MarkAnswersSeen(DateTime now) => AnswersSeenOn = now;

    internal Result Update(User modifier, string firstName, string lastName, Email email)
    {
        if (string.IsNullOrWhiteSpace(firstName))
        {
            return UserErrors.FirstNameEmpty;
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            return UserErrors.LastNameEmpty;
        }

        Firstname = firstName;
        Lastname = lastName;
        Email = email;
        ModifiedOn = DateTime.UtcNow;
        ModifiedBy = modifier.Username;

        return Result.Success();
    }

    private static Result<User> New(string createdBy, string userName, string firstName, string lastName, Email email, Password password, bool isSelfRegistered)
    {
        if (string.IsNullOrWhiteSpace(userName))
        {
            return UserErrors.UserNameEmpty;
        }

        // Login accepts a username or an e-mail; a username without '@' can never be mistaken for one.
        if (userName.Contains('@', StringComparison.Ordinal))
        {
            return UserErrors.UserNameContainsAt;
        }

        if (userName.Length > MaximumNameLength)
        {
            return UserErrors.UserNameTooLong;
        }

        if (string.IsNullOrWhiteSpace(firstName))
        {
            return UserErrors.FirstNameEmpty;
        }

        if (string.IsNullOrWhiteSpace(lastName))
        {
            return UserErrors.LastNameEmpty;
        }

        if (firstName.Length > MaximumNameLength)
        {
            return UserErrors.FirstNameTooLong;
        }

        if (lastName.Length > MaximumNameLength)
        {
            return UserErrors.LastNameTooLong;
        }

        if (string.IsNullOrWhiteSpace(password))
        {
            return UserErrors.PasswordEmpty;
        }

        DateTime now = DateTime.UtcNow;

        User user = new()
        {
            Username = userName,
            Firstname = firstName,
            Lastname = lastName,
            Email = email,
            Password = password,
            CreatedOn = now,
            CreatedBy = createdBy,
            AnswersSeenOn = now,
            IsSelfRegistered = isSelfRegistered,
        };

        return user;
    }
}
