namespace KRAFT.Results.Web.Client.Features.Platforms;

// Why a weigh-in was not saved, and the field at fault when one is known. A warning is saved when sent again confirmed.
internal sealed record WeighInProblem(string Message, WeighInField? Field, bool IsWarning = false)
{
    internal static WeighInProblem Warning(string message) => new(message, null, IsWarning: true);
}
