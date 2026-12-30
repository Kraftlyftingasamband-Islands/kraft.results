namespace KRAFT.Results.Web.Client.Features.Platforms;

// Why a weigh-in was not saved, and the field at fault when one is known.
internal sealed record WeighInProblem(string Message, WeighInField? Field);
