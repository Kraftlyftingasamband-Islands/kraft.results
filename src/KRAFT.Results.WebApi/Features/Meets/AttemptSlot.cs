using KRAFT.Results.Contracts;
using KRAFT.Results.WebApi.Abstractions;

namespace KRAFT.Results.WebApi.Features.Meets;

internal sealed record class AttemptSlot
{
    internal const short MinRound = 1;
    internal const short MaxRound = 3;

    private AttemptSlot(Discipline discipline, short round)
    {
        Discipline = discipline;
        Round = round;
    }

    public Discipline Discipline { get; }

    public short Round { get; }

    internal static Result<AttemptSlot> Create(Discipline discipline, short round)
    {
        if (discipline == Discipline.None || !Enum.IsDefined(discipline))
        {
            return new Error(
                "Meets.InvalidDiscipline",
                "Discipline is not valid. Must be Squat, Bench, or Deadlift.");
        }

        if (round < MinRound || round > MaxRound)
        {
            return new Error(
                "Meets.InvalidRound",
                $"Round {round} is not valid. Must be 1, 2, or 3.");
        }

        return new AttemptSlot(discipline, round);
    }
}
