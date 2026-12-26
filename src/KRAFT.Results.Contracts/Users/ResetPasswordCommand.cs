namespace KRAFT.Results.Contracts.Users;

public sealed record class ResetPasswordCommand(
    string Token,
    string NewPassword,
    string ConfirmNewPassword);
