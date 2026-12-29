namespace KRAFT.Results.Contracts.Meets;

// The 409 body of PUT /meets/{slug} when it leaves out groups that lifters are in; Groups holds only those groups,
// in the order juniors, open, masters.
public sealed record class AgeGroupInUseResponse(string Code, string Description, IReadOnlyList<AgeGroupInUse> Groups);
