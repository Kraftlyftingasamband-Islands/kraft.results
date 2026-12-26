using KRAFT.Results.WebApi.Abstractions;

using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace KRAFT.Results.WebApi.Features.Users;

internal static class UserIndexes
{
    internal const string UsernameUnique = "IX_Users_Username_Unique";
    internal const string EmailUnique = "IX_Users_Email_Unique";

    // Another request saved the same username or email between the handler's check and its save.
    internal static Error? ConflictOf(DbUpdateException exception)
    {
        if (exception.InnerException is not SqlException { Number: 2601 or 2627 } sqlException)
        {
            return null;
        }

        if (sqlException.Message.Contains(UsernameUnique, StringComparison.Ordinal))
        {
            return UserErrors.UserNameExists;
        }

        if (sqlException.Message.Contains(EmailUnique, StringComparison.Ordinal))
        {
            return UserErrors.EmailExists;
        }

        return null;
    }
}
