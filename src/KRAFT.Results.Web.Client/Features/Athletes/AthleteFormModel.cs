using System.ComponentModel.DataAnnotations;

namespace KRAFT.Results.Web.Client.Features.Athletes;

internal sealed class AthleteFormModel
{
    [Required(ErrorMessage = "Fornafn er skylda")]
    [MaxLength(50, ErrorMessage = "Fornafn má ekki vera lengra en 50 stafir")]
    public string FirstName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Eftirnafn er skylda")]
    [MaxLength(50, ErrorMessage = "Eftirnafn má ekki vera lengra en 50 stafir")]
    public string LastName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Fæðingardagur er skylda")]
    [NotInFuture(ErrorMessage = "Fæðingardagur má ekki vera í framtíðinni")]
    public DateOnly? DateOfBirth { get; set; }

    [Required(ErrorMessage = "Vinsamlegast veldu kyn")]
    public string Gender { get; set; } = string.Empty;

    [Required(ErrorMessage = "Vinsamlegast veldu land")]
    public string CountryCode { get; set; } = "ISL";

    public int ClubId { get; set; }

    [Required(ErrorMessage = "Veldu dagsetningu")]
    public DateOnly? ClubStartDate { get; set; } = new DateOnly(DateTime.Today.Year, 1, 1);

    [AttributeUsage(AttributeTargets.Property)]
    private sealed class NotInFutureAttribute : ValidationAttribute
    {
        protected override ValidationResult? IsValid(object? value, ValidationContext validationContext)
        {
            if (value is DateOnly date && date > DateOnly.FromDateTime(DateTime.Today))
            {
                return new ValidationResult(ErrorMessage, [validationContext.MemberName ?? string.Empty]);
            }

            return ValidationResult.Success;
        }
    }
}
