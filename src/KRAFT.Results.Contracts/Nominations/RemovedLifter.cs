namespace KRAFT.Results.Contracts.Nominations;

// A registration KRAFT removed ("Fjarlægja"), with the reason it gave.
public sealed record class RemovedLifter(
    int NominationId,
    string Name,
    string AgeCategory,
    string WeightCategory,
    string Reason);
