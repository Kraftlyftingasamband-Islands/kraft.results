namespace KRAFT.Results.Contracts.Platforms;

// Gender is "m" or "f", for "Næstur" or "Næst".
public sealed record class DisplayNextLifter(string Name, string Gender, decimal Weight);
