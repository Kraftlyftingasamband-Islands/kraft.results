namespace KRAFT.Results.Contracts.Nominations;

public enum ClubLifterStatus
{
    Registrable = 0,

    // Lacks only a kennitala, a date of birth or both.
    LacksKennitala = 1,
    Refused = 2,
}
