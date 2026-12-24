using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Athletes;

// Descriptions never repeat the kennitala.
internal static class KennitalaErrors
{
    internal static readonly Error DateOfBirthMismatch = new(
        ErrorCodes.KennitalaDateOfBirthMismatch,
        "The kennitala does not match the athlete's date of birth.");

    internal static readonly Error Taken = new(
        ErrorCodes.KennitalaTaken,
        "Another athlete has this kennitala.");

    internal static readonly Error Forbidden = new(
        ErrorCodes.KennitalaForbidden,
        "Only a global admin, the athlete's user and the admins of the athlete's club may see or set the kennitala.");

    internal static readonly Error OnlyGlobalAdminChanges = new(
        ErrorCodes.KennitalaOnlyGlobalAdminChanges,
        "Only a global admin can change or remove a saved kennitala.");
}
