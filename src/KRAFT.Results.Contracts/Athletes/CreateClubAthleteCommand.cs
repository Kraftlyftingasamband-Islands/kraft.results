namespace KRAFT.Results.Contracts.Athletes;

// A club adds its own new lifter; the date of birth is read from the kennitala.
public sealed record class CreateClubAthleteCommand(
    string Kennitala,
    string FirstName,
    string LastName,
    string Gender,
    string CountryCode,
    DateOnly? ClubStartDate);
